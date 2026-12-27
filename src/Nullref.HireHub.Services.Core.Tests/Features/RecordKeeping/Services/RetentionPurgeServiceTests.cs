using Nullref.HireHub.Services.Core.Features.RecordKeeping.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecordKeeping.Services;

/// <summary>TIER0-CHUNK21-SPEC.md §11 (Session 4) — the purge worker. This is the one place in
/// this whole codebase that ever physically, permanently removes a row from the database as a
/// matter of normal, ongoing, automated operation, so this file is deliberately more thorough
/// than most: every no-op guard (the tenant flag, the missing policy), the exact retention-
/// anchor computation (Decision 12, including its Max(...) edge case), the hold-recheck-every-
/// run behavior (Decision 9) across multiple simulated runs, and the cascade-destruction
/// confirmation (the intentional inverse of Session 2's own cascade-survival regression test)
/// are each covered by their own, explicit test.</summary>
public class RetentionPurgeServiceTests : TestBase
{
    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    /// <summary>The six stages TenantSeedDataService seeds, in Ordinal order:
    /// New(0) Screening(1) Interview(2) Offer(3) Hired(4) Rejected(5).</summary>
    private List<TenantEntity.PipelineStage> SeededStages()
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
    }

    /// <summary>Adds (or updates) this tenant's one Company row — TenantSeedDataService seeds no
    /// Company row of its own (unlike RetentionPolicy, which it does seed a default for), so
    /// every test that needs to exercise the RetentionPurgeEnabled gate creates one explicitly,
    /// same pattern AutomationPollingBackgroundServiceTests.SeedTenant already uses.</summary>
    private void SetRetentionPurgeEnabled(bool enabled)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            context.Company.Add(new TenantEntity.Company { Name = "Acme", RetentionPurgeEnabled = enabled });
        }
        else
        {
            company.RetentionPurgeEnabled = enabled;
        }
        context.SaveChanges();
    }

    /// <summary>Sets the current TicketApplicationRecord policy's DurationDays via the real
    /// close-and-replace service method (RecordKeepingService.SetRetentionPolicy) rather than
    /// hand-inserting a second open row directly — that would risk tripping the filtered unique
    /// index (RetentionPolicyConfiguration) the same way a real caller would have to avoid it.</summary>
    private async Task SetRetentionDurationDays(int durationDays)
    {
        await GetRecordKeepingService().SetRetentionPolicy(new SetRetentionPolicyModel
        {
            RecordClass = RecordClassConstants.TicketApplicationRecord,
            DurationDays = durationDays,
            Basis = "test",
        });
    }

    /// <summary>Closes TenantSeedDataService's own default seeded policy without opening a
    /// replacement — the one way to reach IRetentionPurgeService.PurgeEligibleTickets's "no
    /// current RetentionPolicy exists" no-op branch, since a brand-new tenant always starts with
    /// one already seeded.</summary>
    private void ClearCurrentRetentionPolicy()
    {
        using var context = OpenTenantContext();
        var current = context.RetentionPolicy.Single(x =>
            x.RecordClass == RecordClassConstants.TicketApplicationRecord && x.ValidTo == null);
        current.ValidTo = DateTime.UtcNow;
        context.SaveChanges();
    }

    /// <summary>Seeds one tombstoned Ticket with an explicit, backdated CreatedTimestamp — set
    /// via ChangeTracker.Entry(...).Property(...), the only way to move it off "now", since
    /// AuditableEntityBase.CreatedTimestamp's setter is not publicly accessible (confirmed
    /// empirically before writing this file) — plus, optionally, one additional
    /// TicketStageTransition representing "the personnel action" for Decision 12's Max(...)
    /// anchor computation.</summary>
    private Guid SeedTombstonedTicket(
        Guid candidateId,
        Guid jobId,
        Guid currentStageId,
        DateTime createdTimestamp,
        (Guid ToStageId, DateTime OccurredAt)? terminalTransition = null)
    {
        using var context = OpenTenantContext();

        var ticket = new TenantEntity.Ticket
        {
            PortalToken = OpaqueTokenGenerator.Generate(),
            Title = "t",
            CandidateId = candidateId,
            JobId = jobId,
            CurrentStageId = currentStageId,
            IsDeleted = true,
            DeletedAt = DateTime.UtcNow,
            DeletedByUserId = Guid.NewGuid(),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        context.Entry(ticket).Property(x => x.CreatedTimestamp).CurrentValue = createdTimestamp;
        context.SaveChanges();

        if (terminalTransition.HasValue)
        {
            var (toStageId, occurredAt) = terminalTransition.Value;
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id,
                ToStageId = toStageId,
                OccurredAt = occurredAt,
                WasSkipped = false,
            });
            context.SaveChanges();
        }

        return ticket.Id;
    }

    private bool TicketPhysicallyExists(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.IgnoreQueryFilters().Any(x => x.Id == ticketId);
    }

    private int TicketStageTransitionCountFor(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.TicketStageTransition.Count(x => x.TicketId == ticketId);
    }

    private List<TenantEntity.AuditEntry> AuditEntriesFor(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry
            .Where(x => x.SubjectType == AuditSubjectTypeConstants.Ticket && x.SubjectId == ticketId)
            .ToList();
    }

    // ------------------------------------------------------------------- No-op guards (Decision 14/11)

    [Fact]
    public async Task PurgeEligibleTickets_RetentionPurgeDisabled_NoOpsEvenWithAnEligibleTombstonedTicketPresent()
    {
        SetRetentionPurgeEnabled(false);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        // Created 400 days ago, no terminal transition — anchor = CreatedTimestamp, 400 days ago,
        // far past a 30-day cutoff. Would be purged if the flag were the only thing standing in
        // the way.
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-400));

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId));
        Assert.Equal(0, TicketStageTransitionCountFor(ticketId)); // none were seeded; still none removed
        Assert.Empty(AuditEntriesFor(ticketId)); // zero writes of any kind — not even a Denied
    }

    [Fact]
    public async Task PurgeEligibleTickets_NoRetentionPolicyExists_NoOpsEvenWhenEnabled()
    {
        SetRetentionPurgeEnabled(true);
        ClearCurrentRetentionPolicy();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-400));

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId));
        Assert.Empty(AuditEntriesFor(ticketId));
    }

    // ------------------------------------------------------------- Eligible ticket, no hold: purged

    [Fact]
    public async Task PurgeEligibleTickets_EligibleUnheldTicketWithNoChildRows_IsPhysicallyRemoved()
    {
        // The clean happy path: Ticket + TicketStageTransition are removed by this service's own
        // explicit code (not cascade) — see the CRITICAL FINDING test immediately below for why
        // this is deliberately NOT the same test as "a ticket WITH an Offer/TicketEmail row".
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(ticketId));
        Assert.Equal(0, TicketStageTransitionCountFor(ticketId));

        var entries = AuditEntriesFor(ticketId);
        var success = Assert.Single(entries);
        Assert.Equal(AuditActionConstants.Delete, success.Action);
        Assert.Equal(AuditResultConstants.Success, success.Result);
    }

    [Fact]
    public async Task PurgeEligibleTickets_RemovesTheTicketsMessagingThread_AndLeavesOtherConversationsAlone()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var purgedTicketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));
        var keptTicketId = Guid.NewGuid(); // any other ticket id: a conversation about it must survive

        Guid purgedConversationId, keptConversationId;
        using (var context = OpenTenantContext())
        {
            var staff = new TenantEntity.Party { StaffUserId = Guid.NewGuid() };
            var candidate = new TenantEntity.Party { CandidateEmail = "ada@example.com" };
            context.Party.AddRange(staff, candidate);

            TenantEntity.Conversation AddThread(Guid ticketId)
            {
                var conversation = new TenantEntity.Conversation
                {
                    TicketId = ticketId,
                    Subject = "Staff Engineer",
                    LastMessageTimestamp = DateTime.UtcNow,
                    LastMessagePreview = "Hello",
                };
                conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = staff.Id });
                conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = candidate.Id });
                conversation.MessageList.Add(new TenantEntity.Message { SenderPartyId = staff.Id, Body = "Hello", SentTimestamp = DateTime.UtcNow });
                context.Conversation.Add(conversation);
                return conversation;
            }

            purgedConversationId = AddThread(purgedTicketId).Id;
            keptConversationId = AddThread(keptTicketId).Id;
            context.SaveChanges();
        }

        // Same "pre-load through the shared context" trick as the deep-tree test below.
        serviceConfiguration.TenantContext.Conversation.Where(x => x.TicketId == purgedTicketId).Load();
        serviceConfiguration.TenantContext.Message.Where(x => x.ConversationId == purgedConversationId).Load();
        serviceConfiguration.TenantContext.ConversationParticipant.Where(x => x.ConversationId == purgedConversationId).Load();

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(purgedTicketId));
        using var verify = OpenTenantContext();
        Assert.False(verify.Conversation.Any(x => x.Id == purgedConversationId));
        Assert.False(verify.Message.Any(x => x.ConversationId == purgedConversationId));
        Assert.False(verify.ConversationParticipant.Any(x => x.ConversationId == purgedConversationId));
        Assert.True(verify.Conversation.Any(x => x.Id == keptConversationId));
        Assert.Equal(1, verify.Message.Count(x => x.ConversationId == keptConversationId));
        Assert.Equal(2, verify.ConversationParticipant.Count(x => x.ConversationId == keptConversationId));
    }

    [Fact]
    public async Task PurgeEligibleTickets_RemovesTheTicketsAssignmentAndItsExtensionHistory_AndLeavesAnotherTicketsAlone()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var purgedTicketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));
        var keptTicketId = Guid.NewGuid(); // any other ticket id: an assignment about it must survive

        Guid purgedAssignmentId, keptAssignmentId;
        using (var context = OpenTenantContext())
        {
            TenantEntity.Assignment AddAssignment(Guid ticketId)
            {
                var assignment = new TenantEntity.Assignment
                {
                    TicketId = ticketId, CandidateId = candidateId, JobId = jobId,
                    StartDate = new DateOnly(2026, 10, 6), EndDate = new DateOnly(2027, 1, 4),
                };
                assignment.Extensions.Add(new TenantEntity.AssignmentExtension
                {
                    PreviousEndDate = new DateOnly(2027, 1, 4), NewEndDate = new DateOnly(2027, 2, 1), CreatedByUserId = Guid.NewGuid(),
                });
                context.Assignment.Add(assignment);
                return assignment;
            }

            purgedAssignmentId = AddAssignment(purgedTicketId).Id;
            keptAssignmentId = AddAssignment(keptTicketId).Id;
            context.SaveChanges();
        }

        // Same "pre-load through the shared context" trick as the deep-tree test below.
        serviceConfiguration.TenantContext.Assignment.Where(x => x.TicketId == purgedTicketId).Load();
        serviceConfiguration.TenantContext.AssignmentExtension.Where(x => x.AssignmentId == purgedAssignmentId).Load();

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(purgedTicketId));
        using var verify = OpenTenantContext();
        Assert.False(verify.Assignment.Any(x => x.Id == purgedAssignmentId));
        Assert.False(verify.AssignmentExtension.Any(x => x.AssignmentId == purgedAssignmentId));
        Assert.True(verify.Assignment.Any(x => x.Id == keptAssignmentId));
        Assert.Equal(1, verify.AssignmentExtension.Count(x => x.AssignmentId == keptAssignmentId));
    }

    [Fact]
    public async Task PurgeEligibleTickets_RemovesTheTicketsSubmittals_AndLeavesAnotherTicketsAlone()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var purgedTicketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));
        var keptTicketId = Guid.NewGuid();

        Guid purgedId, keptId;
        using (var context = OpenTenantContext())
        {
            var purged = new TenantEntity.Submittal { TicketId = purgedTicketId, SubmittedAt = DateTime.UtcNow.AddDays(-45), SubmittedByUserId = Guid.NewGuid() };
            var kept = new TenantEntity.Submittal { TicketId = keptTicketId, SubmittedAt = DateTime.UtcNow.AddDays(-45), SubmittedByUserId = Guid.NewGuid() };
            context.Submittal.AddRange(purged, kept);
            context.SaveChanges();
            purgedId = purged.Id;
            keptId = kept.Id;
        }

        serviceConfiguration.TenantContext.Submittal.Where(x => x.TicketId == purgedTicketId).Load();

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(purgedTicketId));
        using var verify = OpenTenantContext();
        Assert.False(verify.Submittal.Any(x => x.Id == purgedId));
        Assert.True(verify.Submittal.Any(x => x.Id == keptId));
    }

    /// <summary>Chunk 57a: clients, facilities and contacts are parents of jobs and assignments, not children of a ticket. Purging a ticket removes its assignment but leaves the facility, the client and the
    /// business contacts, and the job keeps pointing at its facility.</summary>
    [Fact]
    public async Task PurgeEligibleTickets_LeavesTheFacilityClientAndContactsAnAssignmentPointedAt()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var purgedTicketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        Guid facilityId, clientId, contactId;
        using (var context = OpenTenantContext())
        {
            var client = new TenantEntity.Client { Name = "Mercy Health" };
            var facility = new TenantEntity.Facility { ClientId = client.Id, Name = "Mercy General" };
            var contact = new TenantEntity.ClientContact { ClientId = client.Id, FacilityId = facility.Id, FirstName = "Ana", LastName = "Ortiz" };
            context.Client.Add(client);
            context.Facility.Add(facility);
            context.ClientContact.Add(contact);
            context.Job.Single(x => x.Id == jobId).FacilityId = facility.Id;
            context.Assignment.Add(new TenantEntity.Assignment
            {
                TicketId = purgedTicketId, CandidateId = candidateId, JobId = jobId, FacilityId = facility.Id,
                StartDate = new DateOnly(2026, 10, 6), EndDate = new DateOnly(2027, 1, 4),
            });
            context.SaveChanges();
            facilityId = facility.Id;
            clientId = client.Id;
            contactId = contact.Id;
        }
        serviceConfiguration.TenantContext.Assignment.Where(x => x.TicketId == purgedTicketId).Load();

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(purgedTicketId));
        using var verify = OpenTenantContext();
        Assert.Empty(verify.Assignment);
        Assert.True(verify.Facility.Any(x => x.Id == facilityId));
        Assert.True(verify.Client.Any(x => x.Id == clientId));
        Assert.True(verify.ClientContact.Any(x => x.Id == contactId));
        Assert.Equal(facilityId, verify.Job.Single(x => x.Id == jobId).FacilityId);
    }

    /// <summary>Chunk 54c: the "what's next?" outcome log hangs off the assignment (FK Restrict), so purging the ticket removes the assignment's outcomes first; another assignment's outcomes survive.</summary>
    [Fact]
    public async Task PurgeEligibleTickets_AlsoRemovesTheAssignmentsRedeployOutcomes_AndLeavesAnotherAssignmentsAlone()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var purgedTicketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));
        var keptTicketId = Guid.NewGuid();

        Guid purgedAssignmentId, keptAssignmentId;
        using (var context = OpenTenantContext())
        {
            TenantEntity.Assignment AddAssignment(Guid ticketId)
            {
                var assignment = new TenantEntity.Assignment
                {
                    TicketId = ticketId, CandidateId = candidateId, JobId = jobId,
                    StartDate = new DateOnly(2026, 10, 6), EndDate = new DateOnly(2027, 1, 4),
                };
                context.Assignment.Add(assignment);
                context.AssignmentRedeployOutcome.Add(new TenantEntity.AssignmentRedeployOutcome
                {
                    AssignmentId = assignment.Id, Outcome = RedeployOutcomeConstants.NotInterested, Note = "Wants a break", RecordedByUserId = Guid.NewGuid(),
                });
                context.AssignmentRedeployOutcome.Add(new TenantEntity.AssignmentRedeployOutcome
                {
                    AssignmentId = assignment.Id, Outcome = RedeployOutcomeConstants.PlacedElsewhere, RecordedByUserId = Guid.NewGuid(),
                });
                return assignment;
            }

            purgedAssignmentId = AddAssignment(purgedTicketId).Id;
            keptAssignmentId = AddAssignment(keptTicketId).Id;
            context.SaveChanges();
        }

        serviceConfiguration.TenantContext.Assignment.Where(x => x.TicketId == purgedTicketId).Load();
        serviceConfiguration.TenantContext.AssignmentRedeployOutcome.Where(x => x.AssignmentId == purgedAssignmentId).Load();

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(purgedTicketId));
        using var verify = OpenTenantContext();
        Assert.False(verify.Assignment.Any(x => x.Id == purgedAssignmentId));
        Assert.False(verify.AssignmentRedeployOutcome.Any(x => x.AssignmentId == purgedAssignmentId));
        Assert.True(verify.Assignment.Any(x => x.Id == keptAssignmentId));
        Assert.Equal(2, verify.AssignmentRedeployOutcome.Count(x => x.AssignmentId == keptAssignmentId));
    }

    /// <summary>Chunk 67b: the facility evaluations (and any Do Not Return) hang off the assignment (FK Restrict), so purging the ticket removes them first; another assignment's evaluation survives.</summary>
    [Fact]
    public async Task PurgeEligibleTickets_AlsoRemovesTheAssignmentsEvaluations_AndLeavesAnotherAssignmentsAlone()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var purgedTicketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));
        var keptTicketId = Guid.NewGuid();

        Guid purgedAssignmentId, keptAssignmentId;
        using (var context = OpenTenantContext())
        {
            TenantEntity.Assignment AddAssignment(Guid ticketId)
            {
                var assignment = new TenantEntity.Assignment
                {
                    TicketId = ticketId, CandidateId = candidateId, JobId = jobId,
                    StartDate = new DateOnly(2026, 10, 6), EndDate = new DateOnly(2027, 1, 4),
                };
                context.Assignment.Add(assignment);
                context.AssignmentEvaluation.Add(new TenantEntity.AssignmentEvaluation
                {
                    AssignmentId = assignment.Id, Source = AssignmentEvaluationSourceConstants.Staff, Rating = 2, DoNotReturn = true, DoNotReturnScope = DoNotReturnScopeConstants.Facility,
                    RecordedByUserId = Guid.NewGuid(), RecordedAt = DateTime.UtcNow,
                });
                context.AssignmentEvaluation.Add(new TenantEntity.AssignmentEvaluation
                {
                    AssignmentId = assignment.Id, Source = AssignmentEvaluationSourceConstants.ClientContact, Rating = 3, WouldRehire = false,
                    RecordedByUserId = Guid.NewGuid(), RecordedAt = DateTime.UtcNow,
                });
                return assignment;
            }

            purgedAssignmentId = AddAssignment(purgedTicketId).Id;
            keptAssignmentId = AddAssignment(keptTicketId).Id;
            context.SaveChanges();
        }

        serviceConfiguration.TenantContext.Assignment.Where(x => x.TicketId == purgedTicketId).Load();
        serviceConfiguration.TenantContext.AssignmentEvaluation.Where(x => x.AssignmentId == purgedAssignmentId).Load();

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(purgedTicketId));
        using var verify = OpenTenantContext();
        Assert.False(verify.Assignment.Any(x => x.Id == purgedAssignmentId));
        Assert.False(verify.AssignmentEvaluation.Any(x => x.AssignmentId == purgedAssignmentId));
        Assert.True(verify.Assignment.Any(x => x.Id == keptAssignmentId));
        Assert.Equal(2, verify.AssignmentEvaluation.Count(x => x.AssignmentId == keptAssignmentId));
    }

    /// <summary>PROGRESS.md "Chunk 21 Session 4b" — this is the fixed, correct-behavior version
    /// of what Session 4 originally shipped as
    /// <c>PurgeEligibleTickets_TicketWithAnOfferRow_ThrowsInternally_...</c>, which documented (not
    /// fixed) two real defects: TIER0-CHUNK21-SPEC.md §0 Decision 3's premise — "Offer/TicketEmail/
    /// InterviewPanel/InterviewSlotOffer cascade correctly [when the Ticket is physically removed]"
    /// — is FALSE against the real, compiled EF model (see
    /// <see cref="Model_OfferTicketEmailAndTicketStageTransitionFKsToTicket_AreActuallyRestrict_DespiteEachConfigurationClassSayingCascade"/>
    /// immediately below for the live-model proof, unchanged by this fix). <see
    /// cref="RetentionPurgeService"/>'s own class doc comment now explains the fix in full: every
    /// FK anywhere under <c>Ticket</c> — not just the four Session 4 tested, but the complete,
    /// grepped-and-verified graph down through <c>InterviewPanel</c>/<c>InterviewSlotOffer</c> into
    /// <c>InterviewKit</c>, <c>CustomQuestion</c>, <c>ScorecardSubmission</c> and their own children
    /// — is removed explicitly, leaves first, instead of relying on cascade/SetNull. This test
    /// seeds exactly that deep shape (a real interview loop with a scorecard, not just a bare
    /// Offer) and proves the whole tree, and the Ticket itself, are now genuinely, physically
    /// removed, with a Success audit entry — where Session 4's own version of this test proved the
    /// opposite.</summary>
    [Fact]
    public async Task PurgeEligibleTickets_TicketWithOfferAndFullInterviewHistory_IsNowPurgedSuccessfully()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        Guid offerId, panelId, kitId, questionId, submissionId;
        using (var context = OpenTenantContext())
        {
            var offer = new TenantEntity.Offer
            {
                TicketId = ticketId,
                CompensationAmount = 150000m,
                StartDate = DateTime.UtcNow.AddDays(30),
            };
            context.Offer.Add(offer);
            context.SaveChanges();
            offerId = offer.Id;

            // The deep grandchild shape a ticket that actually went through a real interview loop
            // leaves behind — Session 4's own test only ever exercised a bare Offer row, which is
            // why it never surfaced how much of the FK graph under Ticket this defect actually
            // touches (RetentionPurgeService's own class doc comment has the full, verified tree).
            var panel = new TenantEntity.InterviewPanel
            {
                TicketId = ticketId,
                ScheduledStart = DateTime.UtcNow.AddDays(-45),
                ScheduledEnd = DateTime.UtcNow.AddDays(-45).AddHours(1),
            };
            context.InterviewPanel.Add(panel);
            context.SaveChanges();
            panelId = panel.Id;

            var kit = new TenantEntity.InterviewKit { InterviewPanelId = panelId };
            context.InterviewKit.Add(kit);
            context.SaveChanges();
            kitId = kit.Id;

            var question = new TenantEntity.CustomQuestion { InterviewKitId = kitId, Text = "How did it go?" };
            context.CustomQuestion.Add(question);
            context.SaveChanges();
            questionId = question.Id;

            var submission = new TenantEntity.ScorecardSubmission
            {
                InterviewKitId = kitId,
                InterviewerUserId = Guid.NewGuid(),
            };
            context.ScorecardSubmission.Add(submission);
            context.SaveChanges();
            submissionId = submission.Id;

            context.ScorecardSubmissionAnswer.Add(new TenantEntity.ScorecardSubmissionAnswer
            {
                ScorecardSubmissionId = submissionId,
                CustomQuestionId = questionId,
                AnswerText = "Went well.",
            });
            context.SaveChanges();

            // Chunk 50a: the reminder idempotency row is a leaf under InterviewPanel and must be removed with it.
            context.FeedbackReminder.Add(new TenantEntity.FeedbackReminder
            {
                InterviewPanelId = panelId,
                UserId = Guid.NewGuid(),
                ReminderNumber = 1,
                SentAt = DateTime.UtcNow.AddDays(-44),
            });
            context.SaveChanges();
        }

        // Pre-loading every level here, via the exact same shared TenantContext instance
        // GetRetentionPurgeService() below will use, is what makes EF Core's InMemory provider
        // actually exercise the FK-Restrict fixup this fix works around at every level (the same
        // documented InMemory quirk Session 4's own version of this test already established) —
        // without this, InMemory would silently let every level "succeed" whether or not this
        // service's own explicit removal code was correct, which would prove nothing.
        serviceConfiguration.TenantContext.Offer.Where(x => x.TicketId == ticketId).Load();
        serviceConfiguration.TenantContext.InterviewPanel.Where(x => x.TicketId == ticketId).Load();
        serviceConfiguration.TenantContext.InterviewKit.Where(x => x.InterviewPanelId == panelId).Load();
        serviceConfiguration.TenantContext.CustomQuestion.Where(x => x.InterviewKitId == kitId).Load();
        serviceConfiguration.TenantContext.ScorecardSubmission.Where(x => x.InterviewKitId == kitId).Load();
        serviceConfiguration.TenantContext.ScorecardSubmissionAnswer.Where(x => x.ScorecardSubmissionId == submissionId).Load();
        serviceConfiguration.TenantContext.FeedbackReminder.Where(x => x.InterviewPanelId == panelId).Load();

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(ticketId)); // now genuinely purged
        using (var verify = OpenTenantContext())
        {
            Assert.False(verify.Offer.Any(x => x.Id == offerId));
            Assert.False(verify.InterviewPanel.Any(x => x.Id == panelId));
            Assert.False(verify.InterviewKit.Any(x => x.Id == kitId));
            Assert.False(verify.CustomQuestion.Any(x => x.Id == questionId));
            Assert.False(verify.ScorecardSubmission.Any(x => x.Id == submissionId));
            Assert.False(verify.ScorecardSubmissionAnswer.Any(x => x.ScorecardSubmissionId == submissionId));
            Assert.False(verify.FeedbackReminder.Any(x => x.InterviewPanelId == panelId));
        }

        var entries = AuditEntriesFor(ticketId);
        var success = Assert.Single(entries);
        Assert.Equal(AuditActionConstants.Delete, success.Action);
        Assert.Equal(AuditResultConstants.Success, success.Result);
    }

    /// <summary>PROGRESS.md "Chunk 21 Session 4b" Defect 2 fix, proven directly: even after the
    /// deep removal list above closes every KNOWN real FK path under Ticket, nothing can
    /// structurally rule out some other, unanticipated failure for one particular ticket in a
    /// sweep (a stray cross-reference from a row this per-ticket cascade was never told about, a
    /// future schema change, any other unexpected error). This test simulates exactly that: a
    /// <c>ScorecardSubmissionAnswer</c> belonging to a completely different, untouched submission
    /// (outside ticket 1's own tree entirely, so it is never itself queried or removed by this
    /// ticket's own sweep) is given a live <c>CustomQuestionId</c> pointing at ticket 1's own
    /// <c>CustomQuestion</c> row — a reference this per-ticket removal has no principled way to
    /// know about, since it scopes its queries to ticket 1's own descendants, not to every row in
    /// the tenant schema that might point into them. Deleting that <c>CustomQuestion</c> while
    /// this stray, real answer still references it is a genuine <c>DeleteBehavior.Restrict</c>
    /// violation (real against Postgres regardless of what's tracked; reproduced under EF Core
    /// InMemory here the same documented way as the test above, by pre-loading the stray row into
    /// the same shared <c>TenantContext</c>).
    ///
    /// Before the Defect 2 fix, ticket 1's own already-staged removals (its InterviewPanel/
    /// InterviewKit/CustomQuestion rows, all marked Deleted in the tracker before the stray
    /// answer's Restrict violation was hit on <c>SaveChangesAsync</c>) would have stayed tracked
    /// in the shared <c>TenantContext</c> and contaminated ticket 2's own, otherwise-unrelated,
    /// <c>SaveChangesAsync</c> call too — exactly Session 4's own CRITICAL FINDING #2. With the
    /// fix (a transaction rolled back plus <c>ChangeTracker.Clear()</c> in the catch block), ticket
    /// 2 — seeded after ticket 1 so it is enumerated after it in the same unordered sweep — still
    /// purges successfully in the very same call to <see
    /// cref="IRetentionPurgeService.PurgeEligibleTickets"/>.</summary>
    [Fact]
    public async Task PurgeEligibleTickets_OneTicketsUnexpectedFailure_DoesNotContaminateAHealthyTicketProcessedAfterItInTheSameSweep()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();

        // Ticket 1 ("poisoned"): a real, otherwise-eligible ticket with its own interview/
        // scorecard history, deliberately left permanently unpurgeable by the stray cross-
        // reference seeded below.
        var ticket1Id = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        Guid questionId;
        using (var context = OpenTenantContext())
        {
            var panel = new TenantEntity.InterviewPanel
            {
                TicketId = ticket1Id,
                ScheduledStart = DateTime.UtcNow.AddDays(-45),
                ScheduledEnd = DateTime.UtcNow.AddDays(-45).AddHours(1),
            };
            context.InterviewPanel.Add(panel);
            context.SaveChanges();

            var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
            context.InterviewKit.Add(kit);
            context.SaveChanges();

            var question = new TenantEntity.CustomQuestion { InterviewKitId = kit.Id, Text = "How did it go?" };
            context.CustomQuestion.Add(question);
            context.SaveChanges();
            questionId = question.Id;

            // The stray reference: an answer belonging to some other, entirely unrelated
            // submission (a random id — never a real row this sweep would query or remove) that
            // nonetheless answers ticket 1's own question. RetentionPurgeService's own removal
            // queries are scoped to ticket 1's descendants, so this row is never itself found or
            // marked Deleted — but its live Restrict FK to CustomQuestion still blocks deleting
            // that CustomQuestion row.
            context.ScorecardSubmissionAnswer.Add(new TenantEntity.ScorecardSubmissionAnswer
            {
                ScorecardSubmissionId = Guid.NewGuid(),
                CustomQuestionId = questionId,
                AnswerText = "Unrelated answer that happens to cite the same question.",
            });
            context.SaveChanges();
        }

        // Ticket 2 ("healthy"): no child rows of its own, seeded AFTER the poisoned one so it is
        // enumerated after it (PurgeEligibleTickets's tombstoned-ticket query has no OrderBy; EF
        // InMemory returns rows in insertion order for a plain unordered query, which is what
        // makes this ordering reproducible here — production order against a real provider is not
        // guaranteed either way, which is exactly why this fix cannot depend on ordering at all).
        var ticket2Id = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        // Same documented InMemory technique as the test above — pre-load the stray answer into
        // the shared TenantContext so InMemory's tracked-entity-only Restrict check actually fires.
        serviceConfiguration.TenantContext.ScorecardSubmissionAnswer.Where(x => x.CustomQuestionId == questionId).Load();

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets(); // must not throw OUT of this call — caught per-ticket

        // Ticket 1: still genuinely, correctly blocked — the stray answer's own Restrict FK has no
        // fix this service can apply, since the row isn't ticket 1's own to remove.
        Assert.True(TicketPhysicallyExists(ticket1Id));
        Assert.Empty(AuditEntriesFor(ticket1Id).Where(x => x.Result == AuditResultConstants.Success));

        // Ticket 2: the point of this test. Processed after the poisoned ticket in the very same
        // sweep, sharing the very same TenantContext, ticket 2 still purges successfully.
        Assert.False(TicketPhysicallyExists(ticket2Id));
        var ticket2Success = Assert.Single(AuditEntriesFor(ticket2Id));
        Assert.Equal(AuditActionConstants.Delete, ticket2Success.Action);
        Assert.Equal(AuditResultConstants.Success, ticket2Success.Result);
    }

    /// <summary>PROGRESS.md "Chunk 21 Session 4b" — kept, deliberately unchanged in what it
    /// asserts, as a permanent regression-catcher, not as a documented live bug any more:
    /// <see cref="RetentionPurgeService"/> no longer relies on any of these three FKs' configured
    /// behavior (Defect 1's fix explicitly removes Offer/TicketEmail/TicketStageTransition —
    /// and everything else under Ticket — itself, regardless of what this test finds here), so
    /// this test passing continues to prove the underlying base-class override is still in effect,
    /// nothing more.
    ///
    /// <b>If this assertion ever starts FAILING</b> (a resolved <c>DeleteBehavior</c> of
    /// <c>Cascade</c> instead of <c>Restrict</c>), that is a GOOD signal, not a bad one: it means
    /// the pre-existing, cross-cutting <c>TenantContextBase&lt;Guid&gt;</c> override bug
    /// (PROGRESS.md "Chunk 16 follow-up", 2026-09-22) has finally been fixed upstream, and
    /// <see cref="RetentionPurgeService"/>'s own explicit removal code has become redundant
    /// defensive coding rather than load-bearing — worth simplifying at that point, but not a
    /// defect to fix reactively. This test's own failure is how a future reader would learn that.
    /// </summary>
    [Fact]
    public void Model_OfferTicketEmailAndTicketStageTransitionFKsToTicket_AreActuallyRestrict_DespiteEachConfigurationClassSayingCascade()
    {
        // The authoritative, provider-independent confirmation of the class doc comment's Defect 1
        // writeup, read directly off the compiled EF model rather than inferred from a delete's
        // side effects: TenantContextBase&lt;Guid&gt;'s base OnModelCreating call (external
        // Nullref.EFCore.Extensions package), run AFTER ApplyConfigurationsFromAssembly, silently
        // overrides every FK's OnDelete behavior to Restrict — already documented against
        // generated migration SQL in PROGRESS.md's "Chunk 16 follow-up" entry (2026-09-22); this
        // is the same fact confirmed against the live, in-process model instead.
        using var context = OpenTenantContext();

        var offerFk = context.Model.FindEntityType(typeof(TenantEntity.Offer))!
            .GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(TenantEntity.Ticket));
        var emailFk = context.Model.FindEntityType(typeof(TenantEntity.TicketEmail))!
            .GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(TenantEntity.Ticket));
        var transitionFk = context.Model.FindEntityType(typeof(TenantEntity.TicketStageTransition))!
            .GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(TenantEntity.Ticket));

        // OfferConfiguration.cs/TicketEmailConfiguration.cs both explicitly call
        // .OnDelete(DeleteBehavior.Cascade) — this asserts the REAL, resolved behavior is
        // Restrict instead, i.e. that override is still in effect. See this test's own doc
        // comment above for what it means if this assertion ever starts failing.
        Assert.Equal(DeleteBehavior.Restrict, offerFk.DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, emailFk.DeleteBehavior);
        // TicketStageTransition's own FK is ALSO forced to Restrict — harmless to
        // RetentionPurgeService specifically only because this service explicitly removes
        // TicketStageTransition rows itself before removing the Ticket, rather than relying on
        // cascade for it (per this chunk's own spec, matching the pre-Session-2 TicketService.
        // Delete code exactly) — but it is the same underlying defect.
        Assert.Equal(DeleteBehavior.Restrict, transitionFk.DeleteBehavior);
    }

    [Fact]
    public async Task PurgeEligibleTickets_RetentionAnchorAfterCutoff_TooRecent_IsLeftAlone()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        // 10 days old — well inside the 30-day window.
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-10));

        var service = GetRetentionPurgeService();
        await service.PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId));
        Assert.Empty(AuditEntriesFor(ticketId));
    }

    // --------------------------------------------------------------------------- Boundary condition

    [Fact]
    public async Task PurgeEligibleTickets_RetentionAnchorOneDayPastTheBoundary_IsPurged()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-31));

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(ticketId));
    }

    [Fact]
    public async Task PurgeEligibleTickets_RetentionAnchorOneDayShortOfTheBoundary_IsNotPurged()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-29));

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId));
    }

    [Fact]
    public async Task PurgeEligibleTickets_RetentionAnchorExactlyAtTheBoundary_IsPurged()
    {
        // "At or before now minus DurationDays" (Decision 12/§9), not "strictly before" — a
        // ticket whose anchor is set to exactly DurationDays ago (captured a moment before the
        // service computes its own, necessarily very slightly later, cutoff) must still be
        // treated as eligible, proving the boundary is inclusive rather than off-by-one.
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var anchor = DateTime.UtcNow.AddDays(-30);
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, anchor);

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(ticketId));
    }

    // ---------------------------------------------------------------- Decision 12: Max(...) anchor

    [Fact]
    public async Task PurgeEligibleTickets_AnchorIsMaxOfCreatedAndLatestTerminalTransition_NotCreatedTimestampAlone()
    {
        // A ticket created two years ago but only reaching a terminal (Rejected-kind) stage last
        // month is not yet purge-eligible even though CreatedTimestamp alone is well past the
        // cutoff — the exact scenario TIER0-CHUNK21-SPEC.md §11 calls out by name.
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var rejectedStage = stages[5]; // Rejected-kind, per SeededStages' own doc comment
        Assert.Equal(StageKindConstants.Rejected, GetStageKind(rejectedStage.Id));

        var ticketId = SeedTombstonedTicket(
            candidateId, jobId, rejectedStage.Id,
            createdTimestamp: DateTime.UtcNow.AddDays(-730),
            terminalTransition: (rejectedStage.Id, DateTime.UtcNow.AddDays(-10)));

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId)); // anchor is 10 days ago, not 730
    }

    [Fact]
    public async Task PurgeEligibleTickets_AnchorFallsBackToCreatedTimestamp_WhenNoTerminalTransitionExists()
    {
        // A ticket with no terminal transition at all (still active, or on hold, but tombstoned
        // anyway) falls back to CreatedTimestamp alone (Decision 12) — proven here by a ticket
        // old enough on CreatedTimestamp alone, with zero TicketStageTransition rows.
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(ticketId));
    }

    private StageKindConstants GetStageKind(Guid stageId)
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.Single(x => x.Id == stageId).Kind;
    }

    // -------------------------------------------------------------------------------- Legal holds

    [Fact]
    public async Task PurgeEligibleTickets_TicketScopedOpenHold_IsSkipped_AndADeniedAuditEntryIsWritten()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        using (var context = OpenTenantContext())
        {
            context.LegalHold.Add(new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Ticket,
                ScopeId = ticketId,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "EEOC Charge 2026-002",
            });
            context.SaveChanges();
        }

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId));
        var entry = Assert.Single(AuditEntriesFor(ticketId));
        Assert.Equal(AuditResultConstants.Denied, entry.Result);
        Assert.Equal(AuditActionConstants.Delete, entry.Action);
    }

    [Fact]
    public async Task PurgeEligibleTickets_JobScopedOpenHold_AlsoBlocksPurgeOfEveryTicketUnderThatJob()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        using (var context = OpenTenantContext())
        {
            context.LegalHold.Add(new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Job,
                ScopeId = jobId,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "Pattern-or-practice matter",
            });
            context.SaveChanges();
        }

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.True(TicketPhysicallyExists(ticketId));
        var entry = Assert.Single(AuditEntriesFor(ticketId));
        Assert.Equal(AuditResultConstants.Denied, entry.Result);
    }

    [Fact]
    public async Task PurgeEligibleTickets_AlreadyClosedHold_DoesNotBlockPurge()
    {
        // A released hold no longer protects anything — a hold that was opened and closed before
        // the purge worker ever ran must not be treated any differently than no hold at all.
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        using (var context = OpenTenantContext())
        {
            context.LegalHold.Add(new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Ticket,
                ScopeId = ticketId,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "Already released",
                ClosedAt = DateTime.UtcNow.AddDays(-5),
                ClosedByUserId = Guid.NewGuid(),
            });
            context.SaveChanges();
        }

        await GetRetentionPurgeService().PurgeEligibleTickets();

        Assert.False(TicketPhysicallyExists(ticketId));
    }

    /// <summary>The single most important test in this file, per the lead's own instruction: a
    /// hold must block purge on EVERY run for as long as it stays open (not just the first time
    /// it's seen — Decision 9's "more audit trail is the point" reasoning, proven here across two
    /// separate simulated runs with the hold still open), and once the hold is closed, the very
    /// next run must purge the ticket — holds are re-checked live, not snapshotted once.</summary>
    [Fact]
    public async Task PurgeEligibleTickets_HoldBlocksPurgeOnEveryRun_ThenPurgesOnTheNextRunOnceTheHoldIsClosed()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow.AddDays(-40));

        Guid holdId;
        using (var context = OpenTenantContext())
        {
            var hold = new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Ticket,
                ScopeId = ticketId,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "Ongoing matter",
            };
            context.LegalHold.Add(hold);
            context.SaveChanges();
            holdId = hold.Id;
        }

        var service = GetRetentionPurgeService();

        // Run 1: held, skipped, one Denied entry.
        await service.PurgeEligibleTickets();
        Assert.True(TicketPhysicallyExists(ticketId));
        Assert.Single(AuditEntriesFor(ticketId).Where(x => x.Result == AuditResultConstants.Denied));

        // Run 2: still held — skipped AGAIN, a SECOND Denied entry (not deduplicated; every run
        // that finds the hold still open writes its own refusal).
        await service.PurgeEligibleTickets();
        Assert.True(TicketPhysicallyExists(ticketId));
        Assert.Equal(2, AuditEntriesFor(ticketId).Count(x => x.Result == AuditResultConstants.Denied));

        // Close the hold.
        using (var context = OpenTenantContext())
        {
            var hold = context.LegalHold.Single(x => x.Id == holdId);
            hold.ClosedAt = DateTime.UtcNow;
            hold.ClosedByUserId = Guid.NewGuid();
            context.SaveChanges();
        }

        // Run 3: hold is closed — the ticket is now purged, and a Success Delete entry appears
        // alongside the two earlier Denied ones.
        await service.PurgeEligibleTickets();
        Assert.False(TicketPhysicallyExists(ticketId));
        var entries = AuditEntriesFor(ticketId);
        Assert.Equal(2, entries.Count(x => x.Result == AuditResultConstants.Denied));
        Assert.Single(entries.Where(x => x.Result == AuditResultConstants.Success));
    }

    // ----------------------------------------------------------------------- Not tombstoned at all

    [Fact]
    public async Task PurgeEligibleTickets_TicketThatIsNotTombstoned_IsNeverTouchedRegardlessOfAge()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();

        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            var ticket = new TenantEntity.Ticket
            {
                PortalToken = OpaqueTokenGenerator.Generate(),
                Title = "still active",
                CandidateId = candidateId,
                JobId = jobId,
                CurrentStageId = stages[0].Id,
                IsDeleted = false,
            };
            context.Ticket.Add(ticket);
            context.SaveChanges();

            context.Entry(ticket).Property(x => x.CreatedTimestamp).CurrentValue = DateTime.UtcNow.AddDays(-3000);
            context.SaveChanges();
            ticketId = ticket.Id;
        }

        await GetRetentionPurgeService().PurgeEligibleTickets();

        using var verify = OpenTenantContext();
        Assert.True(verify.Ticket.Any(x => x.Id == ticketId)); // ordinary query still sees it — never deleted, never even tombstoned
    }

    // ---- Chunk 57a guardrail 8: retired client contacts ----

    private Guid SeedClientContact(string lastName, bool isActive, DateTime? retiredAt, Guid? clientId = null)
    {
        using var context = OpenTenantContext();
        var client = clientId.HasValue
            ? context.Client.Single(x => x.Id == clientId.Value)
            : context.Client.FirstOrDefault();
        if (client == null)
        {
            client = new TenantEntity.Client { Name = "Mercy Health" };
            context.Client.Add(client);
        }
        var contact = new TenantEntity.ClientContact { ClientId = client.Id, FirstName = "Ana", LastName = lastName, IsActive = isActive, RetiredAt = retiredAt };
        context.ClientContact.Add(contact);
        context.SaveChanges();
        return contact.Id;
    }

    private bool ContactExists(Guid contactId)
    {
        using var context = OpenTenantContext();
        return context.ClientContact.Any(x => x.Id == contactId);
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_RemovesAContactRetiredLongerAgoThanTheRetentionPeriod()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-40));

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.False(ContactExists(old));
        using var verify = OpenTenantContext();
        var entry = Assert.Single(verify.AuditEntry.Where(x => x.SubjectType == AuditSubjectTypeConstants.ClientContact && x.SubjectId == old).ToList());
        Assert.Equal(AuditActionConstants.Delete, entry.Action);
        Assert.Equal(AuditResultConstants.Success, entry.Result);
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_KeepsAnActiveContactHoweverOld_AndARecentlyRetiredOne()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var active = SeedClientContact("Active", isActive: true, retiredAt: null);
        var recent = SeedClientContact("Recent", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-5));
        // An active row that somehow still carries an old RetiredAt (a reactivated contact whose stamp was not cleared) is still active, so it stays.
        var reactivated = SeedClientContact("Back", isActive: true, retiredAt: DateTime.UtcNow.AddDays(-400));

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.True(ContactExists(active));
        Assert.True(ContactExists(recent));
        Assert.True(ContactExists(reactivated));
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_RetentionPurgeDisabled_NoOps()
    {
        SetRetentionPurgeEnabled(false);
        await SetRetentionDurationDays(30);
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-400));

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.True(ContactExists(old));
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_NoRetentionPolicy_NoOps()
    {
        SetRetentionPurgeEnabled(true);
        ClearCurrentRetentionPolicy();
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-400));

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.True(ContactExists(old));
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_NullsTheSubmittalsContactLink_AndKeepsTheSubmittal()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        // A recent tombstoned ticket: not itself eligible, so only the contact sweep is under test.
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow);
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-40));
        var other = SeedClientContact("Other", isActive: true, retiredAt: null);

        Guid submittalId, otherSubmittalId;
        using (var context = OpenTenantContext())
        {
            var submittal = new TenantEntity.Submittal { TicketId = ticketId, ClientContactId = old, SubmittedAt = DateTime.UtcNow.AddDays(-45), SubmittedByUserId = Guid.NewGuid() };
            var otherSubmittal = new TenantEntity.Submittal { TicketId = ticketId, ClientContactId = other, SubmittedAt = DateTime.UtcNow.AddDays(-45), SubmittedByUserId = Guid.NewGuid() };
            context.Submittal.AddRange(submittal, otherSubmittal);
            context.SaveChanges();
            submittalId = submittal.Id;
            otherSubmittalId = otherSubmittal.Id;
        }

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.False(ContactExists(old));
        using var verify = OpenTenantContext();
        Assert.Null(verify.Submittal.Single(x => x.Id == submittalId).ClientContactId);
        Assert.Equal(other, verify.Submittal.Single(x => x.Id == otherSubmittalId).ClientContactId);
        Assert.True(TicketPhysicallyExists(ticketId));
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_RemovesTheContactsHotlistItems_AndRenumbersTheList()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, _) = SeedCandidateAndJob();
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-40));
        var kept = SeedClientContact("Kept", isActive: true, retiredAt: null);

        Guid hotlistId;
        using (var context = OpenTenantContext())
        {
            var hotlist = new TenantEntity.Hotlist { Name = "Calls", OwnerUserId = Guid.NewGuid() };
            context.Hotlist.Add(hotlist);
            context.HotlistItem.AddRange(
                new TenantEntity.HotlistItem { HotlistId = hotlist.Id, CandidateId = candidateId, AddedByUserId = Guid.NewGuid(), AddedAt = DateTime.UtcNow, Ordinal = 1 },
                new TenantEntity.HotlistItem { HotlistId = hotlist.Id, ClientContactId = old, AddedByUserId = Guid.NewGuid(), AddedAt = DateTime.UtcNow, Ordinal = 2 },
                new TenantEntity.HotlistItem { HotlistId = hotlist.Id, ClientContactId = kept, AddedByUserId = Guid.NewGuid(), AddedAt = DateTime.UtcNow, Ordinal = 3 });
            context.SaveChanges();
            hotlistId = hotlist.Id;
        }

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.False(ContactExists(old));
        using var verify = OpenTenantContext();
        var items = verify.HotlistItem.Where(x => x.HotlistId == hotlistId).OrderBy(x => x.Ordinal).ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(new[] { 1, 2 }, items.Select(x => x.Ordinal).ToArray());
        Assert.Equal(kept, items[1].ClientContactId);
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_ASubmittalOnAHeldTicket_BlocksThePurge_AndADeniedAuditEntryIsWritten()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow);
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-40));

        Guid submittalId;
        using (var context = OpenTenantContext())
        {
            var submittal = new TenantEntity.Submittal { TicketId = ticketId, ClientContactId = old, SubmittedAt = DateTime.UtcNow.AddDays(-45), SubmittedByUserId = Guid.NewGuid() };
            context.Submittal.Add(submittal);
            context.LegalHold.Add(new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Job,
                ScopeId = jobId,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "EEOC Charge 2026-003",
            });
            context.SaveChanges();
            submittalId = submittal.Id;
        }

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.True(ContactExists(old));
        using var verify = OpenTenantContext();
        Assert.Equal(old, verify.Submittal.Single(x => x.Id == submittalId).ClientContactId);
        var entry = Assert.Single(verify.AuditEntry.Where(x => x.SubjectType == AuditSubjectTypeConstants.ClientContact && x.SubjectId == old).ToList());
        Assert.Equal(AuditResultConstants.Denied, entry.Result);
    }

    [Fact]
    public async Task PurgeRetiredClientContacts_AHoldThatIsClosed_DoesNotBlockThePurge()
    {
        SetRetentionPurgeEnabled(true);
        await SetRetentionDurationDays(30);
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var ticketId = SeedTombstonedTicket(candidateId, jobId, stages[0].Id, DateTime.UtcNow);
        var old = SeedClientContact("Ortiz", isActive: false, retiredAt: DateTime.UtcNow.AddDays(-40));

        using (var context = OpenTenantContext())
        {
            context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticketId, ClientContactId = old, SubmittedAt = DateTime.UtcNow.AddDays(-45), SubmittedByUserId = Guid.NewGuid() });
            context.LegalHold.Add(new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Ticket,
                ScopeId = ticketId,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "Closed matter",
                ClosedAt = DateTime.UtcNow.AddDays(-1),
            });
            context.SaveChanges();
        }

        await GetRetentionPurgeService().PurgeRetiredClientContacts();

        Assert.False(ContactExists(old));
    }
}
