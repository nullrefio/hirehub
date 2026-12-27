using System.Text.Json;
using System.Text.RegularExpressions;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>
/// Chunk 54c: the ending-soon redeployment queue. Today is 2026-09-30 (the board-signals clock). The window edges, the top three matches and their ranking (including the 21-day start term and the licence term),
/// the reasons, visibility (confidential and job-scoped), "Add to pipeline" (exactly one ticket per clinician and job, idempotent, audited), the outcome log, and that nothing in an answer is money or demographic.
/// </summary>
public class AssignmentRedeploymentServiceTests : CredentialReadinessTestBase
{
    private sealed class FixedClockRedeploymentService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, ITicketService ticketService, IAuditService auditService, DateOnly today)
        : AssignmentRedeploymentService(serviceConfiguration, jobAuthorizationService, ticketService, auditService)
    {
        protected override DateOnly Today() => today;
    }

    private AssignmentRedeploymentService Service()
        => GetService<FixedClockRedeploymentService>(GetJobAuthorizationService(), GetTicketService(), GetService<AuditService>(), Today);

    private static readonly DateOnly Ending = Today.AddDays(20);

    /// <summary>A clinician (candidate with e-mail) hired on the world's job with an assignment running <paramref name="startOffset"/> to <paramref name="endOffset"/> days from today.</summary>
    private (Guid CandidateId, Guid TicketId, Guid AssignmentId) Placed(World world, string first, string email, int startOffset = -70, int endOffset = 20, AssignmentStatusConstants? stored = null, Guid? jobId = null)
    {
        var candidate = SeedCandidate(first, "Nurse");
        SetEmail(candidate, email);
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidate, jobId: jobId);
        return (candidate, ticket, SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored));
    }

    private void SetSpecialty(Guid jobId, string specialty)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).Specialty = specialty;
        context.SaveChanges();
    }

    /// <summary>An open job on the world's pipeline starting <paramref name="startsAfterEnd"/> days after <see cref="Ending"/> (no start date when null).</summary>
    private Guid OpenJob(World world, string title, string specialty = "ICU", string? location = "Austin, TX", int? startsAfterEnd = null, string? shift = null,
        bool isOpen = true, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job
        {
            Title = title, PipelineId = world.PipelineId, IsOpen = isOpen, IsConfidential = confidential, Specialty = specialty, Location = location, Shift = shift, Facility = "Oak Valley",
            StartDate = startsAfterEnd == null ? null : Ending.AddDays(startsAfterEnd.Value).ToDateTime(TimeOnly.MinValue), DurationWeeks = startsAfterEnd == null ? null : 13,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private void SetAvailability(string email, params string[] specialties)
    {
        using var context = OpenTenantContext();
        var key = email.Trim().ToLowerInvariant();
        var party = context.Party.FirstOrDefault(x => x.CandidateEmail == key);
        if (party == null)
        {
            party = new TenantEntity.Party { CandidateEmail = key };
            context.Party.Add(party);
        }

        context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability { PartyId = party.Id, Specialties = specialties.ToList() });
        context.SaveChanges();
    }

    private int AuditCount(AuditSubjectTypeConstants subject, Guid id, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == subject && x.SubjectId == id && x.Action == action);
    }

    private int TicketCount(Guid candidateId, Guid jobId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.Count(x => x.CandidateId == candidateId && x.JobId == jobId);
    }

    // ---- the window

    [Fact]
    public async Task AnEmptyTenant_ReturnsAnEmptyQueue_ForTwentyEightDaysByDefault()
    {
        SignInAsAdmin();

        var queue = await Service().ListEndingSoon();

        Assert.Empty(queue.Items);
        Assert.Equal(Today, queue.Today);
        Assert.Equal(28, queue.Days);
        Assert.False(queue.Truncated);
    }

    [Fact]
    public async Task TheWindowRunsFromTodayThroughTodayPlusDays_BothEdgesIncluded_SoonestFirst()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Far", "far@candidate.test", endOffset: 28);
        Placed(world, "Today", "today@candidate.test", endOffset: 0);
        Placed(world, "Mid", "mid@candidate.test", endOffset: 9);
        Placed(world, "TooFar", "toofar@candidate.test", endOffset: 29);
        Placed(world, "Gone", "gone@candidate.test", startOffset: -90, endOffset: -1);

        var queue = await Service().ListEndingSoon();

        Assert.Equal(new[] {"Today Nurse", "Mid Nurse", "Far Nurse"}, queue.Items.Select(x => x.CandidateName).ToArray());
        Assert.Equal(new[] {0, 9, 28}, queue.Items.Select(x => x.DaysLeft).ToArray());
    }

    [Fact]
    public async Task TheLookAheadIsTheCallersChoice_AndIsRefusedOutsideOneToNinety()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Near", "near@candidate.test", endOffset: 10);
        Placed(world, "Later", "later@candidate.test", endOffset: 60);

        Assert.Equal(new[] {"Near Nurse"}, (await Service().ListEndingSoon(14)).Items.Select(x => x.CandidateName).ToArray());
        Assert.Equal(2, (await Service().ListEndingSoon(90)).Items.Count);
        Assert.Equal("invalid_days", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().ListEndingSoon(0))).Code);
        Assert.Equal("invalid_days", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().ListEndingSoon(91))).Code);
    }

    [Fact]
    public async Task OnlyActiveAssignmentsAreQueued_NotEndedEarly_NotCancelled_NotScheduled()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Placed(world, "Active", "a@candidate.test", endOffset: 10);
        Placed(world, "Early", "b@candidate.test", endOffset: 10, stored: AssignmentStatusConstants.EndedEarly);
        Placed(world, "Cancelled", "c@candidate.test", endOffset: 10, stored: AssignmentStatusConstants.Cancelled);
        Placed(world, "Scheduled", "d@candidate.test", startOffset: 3, endOffset: 95);
        Placed(world, "Starts", "e@candidate.test", startOffset: 0, endOffset: 12);

        var queue = await Service().ListEndingSoon();

        Assert.Equal(new[] {"Active Nurse", "Starts Nurse"}, queue.Items.Select(x => x.CandidateName).ToArray());
    }

    [Fact]
    public async Task AnExtensionCarriesTheExtendedEnd_AndCountsTheExtensions()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ext", "ext@candidate.test", endOffset: 10);
        using (var context = OpenTenantContext())
        {
            context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension { AssignmentId = assignment, PreviousEndDate = Today.AddDays(-5), NewEndDate = Today.AddDays(10), CreatedByUserId = Guid.NewGuid() });
            context.SaveChanges();
        }

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.Equal(Today.AddDays(10), item.EndDate);
        Assert.Equal(1, item.ExtensionCount);
    }

    // ---- matches, ranking and reasons

    [Fact]
    public async Task EachRowCarriesTheTopThreeJobs_RankedByTheStartWindow_WithReasonsInWords()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        OpenJob(world, "Starts +40", startsAfterEnd: 40);
        var plus10 = OpenJob(world, "Starts +10", startsAfterEnd: 10);
        var plus2 = OpenJob(world, "Starts +2", startsAfterEnd: 2);
        OpenJob(world, "No start date");
        var plus20 = OpenJob(world, "Starts +20", startsAfterEnd: 20);

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.Equal(new[] {plus2, plus10, plus20}, item.Matches.Select(x => x.JobId).ToArray());
        Assert.Equal(new int?[] {2, 10, 20}, item.Matches.Select(x => x.StartsDaysAfterEnd).ToArray());
        var first = item.Matches[0];
        Assert.Contains("Starts 2 days after the end date", first.Reasons);
        Assert.Contains("ICU, same as the current job", first.Reasons);
        Assert.All(item.Matches, m => Assert.NotEmpty(m.Reasons));
        Assert.False(item.UsedAvailability);
    }

    [Fact]
    public async Task AJobThatStartsTheDayTheAssignmentEnds_OrBeforeIt_GetsNoStartBonus()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        var sameDay = OpenJob(world, "Same day", startsAfterEnd: 0);
        var before = OpenJob(world, "Before", startsAfterEnd: -5);
        var dayAfter = OpenJob(world, "Day after", startsAfterEnd: 1);

        var matches = Assert.Single((await Service().ListEndingSoon()).Items).Matches;

        Assert.Equal(dayAfter, matches[0].JobId);
        Assert.Contains("Starts the day after the end date", matches[0].Reasons);
        Assert.Equal(new[] {sameDay, before}.OrderBy(x => x).ToArray(), matches.Skip(1).Select(x => x.JobId).OrderBy(x => x).ToArray());
        Assert.DoesNotContain(matches.Skip(1).SelectMany(x => x.Reasons), x => x.StartsWith("Starts"));
    }

    [Fact]
    public async Task AStateTheWalletHoldsALicenceFor_RanksAboveOneItDoesNot_AndSaysSo()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        Guid typeId;
        using (var context = OpenTenantContext())
        {
            var type = new TenantEntity.CredentialType { Name = "State licence", Category = CredentialCategoryConstants.License };
            context.CredentialType.Add(type);
            context.SaveChanges();
            typeId = type.Id;
        }

        var credentialId = Give(AdaEmail, typeId, expiresOn: Today.AddDays(400));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credentialId).IssuingState = "TX";
            context.SaveChanges();
        }

        OpenJob(world, "Oregon job", location: "Portland, OR", startsAfterEnd: 5);
        var texas = OpenJob(world, "Texas job", location: "Austin, TX", startsAfterEnd: 5);

        var matches = Assert.Single((await Service().ListEndingSoon()).Items).Matches;

        Assert.Equal(texas, matches[0].JobId);
        Assert.Contains("TX licence", matches[0].Reasons);
        Assert.DoesNotContain(matches[1].Reasons, x => x.EndsWith("licence"));
    }

    [Fact]
    public async Task AnExpiredLicenceIsNotAReason()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        Guid typeId;
        using (var context = OpenTenantContext())
        {
            var type = new TenantEntity.CredentialType { Name = "State licence", Category = CredentialCategoryConstants.License };
            context.CredentialType.Add(type);
            context.SaveChanges();
            typeId = type.Id;
        }

        var credentialId = Give(AdaEmail, typeId, expiresOn: Today.AddDays(5));   // lapses before the last day
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credentialId).IssuingState = "TX";
            context.SaveChanges();
        }

        OpenJob(world, "Texas job", location: "Austin, TX", startsAfterEnd: 5);

        var match = Assert.Single(Assert.Single((await Service().ListEndingSoon()).Items).Matches);

        Assert.DoesNotContain("TX licence", match.Reasons);
    }

    [Fact]
    public async Task ACompactLicence_IsALicenceReasonForEveryMemberState_ButNotForAStateOutsideTheCompact()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        Guid typeId;
        using (var context = OpenTenantContext())
        {
            var type = new TenantEntity.CredentialType { Name = "Compact (NLC) licence", Category = CredentialCategoryConstants.License };
            context.CredentialType.Add(type);
            context.SaveChanges();
            typeId = type.Id;
        }

        var credentialId = Give(AdaEmail, typeId, expiresOn: Today.AddDays(400));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credentialId).IssuingState = "FL";    // the home state; Texas is a compact member too
            context.SaveChanges();
        }

        var oregon = OpenJob(world, "Oregon job", location: "Portland, OR", startsAfterEnd: 5);
        var texas = OpenJob(world, "Texas job", location: "Austin, TX", startsAfterEnd: 5);

        var matches = (await Service().ListEndingSoon()).Items.Single().Matches;

        Assert.Equal(texas, matches[0].JobId);
        Assert.Contains("TX licence", matches[0].Reasons);
        Assert.Equal(oregon, matches[1].JobId);
        Assert.DoesNotContain(matches[1].Reasons, x => x.EndsWith("licence"));
    }

    [Fact]
    public async Task APtCompactPrivilege_IsALicenceReasonForItsOwnStateOnly_NeverExpanded()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        Guid typeId;
        using (var context = OpenTenantContext())
        {
            var type = new TenantEntity.CredentialType { Name = "PT Compact privilege", Category = CredentialCategoryConstants.License };
            context.CredentialType.Add(type);
            context.SaveChanges();
            typeId = type.Id;
        }

        var credentialId = Give(AdaEmail, typeId, expiresOn: Today.AddDays(400));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credentialId).IssuingState = "OR";
            context.SaveChanges();
        }

        var oregon = OpenJob(world, "Oregon job", location: "Portland, OR", startsAfterEnd: 5);
        var texas = OpenJob(world, "Texas job", location: "Austin, TX", startsAfterEnd: 5);

        var matches = (await Service().ListEndingSoon()).Items.Single().Matches;

        Assert.Equal(oregon, matches[0].JobId);
        Assert.Contains("OR licence", matches[0].Reasons);
        Assert.Equal(texas, matches[1].JobId);
        Assert.DoesNotContain(matches[1].Reasons, x => x.EndsWith("licence"));
    }

    [Fact]
    public async Task ALicenceStaffHaveNotVerified_IsNotAReason()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        Guid typeId;
        using (var context = OpenTenantContext())
        {
            var type = new TenantEntity.CredentialType { Name = "State licence", Category = CredentialCategoryConstants.License };
            context.CredentialType.Add(type);
            context.SaveChanges();
            typeId = type.Id;
        }

        var credentialId = Give(AdaEmail, typeId, CandidateCredentialStatusConstants.Submitted, Today.AddDays(400));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credentialId).IssuingState = "TX";
            context.SaveChanges();
        }

        OpenJob(world, "Texas job", location: "Austin, TX", startsAfterEnd: 5);

        var match = Assert.Single(Assert.Single((await Service().ListEndingSoon()).Items).Matches);

        Assert.DoesNotContain("TX licence", match.Reasons);
    }

    [Fact]
    public async Task TheCliniciansOwnAvailabilityWins_AJobOutsideTheirSpecialtyIsNotOffered()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        SetAvailability(AdaEmail, "Telemetry");
        OpenJob(world, "ICU job", specialty: "ICU", startsAfterEnd: 3);
        var tele = OpenJob(world, "Tele job", specialty: "Telemetry", startsAfterEnd: 9);

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.True(item.UsedAvailability);
        var match = Assert.Single(item.Matches);
        Assert.Equal(tele, match.JobId);
        Assert.Contains("Telemetry", match.Reasons);
    }

    [Fact]
    public async Task WithNoAvailabilityOnFile_AJobInAnotherSpecialtyIsStillLeftOut()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        OpenJob(world, "Paediatrics", specialty: "Paediatrics", startsAfterEnd: 3);

        Assert.Empty(Assert.Single((await Service().ListEndingSoon()).Items).Matches);
    }

    [Fact]
    public async Task AClosedJobAndTheCurrentJobAreNeverOffered()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).IsOpen = true;
            context.SaveChanges();
        }

        Placed(world, "Ada", AdaEmail);
        OpenJob(world, "Closed", isOpen: false, startsAfterEnd: 3);
        var open = OpenJob(world, "Open", startsAfterEnd: 4);

        var matches = Assert.Single((await Service().ListEndingSoon()).Items).Matches;

        Assert.Equal(new[] {open}, matches.Select(x => x.JobId).ToArray());
    }

    [Fact]
    public async Task AJobTheClinicianAlreadyHasATicketFor_IsMarkedInPipeline_WithThatTicket()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (candidate, _, _) = Placed(world, "Ada", AdaEmail);
        var job = OpenJob(world, "Open", startsAfterEnd: 4);
        var other = OpenJob(world, "Other", startsAfterEnd: 8);
        var existing = SeedTicket(world, candidateId: candidate, jobId: job);

        var matches = Assert.Single((await Service().ListEndingSoon()).Items).Matches;

        var inPipeline = matches.Single(x => x.JobId == job);
        Assert.True(inPipeline.InPipeline);
        Assert.Equal(existing, inPipeline.TicketId);
        Assert.False(matches.Single(x => x.JobId == other).InPipeline);
    }

    // ---- visibility

    [Fact]
    public async Task AnAssignmentOnAConfidentialJobIsHiddenFromSomeoneWithoutAccess()
    {
        var world = SeedWorld(confidentialJob: true);
        Placed(world, "Ada", AdaEmail);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        Assert.Empty((await Service().ListEndingSoon()).Items);

        SignInAsAdmin();
        Assert.Single((await Service().ListEndingSoon()).Items);
    }

    [Fact]
    public async Task ACallerWithoutTheBoardSeesOnlyAssignmentsOnJobsTheyAreGrantedOn()
    {
        var world = SeedWorld();
        var granted = SeedJob(world, title: "Granted job");
        Placed(world, "Visible", "a@candidate.test", jobId: granted);
        Placed(world, "Hidden", "b@candidate.test");
        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        GrantJobRole(granted, viewer);

        var queue = await Service().ListEndingSoon();

        Assert.Equal(new[] {"Visible Nurse"}, queue.Items.Select(x => x.CandidateName).ToArray());
    }

    [Fact]
    public async Task AConfidentialJobIsNotOffered_ToSomeoneWhoCannotSeeIt()
    {
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        Placed(world, "Ada", AdaEmail);
        var secret = OpenJob(world, "Secret", confidential: true, startsAfterEnd: 3);
        OpenJob(world, "Public", startsAfterEnd: 6);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        var visible = Assert.Single((await Service().ListEndingSoon()).Items).Matches;
        Assert.DoesNotContain(visible, x => x.JobId == secret);

        SignInAsAdmin();
        Assert.Contains(Assert.Single((await Service().ListEndingSoon()).Items).Matches, x => x.JobId == secret);
    }

    // ---- no money, nothing demographic

    [Fact]
    public async Task NoFieldOrValueInTheQueueIsMoney_OrAboutThePerson()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);
        using (var context = OpenTenantContext())
        {
            var entity = context.Assignment.Single(x => x.Id == assignment);
            entity.PayRate = 51.25m;
            entity.BillRate = 73.5m;
            entity.RatePeriod = AssignmentRatePeriodConstants.Hourly;
            context.SaveChanges();
        }

        OpenJob(world, "Open", startsAfterEnd: 4);
        var queue = await Service().ListEndingSoon();
        await Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested });
        queue = await Service().ListEndingSoon();

        var json = JsonSerializer.Serialize(queue);
        Assert.DoesNotContain("51.25", json);
        Assert.DoesNotContain("73.5", json);
        var banned = new[] {"rate", "pay", "bill", "margin", "gender", "ethnicity", "race", "age", "birth", "disability", "veteran"};
        foreach (var type in new[] {typeof(EndingSoonModel), typeof(EndingSoonAssignmentModel), typeof(RedeployMatchModel), typeof(RedeployOutcomeModel), typeof(RedeployResultModel)})
        {
            foreach (var property in type.GetProperties())
            {
                var words = Regex.Split(property.Name, "(?<!^)(?=[A-Z])").Select(x => x.ToLowerInvariant());
                Assert.Empty(words.Intersect(banned));
            }
        }
    }

    // ---- Add to pipeline

    [Fact]
    public async Task Redeploy_CreatesOneTicket_WithSourceRedeployment_ForTheClinicianAndJob_AndAuditsIt()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (candidate, _, assignment) = Placed(world, "Ada", AdaEmail);
        var job = OpenJob(world, "Open", startsAfterEnd: 4);

        var result = await Service().Redeploy(assignment, new RedeployModel { JobId = job });

        Assert.True(result.Created);
        Assert.Equal(job, result.JobId);
        Assert.Equal("Open", result.JobTitle);
        Assert.Equal(1, TicketCount(candidate, job));
        using (var context = OpenTenantContext())
        {
            var ticket = context.Ticket.Single(x => x.Id == result.TicketId);
            Assert.Equal("Redeployment", ticket.Source);
            Assert.Equal(candidate, ticket.CandidateId);
            Assert.Equal(job, ticket.JobId);
        }

        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Ticket, result.TicketId, AuditActionConstants.Create));
    }

    [Fact]
    public async Task Redeploy_IsIdempotent_TheSecondCallReturnsTheSameTicket_AndAddsNothingOrAudit()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (candidate, _, assignment) = Placed(world, "Ada", AdaEmail);
        var job = OpenJob(world, "Open", startsAfterEnd: 4);

        var first = await Service().Redeploy(assignment, new RedeployModel { JobId = job });
        var second = await Service().Redeploy(assignment, new RedeployModel { JobId = job });

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.TicketId, second.TicketId);
        Assert.Equal(1, TicketCount(candidate, job));
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Ticket, first.TicketId, AuditActionConstants.Create));
    }

    [Fact]
    public async Task Redeploy_ATicketThatAlreadyExists_AnyStageOrSource_IsTheAnswer()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (candidate, _, assignment) = Placed(world, "Ada", AdaEmail);
        var job = OpenJob(world, "Open", startsAfterEnd: 4);
        var existing = SeedTicket(world, stageId: world.RejectedStageId, candidateId: candidate, jobId: job);

        var result = await Service().Redeploy(assignment, new RedeployModel { JobId = job });

        Assert.False(result.Created);
        Assert.Equal(existing, result.TicketId);
        Assert.Equal(1, TicketCount(candidate, job));
    }

    [Fact]
    public async Task Redeploy_RefusesTheCurrentJob_AClosedJob_AndACancelledAssignment()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);
        var closed = OpenJob(world, "Closed", isOpen: false);
        var (_, _, cancelled) = Placed(world, "Cancelled", "cancelled@candidate.test", stored: AssignmentStatusConstants.Cancelled);
        var open = OpenJob(world, "Open");

        Assert.Equal("same_job", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Redeploy(assignment, new RedeployModel { JobId = world.JobId }))).Code);
        Assert.Equal("job_closed", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Redeploy(assignment, new RedeployModel { JobId = closed }))).Code);
        Assert.Equal("assignment_cancelled", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Redeploy(cancelled, new RedeployModel { JobId = open }))).Code);
    }

    [Fact]
    public async Task Redeploy_IsA404_ForAnAssignmentOrJobTheCallerCannotSee_AndForOneThatDoesNotExist()
    {
        var world = SeedWorld(confidentialJob: true);
        var (_, _, hiddenAssignment) = Placed(world, "Ada", AdaEmail);
        var visibleWorld = SeedWorld();
        var (_, _, visibleAssignment) = Placed(visibleWorld, "Bea", "bea@candidate.test");
        var secretJob = OpenJob(visibleWorld, "Secret", confidential: true);
        var open = OpenJob(visibleWorld, "Open");
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Redeploy(hiddenAssignment, new RedeployModel { JobId = open }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Redeploy(Guid.NewGuid(), new RedeployModel { JobId = open }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Redeploy(visibleAssignment, new RedeployModel { JobId = secretJob }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Redeploy(visibleAssignment, new RedeployModel { JobId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task Redeploy_AnEmptyJobIdIsRefused()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);

        // The model's own validation (the controller's 400); the exact exception type is the base library's.
        await Assert.ThrowsAnyAsync<Exception>(() => Service().Redeploy(assignment, new RedeployModel { JobId = Guid.Empty }));
    }

    // ---- outcomes

    [Fact]
    public async Task RecordOutcome_LogsWhoAndWhat_TrimsTheNote_AuditsIt_AndChangesNothingElse()
    {
        var admin = SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);

        var saved = await Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.Extending, Note = "  Staying until December  " });

        Assert.Equal(RedeployOutcomeConstants.Extending, saved.Outcome);
        Assert.Equal("Staying until December", saved.Note);
        Assert.Equal(admin, saved.RecordedByUserId);
        Assert.Equal(assignment, saved.AssignmentId);
        using (var context = OpenTenantContext())
        {
            var row = Assert.Single(context.AssignmentRedeployOutcome.Where(x => x.AssignmentId == assignment).ToList());
            Assert.Equal("Staying until December", row.Note);
            Assert.Equal(Today.AddDays(20), context.Assignment.Single(x => x.Id == assignment).EndDate);   // "Extending" does not extend
        }

        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Assignment, assignment, AuditActionConstants.Update));
    }

    [Fact]
    public async Task RecordOutcome_AnEmptyNoteIsStoredAsNone()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);

        var saved = await Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested, Note = "   " });

        Assert.Null(saved.Note);
    }

    [Fact]
    public async Task RecordOutcome_TheQueueShowsTheNewest_AndTheHistoryIsKept()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);

        await Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested, Note = "First" });
        await Task.Delay(20);
        await Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.PlacedElsewhere, Note = "Second" });

        var item = Assert.Single((await Service().ListEndingSoon()).Items);
        Assert.Equal(RedeployOutcomeConstants.PlacedElsewhere, item.LastOutcome!.Outcome);
        Assert.Equal("Second", item.LastOutcome.Note);
        using var context = OpenTenantContext();
        Assert.Equal(2, context.AssignmentRedeployOutcome.Count(x => x.AssignmentId == assignment));
    }

    [Fact]
    public async Task RecordOutcome_RefusesANoteOverFiveHundredCharacters_AndAnUnknownOutcome()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);

        await Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested, Note = new string('x', 500) });
        await Assert.ThrowsAnyAsync<Exception>(() => Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested, Note = new string('x', 501) }));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = (RedeployOutcomeConstants)99 }));

        using var context = OpenTenantContext();
        Assert.Equal(1, context.AssignmentRedeployOutcome.Count(x => x.AssignmentId == assignment));
    }

    [Fact]
    public async Task RecordOutcome_IsA404_ForAnAssignmentTheCallerCannotSee()
    {
        var world = SeedWorld(confidentialJob: true);
        var (_, _, assignment) = Placed(world, "Ada", AdaEmail);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().RecordOutcome(assignment, new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().RecordOutcome(Guid.NewGuid(), new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested }));
    }

    // ---- Chunk 67b: Do Not Return

    private void PutJobAt(Guid jobId, Guid facilityId)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).FacilityId = facilityId;
        context.SaveChanges();
    }

    // ---- Chunk 68c: the distance reason

    private void PutFacilityPoint(Guid facilityId, Nullref.HireHub.Geo.GeoPoint point)
    {
        using var context = OpenTenantContext();
        var facility = context.Facility.Single(x => x.Id == facilityId);
        facility.Latitude = point.Latitude;
        facility.Longitude = point.Longitude;
        context.SaveChanges();
    }

    private void SetHome(Guid candidateId, Nullref.HireHub.Geo.GeoPoint? point)
    {
        using var context = OpenTenantContext();
        var row = context.Candidate.Single(x => x.Id == candidateId);
        row.HomeLatitude = point?.Latitude;
        row.HomeLongitude = point?.Longitude;
        context.SaveChanges();
    }

    [Fact]
    public async Task TheStaffMatches_CarryTheDistanceReason_WhenBothPointsAreKnown_AndNoneWhenNot()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (candidate, _, _) = Placed(world, "Ada", AdaEmail);
        var (_, facility) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var near = OpenJob(world, "Near", startsAfterEnd: 2);
        PutJobAt(near, facility);
        var origin = new Nullref.HireHub.Geo.GeoPoint(45.5, -122.7);
        PutFacilityPoint(facility, origin);
        SetHome(candidate, new Nullref.HireHub.Geo.GeoPoint(origin.Latitude + 12d / Nullref.HireHub.Geo.GeoMath.EarthRadiusMiles * 180d / Math.PI, origin.Longitude));

        var withHome = Assert.Single(Assert.Single((await Service().ListEndingSoon()).Items).Matches);
        SetHome(candidate, null);
        var withoutHome = Assert.Single(Assert.Single((await Service().ListEndingSoon()).Items).Matches);

        Assert.Contains("About 12 mi from home", withHome.Reasons);
        Assert.DoesNotContain(withoutHome.Reasons, x => x.Contains("from home"));
        Assert.All(new[] { withHome, withoutHome }, m => Assert.DoesNotContain(m.Reasons, x => x.Contains("Do Not Return")));
    }

    [Fact]
    public async Task ADoNotReturnJob_StaysDropped_EvenWhenItIsTheNearestOne()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (candidate, _, _) = Placed(world, "Ada", AdaEmail);
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var barred = OpenJob(world, "At St. Mary's", startsAfterEnd: 2);
        PutJobAt(barred, stMarys);
        var origin = new Nullref.HireHub.Geo.GeoPoint(45.5, -122.7);
        PutFacilityPoint(stMarys, origin);
        SetHome(candidate, origin);
        SeedEvaluatedPlacement(candidate, stMarys);

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.Empty(item.Matches);
    }

    [Fact]
    public async Task ADoNotReturnJob_IsDroppedFromTheMatches_AndTheRowCarriesTheStaffNote()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (candidate, _, _) = Placed(world, "Ada", AdaEmail);
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var (_, elsewhere) = SeedClientWithFacility("Sutter Health", "Sutter General");
        var barred = OpenJob(world, "At St. Mary's", startsAfterEnd: 2);
        var fine = OpenJob(world, "Elsewhere", startsAfterEnd: 5);
        PutJobAt(barred, stMarys);
        PutJobAt(fine, elsewhere);
        SeedEvaluatedPlacement(candidate, stMarys);

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.Equal([fine], item.Matches.Select(x => x.JobId));
        Assert.Equal(["Not matched at St. Mary's: Do Not Return"], item.DoNotReturnNotes);
        Assert.NotEqual(Guid.Empty, clientId);
    }

    [Fact]
    public async Task AClientScopedDoNotReturn_DropsEveryFacilityOfTheClient()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (candidate, _, _) = Placed(world, "Ada", AdaEmail);
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        Guid north;
        using (var context = OpenTenantContext())
        {
            var facility = new TenantEntity.Facility { ClientId = clientId, Name = "Mercy North" };
            context.Facility.Add(facility);
            context.SaveChanges();
            north = facility.Id;
        }

        var atNorth = OpenJob(world, "At Mercy North", startsAfterEnd: 2);
        PutJobAt(atNorth, north);
        var free = OpenJob(world, "No facility", startsAfterEnd: 3);
        SeedEvaluatedPlacement(candidate, stMarys, DoNotReturnScopeConstants.Client);

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.Equal([free], item.Matches.Select(x => x.JobId));
        Assert.Equal(["Not matched at any Mercy Health facility: Do Not Return"], item.DoNotReturnNotes);
    }

    [Fact]
    public async Task ARowWithoutAnyDoNotReturn_HasNoNotes_AndAClearedOneIsNotOne()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetSpecialty(world.JobId, "ICU");
        var (candidate, _, _) = Placed(world, "Ada", AdaEmail);
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var job = OpenJob(world, "At St. Mary's", startsAfterEnd: 2);
        PutJobAt(job, stMarys);
        SeedEvaluatedPlacement(candidate, stMarys, cleared: true);

        var item = Assert.Single((await Service().ListEndingSoon()).Items);

        Assert.Equal([job], item.Matches.Select(x => x.JobId));
        Assert.Empty(item.DoNotReturnNotes);
    }

    [Fact]
    public async Task Redeploy_ToADoNotReturnJob_Is422_WithTheMessage_AndAddsNoTicket_ButAFreeJobIsFine()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (candidate, _, assignment) = Placed(world, "Ada", AdaEmail);
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var (_, elsewhere) = SeedClientWithFacility("Sutter Health", "Sutter General");
        var barred = OpenJob(world, "At St. Mary's", startsAfterEnd: 4);
        var fine = OpenJob(world, "Elsewhere", startsAfterEnd: 4);
        PutJobAt(barred, stMarys);
        PutJobAt(fine, elsewhere);
        SeedEvaluatedPlacement(candidate, stMarys);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Redeploy(assignment, new RedeployModel { JobId = barred }));

        Assert.Equal("do_not_return", ex.Code);
        Assert.Equal("Do Not Return at St. Mary's (facility), set 2026-09-12.", ex.Message);
        Assert.Equal(0, TicketCount(candidate, barred));
        Assert.True((await Service().Redeploy(assignment, new RedeployModel { JobId = fine })).Created);
    }

    // ---- Chunk 57b: client filter

    [Fact]
    public async Task ClientId_KeepsTheAssignmentsAtAnyFacilityOfThatClient()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientA, facilityA) = SeedClientWithFacility("Client A");
        var (_, facilityB) = SeedClientWithFacility("Client B");
        var atA = Placed(world, "AtA", "a@candidate.test", endOffset: 5);
        var atB = Placed(world, "AtB", "b@candidate.test", endOffset: 6);
        Placed(world, "TextOnly", "t@candidate.test", endOffset: 7);
        using (var context = OpenTenantContext())
        {
            context.Assignment.Single(x => x.Id == atA.AssignmentId).FacilityId = facilityA;
            context.Assignment.Single(x => x.Id == atB.AssignmentId).FacilityId = facilityB;
            context.SaveChanges();
        }

        var scoped = await Service().ListEndingSoon(28, clientA);
        var everyone = await Service().ListEndingSoon();

        Assert.Equal(["AtA Nurse"], scoped.Items.Select(x => x.CandidateName));
        Assert.Equal(3, everyone.Items.Count);
    }

}
