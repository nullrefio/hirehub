using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Submittal;

/// <summary>
/// Chunk 58a: the submittal record (a candidate sent to a client contact) and the Submitted-to-client stage that writes it. Rates come back and go in only with ViewRates; a confidential job's submittals are a 404 to someone who cannot
/// see the job; moving into the stage writes exactly one row, moving past or back writes none.
/// </summary>
public class SubmittalServiceTests : BoardSignalsTestBase
{
    private SubmittalService Service() => GetSubmittalService();

    private sealed record Client(Guid ClientId, Guid FacilityId, Guid FacilityPrimary, Guid ClientPrimary, Guid Plain, Guid Retired, Guid OtherClientContact);

    /// <summary>A client with a facility (the world's job is placed there), a facility-specific primary, a client-wide primary, a plain contact, a retired contact and a contact of another client.</summary>
    private Client SeedClient(World world)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = "Cedar Grove Health" };
        var other = new TenantEntity.Client { Name = "Other Health" };
        context.Client.AddRange(client, other);
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = "Cedar Grove Medical Center" };
        context.Facility.Add(facility);

        TenantEntity.ClientContact Contact(TenantEntity.Client owner, string first, Guid? facilityId, bool primary, bool active = true)
        {
            var contact = new TenantEntity.ClientContact { ClientId = owner.Id, FacilityId = facilityId, FirstName = first, LastName = "Ortiz", IsPrimary = primary, IsActive = active, Title = "Nurse Manager" };
            context.ClientContact.Add(contact);
            return contact;
        }

        var facilityPrimary = Contact(client, "Jo", facility.Id, true);
        var clientPrimary = Contact(client, "Cy", null, true);
        var plain = Contact(client, "Pat", facility.Id, false);
        var retired = Contact(client, "Rae", facility.Id, false, active: false);
        var foreign = Contact(other, "Zed", null, true);
        context.Job.Single(x => x.Id == world.JobId).FacilityId = facility.Id;
        context.SaveChanges();
        return new Client(client.Id, facility.Id, facilityPrimary.Id, clientPrimary.Id, plain.Id, retired.Id, foreign.Id);
    }

    private (World World, Client Client, Guid TicketId) Seed(bool confidential = false)
    {
        var world = SeedWorld(confidentialJob: confidential);
        var client = SeedClient(world);
        return (world, client, SeedTicket(world));
    }

    private int Audits(Guid submittalId, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.Submittal && x.SubjectId == submittalId && x.Action == action);
    }

    // ---- create

    [Fact]
    public async Task Create_IsRefused422DoNotReturn_WithTheMessage_WhenTheClinicianIsDoNotReturnAtTheJobsFacility_AndWritesNothing()
    {
        SignInAsAdmin();
        var (world, client, ticketId) = Seed();
        var evaluation = SeedEvaluatedPlacement(world.CandidateId, client.FacilityId);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.Plain }));

        Assert.Equal("do_not_return", ex.Code);
        Assert.Equal("Do Not Return at Cedar Grove Medical Center (facility), set 2026-09-12.", ex.Message);
        using var context = OpenTenantContext();
        Assert.Equal(0, context.Submittal.Count(x => x.TicketId == ticketId));
        Assert.NotEqual(Guid.Empty, evaluation);
    }

    [Fact]
    public async Task Create_IsRefused_ForAClientScopedDoNotReturnSetAtAnotherFacilityOfTheClient_ButNotForAClearedOne()
    {
        SignInAsAdmin();
        var (world, client, ticketId) = Seed();
        Guid sibling;
        using (var context = OpenTenantContext())
        {
            var facility = new TenantEntity.Facility { ClientId = client.ClientId, Name = "Cedar Grove North" };
            context.Facility.Add(facility);
            context.SaveChanges();
            sibling = facility.Id;
        }

        SeedEvaluatedPlacement(world.CandidateId, sibling, DoNotReturnScopeConstants.Client, cleared: true);
        Assert.Equal(ticketId, (await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.Plain })).TicketId);

        var second = SeedTicket(world, jobId: SeedJobAtFacility(world, client.FacilityId));
        SeedEvaluatedPlacement(world.CandidateId, sibling, DoNotReturnScopeConstants.Client);
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(second, new SubmittalDetailsModel { ClientContactId = client.Plain }));
        Assert.Equal("do_not_return", ex.Code);
        Assert.Contains("any Cedar Grove Health facility (client)", ex.Message);
    }

    private Guid SeedJobAtFacility(World world, Guid facilityId)
    {
        var jobId = SeedJob(world);
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).FacilityId = facilityId;
        context.SaveChanges();
        return jobId;
    }

    [Fact]
    public async Task Create_IsNotRefused_WhenTheDoNotReturnIsAtADifferentClientsFacility()
    {
        SignInAsAdmin();
        var (world, client, ticketId) = Seed();
        var (_, elsewhere) = SeedClientWithFacility("Sutter Health", "Sutter General");
        SeedEvaluatedPlacement(world.CandidateId, elsewhere, DoNotReturnScopeConstants.Client);

        var created = await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.Plain });

        Assert.Equal(ticketId, created.TicketId);
    }

    [Fact]
    public async Task Create_IsRecordedFine_WhenTheClinicianHasNoDoNotReturn()
    {
        SignInAsAdmin();
        var (world, client, ticketId) = Seed();
        SeedEvaluatedPlacement(world.CandidateId, client.FacilityId, doNotReturn: false, rating: 4);

        Assert.Equal(ticketId, (await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.Plain })).TicketId);
    }

    [Fact]
    public async Task Create_RecordsASentSubmittal_ToThePickedContact_AndAudits()
    {
        var admin = SignInAsAdmin();
        var (_, client, ticketId) = Seed();

        var created = await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.Plain, Note = "  Strong ICU background  ", BillRatePresented = 92.5m, PayRatePresented = 61m });

        Assert.Equal(ticketId, created.TicketId);
        Assert.Equal(client.Plain, created.ClientContactId);
        Assert.Equal("Pat Ortiz", created.ContactName);
        Assert.Equal("Nurse Manager", created.ContactTitle);
        Assert.Equal(admin, created.SubmittedByUserId);
        Assert.Equal("Strong ICU background", created.Note);
        Assert.Equal(SubmittalStatusConstants.Sent, created.Status);
        Assert.Null(created.ClientRespondedAt);
        Assert.Equal(92.5m, created.BillRatePresented);
        Assert.Equal(61m, created.PayRatePresented);
        Assert.Equal(1, Audits(created.Id, AuditActionConstants.Create));
    }

    [Fact]
    public async Task Create_WithoutAContact_GoesToTheFacilitysPrimaryContact_BeforeTheClientWidePrimary()
    {
        SignInAsAdmin();
        var (_, client, ticketId) = Seed();

        var created = await Service().Create(ticketId, new SubmittalDetailsModel());

        Assert.Equal(client.FacilityPrimary, created.ClientContactId);
    }

    [Fact]
    public async Task Suggest_FallsBackToTheClientWidePrimary_WhenTheFacilityHasNone_AndToNullWithoutAFacility()
    {
        SignInAsAdmin();
        var (world, client, _) = Seed();
        using (var context = OpenTenantContext())
        {
            context.ClientContact.Single(x => x.Id == client.FacilityPrimary).IsPrimary = false;
            context.SaveChanges();
        }

        using (var context = OpenTenantContext())
            Assert.Equal(client.ClientPrimary, await SubmittalContacts.Suggest(context, client.FacilityId));

        using (var context = OpenTenantContext())
            Assert.Null(await SubmittalContacts.Suggest(context, null));
        Assert.NotEqual(Guid.Empty, world.JobId);
    }

    [Theory]
    [InlineData("missing", "contact_not_found")]
    [InlineData("retired", "contact_inactive")]
    [InlineData("foreign", "contact_not_at_client")]
    public async Task Create_RefusesAContactThatIsMissingRetiredOrAtAnotherClient(string which, string code)
    {
        SignInAsAdmin();
        var (_, client, ticketId) = Seed();
        var contactId = which switch { "retired" => client.Retired, "foreign" => client.OtherClientContact, _ => Guid.NewGuid() };

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = contactId }));

        Assert.Equal(code, ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Submittal.ToList());
    }

    [Fact]
    public async Task Create_ForAJobWithNoFacility_AcceptsAnyActiveContact_AndRecordsNoContactWhenNoneIsPicked()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var client = SeedClient(SeedWorld());
        var ticketId = SeedTicket(world);

        var picked = await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.OtherClientContact });
        var none = await Service().Create(ticketId, new SubmittalDetailsModel());

        Assert.Equal(client.OtherClientContact, picked.ClientContactId);
        Assert.Null(none.ClientContactId);
    }

    [Fact]
    public async Task Create_WithATooLongNote_IsRefused()
    {
        SignInAsAdmin();
        var (_, _, ticketId) = Seed();

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Create(ticketId, new SubmittalDetailsModel { Note = new string('x', 1001) }));

        using var context = OpenTenantContext();
        Assert.Empty(context.Submittal.ToList());
    }

    // ---- rates

    [Fact]
    public async Task Rates_AreStrippedOnEveryRead_ForACallerWithoutViewRates()
    {
        SignInAsAdmin();
        var (_, _, ticketId) = Seed();
        await Service().Create(ticketId, new SubmittalDetailsModel { BillRatePresented = 90m, PayRatePresented = 60m });
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.MoveTicketStage, PermissionConstants.ViewKanbanBoard);

        var listed = await Service().ListForTicket(ticketId);

        Assert.False(listed.CanViewRates);
        var item = Assert.Single(listed.Items);
        Assert.False(item.CanViewRates);
        Assert.Null(item.BillRatePresented);
        Assert.Null(item.PayRatePresented);
    }

    [Fact]
    public async Task AWriteThatCarriesARate_FromACallerWithoutViewRates_Is403_AndWritesNothing()
    {
        var (_, _, ticketId) = Seed();
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.MoveTicketStage, PermissionConstants.ViewKanbanBoard);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().Create(ticketId, new SubmittalDetailsModel { BillRatePresented = 90m }));

        Assert.Equal("view_rates_required", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Submittal.ToList());
    }

    [Fact]
    public async Task CreateFromMove_DropsRates_ForAnActorWithoutViewRates()
    {
        var (_, _, ticketId) = Seed();
        var actor = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.MoveTicketStage);

        var id = await Service().CreateFromMove(ticketId, actor, new SubmittalDetailsModel { BillRatePresented = 90m, PayRatePresented = 60m, Note = "hello" });

        using var context = OpenTenantContext();
        var row = context.Submittal.Single(x => x.Id == id);
        Assert.Null(row.BillRatePresented);
        Assert.Null(row.PayRatePresented);
        Assert.Equal("hello", row.Note);
    }

    [Fact]
    public async Task CreateFromMove_WithABadContact_FallsBackToThePrimaryContact_AndAnUnknownTicketWritesNothing()
    {
        var actor = SignInAsAdmin();
        var (_, client, ticketId) = Seed();

        var id = await Service().CreateFromMove(ticketId, actor, new SubmittalDetailsModel { ClientContactId = client.Retired });
        var none = await Service().CreateFromMove(Guid.NewGuid(), actor, null);

        using var context = OpenTenantContext();
        Assert.Equal(client.FacilityPrimary, context.Submittal.Single(x => x.Id == id).ClientContactId);
        Assert.Null(none);
        Assert.Equal(1, context.Submittal.Count());
    }

    // ---- visibility

    [Fact]
    public async Task ASubmittalOnAConfidentialJob_IsNotFound_ToSomeoneWhoCannotSeeTheJob()
    {
        SignInAsAdmin();
        var (_, _, ticketId) = Seed(confidential: true);
        var created = await Service().Create(ticketId, new SubmittalDetailsModel());
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.MoveTicketStage);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().ListForTicket(ticketId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Create(ticketId, new SubmittalDetailsModel()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Accepted }));
    }

    // ---- list

    [Fact]
    public async Task ListForTicket_ReturnsNewestFirst_WithTheFacilityClientAndSuggestedContact()
    {
        SignInAsAdmin();
        var (_, client, ticketId) = Seed();
        var first = await Service().Create(ticketId, new SubmittalDetailsModel { Note = "first" });
        var second = await Service().Create(ticketId, new SubmittalDetailsModel { Note = "second" });
        using (var context = OpenTenantContext())
        {
            context.Submittal.Single(x => x.Id == first.Id).SubmittedAt = new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc);
            context.Submittal.Single(x => x.Id == second.Id).SubmittedAt = new DateTime(2026, 9, 5, 9, 0, 0, DateTimeKind.Utc);
            context.SaveChanges();
        }

        var listed = await Service().ListForTicket(ticketId);

        Assert.Equal(["second", "first"], listed.Items.Select(x => x.Note));
        Assert.True(listed.CanViewRates);
        Assert.Equal("Cedar Grove Medical Center", listed.FacilityName);
        Assert.Equal("Cedar Grove Health", listed.ClientName);
        Assert.Equal(client.FacilityPrimary, listed.SuggestedContactId);
    }

    [Fact]
    public async Task ListForTicket_ForATicketWithNoSubmittal_IsAnEmptyList_AndAnUnknownTicketIsNotFound()
    {
        SignInAsAdmin();
        var (_, _, ticketId) = Seed();

        Assert.Empty((await Service().ListForTicket(ticketId)).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().ListForTicket(Guid.NewGuid()));
    }

    // ---- status

    [Fact]
    public async Task UpdateStatus_StampsTheResponseTime_ForAnAnswer_ClearsItOnSent_AndKeepsItOnWithdrawn()
    {
        SignInAsAdmin();
        var (_, _, ticketId) = Seed();
        var created = await Service().Create(ticketId, new SubmittalDetailsModel());

        var requested = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.InterviewRequested, ResponseNote = "  Wed 10am  " });
        Assert.Equal(SubmittalStatusConstants.InterviewRequested, requested.Status);
        Assert.NotNull(requested.ClientRespondedAt);
        Assert.Equal("Wed 10am", requested.ClientResponseNote);

        var withdrawn = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Withdrawn });
        Assert.Equal(requested.ClientRespondedAt, withdrawn.ClientRespondedAt);
        Assert.Null(withdrawn.ClientResponseNote);

        var sent = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Sent });
        Assert.Null(sent.ClientRespondedAt);
        Assert.Equal(3, Audits(created.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task UpdateStatus_KeepsTheFirstAnswerTime_AcrossLaterAnswers_AndStampsAFreshOneAfterSent()
    {
        SignInAsAdmin();
        var (_, _, ticketId) = Seed();
        var created = await Service().Create(ticketId, new SubmittalDetailsModel());

        var reviewing = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.ClientReviewing });
        var first = reviewing.ClientRespondedAt;
        Assert.NotNull(first);

        await Task.Delay(20);
        var requested = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.InterviewRequested });
        var accepted = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Accepted });
        Assert.Equal(first, requested.ClientRespondedAt);
        Assert.Equal(first, accepted.ClientRespondedAt);

        var sent = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Sent });
        Assert.Null(sent.ClientRespondedAt);
        var declined = await Service().UpdateStatus(ticketId, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Declined });
        Assert.NotNull(declined.ClientRespondedAt);
        Assert.True(declined.ClientRespondedAt > first);
    }

    [Theory]
    [InlineData(SubmittalStatusConstants.ClientReviewing)]
    [InlineData(SubmittalStatusConstants.InterviewRequested)]
    [InlineData(SubmittalStatusConstants.Declined)]
    [InlineData(SubmittalStatusConstants.Accepted)]
    [InlineData(SubmittalStatusConstants.Withdrawn)]
    public void RespondedAtAfter_KeepsAnExistingStamp_AndStampsOnlyTheFirstAnswer(SubmittalStatusConstants status)
    {
        var current = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);
        var later = current.AddDays(2);

        Assert.Equal(current, SubmittalRules.RespondedAtAfter(status, current, later));
        Assert.Equal(status == SubmittalStatusConstants.Withdrawn ? null : later, SubmittalRules.RespondedAtAfter(status, null, later));
        Assert.Null(SubmittalRules.RespondedAtAfter(SubmittalStatusConstants.Sent, current, later));
    }

    [Fact]
    public async Task UpdateStatus_ForAnotherTicketsSubmittal_OrAnUnknownOne_IsNotFound()
    {
        SignInAsAdmin();
        var (world, _, ticketId) = Seed();
        var created = await Service().Create(ticketId, new SubmittalDetailsModel());
        var otherTicket = SeedTicket(world);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().UpdateStatus(otherTicket, created.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Accepted }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().UpdateStatus(ticketId, Guid.NewGuid(), new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Accepted }));
    }

    // ---- pure rules

    [Fact]
    public void StageMilestoneOrder_PutsClientSubmittedBetweenAssessmentAndInterview()
    {
        Assert.True(StageMilestoneOrder.Before(StageMilestoneConstants.Assessment, StageMilestoneConstants.ClientSubmitted));
        Assert.True(StageMilestoneOrder.Before(StageMilestoneConstants.ClientSubmitted, StageMilestoneConstants.Interview));
        Assert.True(StageMilestoneOrder.AtOrAfter(StageMilestoneConstants.Offer, StageMilestoneConstants.ClientSubmitted));
        Assert.True(StageMilestoneOrder.AtOrAfter(StageMilestoneConstants.ClientSubmitted, StageMilestoneConstants.ClientSubmitted));
        Assert.False(StageMilestoneOrder.AtOrAfter(StageMilestoneConstants.Screen, StageMilestoneConstants.ClientSubmitted));
        // Every defined milestone has a distinct position.
        var all = Enum.GetValues<StageMilestoneConstants>();
        Assert.Equal(all.Length, all.Select(StageMilestoneOrder.Of).Distinct().Count());
    }

    [Theory]
    [InlineData(SubmittalStatusConstants.Sent, true)]
    [InlineData(SubmittalStatusConstants.ClientReviewing, true)]
    [InlineData(SubmittalStatusConstants.InterviewRequested, false)]
    [InlineData(SubmittalStatusConstants.Declined, false)]
    [InlineData(SubmittalStatusConstants.Withdrawn, false)]
    [InlineData(SubmittalStatusConstants.Accepted, false)]
    public void IsAwaitingClient_IsTrueOnlyWhileTheClientHasNotAnswered(SubmittalStatusConstants status, bool expected)
        => Assert.Equal(expected, SubmittalRules.IsAwaitingClient(status));

    [Fact]
    public void TheIntegrationApiReadsTheSubmittedStage_AsInReview()
    {
        Assert.Equal(IntegrationApplicationStatusConstants.InReview,
            Nullref.HireHub.Services.Core.Features.Integration.Utilities.IntegrationApplicationStatusMapper.Map(StageKindConstants.Active, StageMilestoneConstants.ClientSubmitted));
    }

    // ---- the stage, the effect and the board signal

    private async Task<(PipelineModel Pipeline, Guid JobId, Guid CandidateId)> NursingPipelineWithJob(Guid? facilityId = null)
    {
        var pipeline = await GetService<PipelineService>().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "medical-nursing" });
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "ICU Nurse", PipelineId = pipeline.Id, FacilityId = facilityId };
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Job.Add(job);
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return (pipeline, job.Id, candidate.Id);
    }

    private Guid TicketIn(Guid jobId, Guid candidateId, Guid stageId)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = candidateId, JobId = jobId, CurrentStageId = stageId, CurrentStageEnteredAt = DateTime.UtcNow,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    private List<TenantEntity.Submittal> Rows(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.Submittal.Where(x => x.TicketId == ticketId).ToList();
    }

    [Fact]
    public async Task EveryMedicalTemplate_HasOneSubmittedStage_BeforeTheInterview_WithTheEffectOnForwardMovesOnly()
    {
        SignInAsAdmin();
        foreach (var key in new[] { "healthcare", "medical-physician", "medical-locum", "medical-nursing", "medical-behavioral", "medical-allied", "medical-office" })
        {
            var pipeline = await GetService<PipelineService>().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = key });
            var submitted = Assert.Single(pipeline.Stages, x => x.Milestone == StageMilestoneConstants.ClientSubmitted);
            Assert.Equal("Submitted to client", submitted.Name);
            var interview = pipeline.Stages.First(x => x.Milestone is StageMilestoneConstants.Interview);
            Assert.True(submitted.Ordinal < interview.Ordinal, key);

            using var context = OpenTenantContext();
            var into = context.StageTransition.Where(x => x.PipelineId == pipeline.Id && x.ToStageId == submitted.Id && x.IsActive).ToList();
            Assert.NotEmpty(into);
            foreach (var row in into)
            {
                var effects = context.TransitionEffect.Where(x => x.StageTransitionId == row.Id).Select(x => x.EffectKind).ToList();
                var forward = context.PipelineStage.Single(x => x.Id == row.FromStageId).Ordinal < submitted.Ordinal;
                Assert.Equal(forward, effects.Contains(EffectKindConstants.CreateSubmittal));
            }
        }
    }

    [Fact]
    public async Task MovingIntoTheSubmittedStage_WritesExactlyOneSubmittal_ToThePickedContact_AndAMoveBackWritesNone()
    {
        SignInAsAdmin();
        var (_, client, _) = Seed();
        var (pipeline, jobId, candidateId) = await NursingPipelineWithJob(client.FacilityId);
        var check = pipeline.Stages.Single(x => x.Name == "License and certification check");
        var submitted = pipeline.Stages.Single(x => x.Milestone == StageMilestoneConstants.ClientSubmitted);
        var ticketId = TicketIn(jobId, candidateId, check.Id);

        await GetTicketService().MoveStage(ticketId, new MoveTicketStageModel
        {
            StageId = submitted.Id,
            Submittal = new SubmittalDetailsModel { ClientContactId = client.Plain, Note = "Available now", BillRatePresented = 95m },
        });

        var row = Assert.Single(Rows(ticketId));
        Assert.Equal(client.Plain, row.ClientContactId);
        Assert.Equal("Available now", row.Note);
        Assert.Equal(95m, row.BillRatePresented);
        Assert.Equal(SubmittalStatusConstants.Sent, row.Status);

        await GetTicketService().MoveStage(ticketId, new MoveTicketStageModel { StageId = check.Id });
        Assert.Single(Rows(ticketId));
    }

    [Fact]
    public async Task MovingIntoTheSubmittedStage_WithoutDetails_GoesToThePrimaryContact()
    {
        SignInAsAdmin();
        var (_, client, _) = Seed();
        var (pipeline, jobId, candidateId) = await NursingPipelineWithJob(client.FacilityId);
        var check = pipeline.Stages.Single(x => x.Name == "License and certification check");
        var submitted = pipeline.Stages.Single(x => x.Milestone == StageMilestoneConstants.ClientSubmitted);
        var ticketId = TicketIn(jobId, candidateId, check.Id);

        await GetTicketService().MoveStage(ticketId, new MoveTicketStageModel { StageId = submitted.Id });

        Assert.Equal(client.FacilityPrimary, Assert.Single(Rows(ticketId)).ClientContactId);
    }

    [Fact]
    public async Task AMoveThatSkipsTheSubmittedStage_WritesNoSubmittal()
    {
        SignInAsAdmin();
        var (pipeline, jobId, candidateId) = await NursingPipelineWithJob();
        var check = pipeline.Stages.Single(x => x.Name == "License and certification check");
        var interview = pipeline.Stages.Single(x => x.Name == "Clinical interview");
        var ticketId = TicketIn(jobId, candidateId, check.Id);

        await GetTicketService().MoveStage(ticketId, new MoveTicketStageModel { StageId = interview.Id });

        Assert.Empty(Rows(ticketId));
    }

    [Fact]
    public async Task AMoveIntoTheSubmittedStage_WithABadContactOrARateWithoutViewRates_IsRefused_AndTheTicketStaysPut()
    {
        SignInAsAdmin();
        var (_, client, _) = Seed();
        var (pipeline, jobId, candidateId) = await NursingPipelineWithJob(client.FacilityId);
        var check = pipeline.Stages.Single(x => x.Name == "License and certification check");
        var submitted = pipeline.Stages.Single(x => x.Milestone == StageMilestoneConstants.ClientSubmitted);
        var ticketId = TicketIn(jobId, candidateId, check.Id);

        var bad = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().MoveStage(ticketId, new MoveTicketStageModel
        {
            StageId = submitted.Id, Submittal = new SubmittalDetailsModel { ClientContactId = client.OtherClientContact },
        }));
        Assert.Equal("contact_not_at_client", bad.Code);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.MoveTicketStage, PermissionConstants.ViewKanbanBoard);
        var rates = await Assert.ThrowsAsync<CodedForbiddenException>(() => GetTicketService().MoveStage(ticketId, new MoveTicketStageModel
        {
            StageId = submitted.Id, Submittal = new SubmittalDetailsModel { PayRatePresented = 50m },
        }));
        Assert.Equal("view_rates_required", rates.Code);

        using var context = OpenTenantContext();
        Assert.Equal(check.Id, context.Ticket.Single(x => x.Id == ticketId).CurrentStageId);
        Assert.Empty(context.Submittal.ToList());
    }

    [Fact]
    public async Task BoardSignals_CarryTheLatestSubmittal_WithTheContactAndStatus()
    {
        SignInAsAdmin();
        var (world, client, ticketId) = Seed();
        var older = await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.Plain });
        var newer = await Service().Create(ticketId, new SubmittalDetailsModel { ClientContactId = client.FacilityPrimary });
        using (var context = OpenTenantContext())
        {
            context.Submittal.Single(x => x.Id == older.Id).SubmittedAt = Now.AddDays(-6);
            context.Submittal.Single(x => x.Id == newer.Id).SubmittedAt = Now.AddDays(-2);
            context.SaveChanges();
        }

        await Service().UpdateStatus(ticketId, newer.Id, new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.ClientReviewing });
        var otherTicket = SeedTicket(world);

        var signals = await SignalsFor(ticketId);

        Assert.NotNull(signals.LatestSubmittal);
        Assert.Equal(Now.AddDays(-2), signals.LatestSubmittal!.SubmittedAt);
        Assert.Equal("Jo Ortiz", signals.LatestSubmittal.ContactName);
        Assert.Equal(SubmittalStatusConstants.ClientReviewing, signals.LatestSubmittal.Status);
        Assert.Null((await SignalsFor(otherTicket)).LatestSubmittal);
    }

    [Fact]
    public void TheDefaultTransitions_NameTheForwardArrowIntoTheSubmittedStage_SubmitToClient()
    {
        var stages = new[]
        {
            Stage("Applied", 0, StageMilestoneConstants.Applied), Stage("Credentials", 1, StageMilestoneConstants.Assessment),
            Stage("Submitted to client", 2, StageMilestoneConstants.ClientSubmitted), Stage("Interview", 3, StageMilestoneConstants.Interview),
        };

        var defaults = Nullref.HireHub.Services.Core.Features.Pipeline.Utilities.PipelineTransitionDefaults.Build(stages);

        var forward = defaults.Where(x => x.ToStageId == stages[2].Id && x.FromStageId == stages[1].Id).ToList();
        Assert.NotEmpty(forward);
        Assert.All(forward, x => Assert.True(x.CreatesSubmittal));
        Assert.Contains(forward, x => x.Name == Nullref.HireHub.Services.Core.Features.Pipeline.Utilities.PipelineTransitionDefaults.SubmitToClient);
        var back = defaults.Where(x => x.FromStageId == stages[3].Id && x.ToStageId == stages[2].Id).ToList();
        Assert.All(back, x => Assert.False(x.CreatesSubmittal));

        static TenantEntity.PipelineStage Stage(string name, int ordinal, StageMilestoneConstants milestone)
            => new() { PipelineId = Guid.Empty, Name = name, Ordinal = ordinal, Kind = StageKindConstants.Active, Milestone = milestone };
    }
}
