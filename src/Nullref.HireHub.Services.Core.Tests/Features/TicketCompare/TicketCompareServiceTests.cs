using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Models;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Services;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.TicketCompare;

/// <summary>
/// Chunk 63f: compare candidates. Two to four tickets of the same job in the order asked for; board visibility (a ticket the caller may not see is a 404); another job, too few or too many are refused; the rate presented only with ViewRates;
/// scorecard averages per attribute only with ViewScorecards and, for an interviewer, only after handing in their own; submittals newest first. The clock is the board-signals one (2026-09-30 12:00 UTC).
/// </summary>
public class TicketCompareServiceTests : BoardSignalsTestBase
{
    private static readonly PermissionConstants[] Board = [PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates];

    private TicketCompareService Service()
    {
        var jobs = GetJobAuthorizationService();
        var filter = new TicketFilterEvaluator();
        var grid = GetService<TicketGridService>(jobs, filter, GetService<BoardSignalsService>(jobs, filter));
        var submittals = GetService<SubmittalService>(jobs, GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(), GetEnforcingTransitionRuleEvaluationService());
        return GetService<TicketCompareService>(jobs, grid, submittals, Nullref.HireHub.Geo.ZipCentroids.Shared);
    }

    private static TicketCompareQueryModel Query(params Guid[] ids) => new() { TicketIds = ids.ToList() };

    private (World World, Guid A, Guid B) TwoTickets(params PermissionConstants[] permissions)
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(permissions.Length == 0 ? Board : permissions);
        var a = SeedTicket(world, candidateId: SeedCandidate("Ada", "Lovelace"));
        var b = SeedTicket(world, candidateId: SeedCandidate("Grace", "Hopper"));
        return (world, a, b);
    }

    private void SeedSubmittal(Guid ticketId, DateTime at, decimal? bill, decimal? pay, SubmittalStatusConstants status = SubmittalStatusConstants.Sent)
    {
        using var context = OpenTenantContext();
        context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = at, SubmittedByUserId = Guid.NewGuid(), BillRatePresented = bill, PayRatePresented = pay, Status = status });
        context.SaveChanges();
    }

    /// <summary>A scorecard for the job with the given attribute names under one category each; returns the attribute ids in order.</summary>
    private List<Guid> SeedScorecardAttributes(Guid jobId, params string[] names)
    {
        using var context = OpenTenantContext();
        var scorecard = new TenantEntity.Scorecard { JobId = jobId, Name = "Nurse scorecard" };
        context.Scorecard.Add(scorecard);
        var category = new TenantEntity.ScorecardCategory { ScorecardId = scorecard.Id, Name = "Clinical", DisplayOrder = 0 };
        context.ScorecardCategory.Add(category);
        var ids = new List<Guid>();
        for (var i = 0; i < names.Length; i++)
        {
            var attribute = new TenantEntity.ScorecardAttribute { ScorecardCategoryId = category.Id, Name = names[i], DisplayOrder = i };
            context.ScorecardAttribute.Add(attribute);
            ids.Add(attribute.Id);
        }

        context.SaveChanges();
        return ids;
    }

    private void SeedRatedScorecard(Guid kitId, Guid interviewer, ScorecardRatingConstants? overall, params (Guid Attribute, ScorecardRatingConstants Rating)[] ratings)
    {
        using var context = OpenTenantContext();
        var submission = new TenantEntity.ScorecardSubmission { InterviewKitId = kitId, InterviewerUserId = interviewer, Status = ScorecardSubmissionStatusConstants.Submitted, OverallRecommendation = overall };
        context.ScorecardSubmission.Add(submission);
        foreach (var (attribute, rating) in ratings)
            context.ScorecardSubmissionRating.Add(new TenantEntity.ScorecardSubmissionRating { ScorecardSubmissionId = submission.Id, ScorecardAttributeId = attribute, Rating = rating });
        context.SaveChanges();
    }

    [Fact]
    public async Task TwoTickets_GiveTwoColumns_InTheOrderAsked_WithTheJobAndTheStage()
    {
        var (world, a, b) = TwoTickets();

        var model = await Service().GetAt(Query(b, a), Now);

        Assert.Equal(world.JobId, model.JobId);
        Assert.Equal("Staff Nurse", model.JobTitle);
        Assert.Equal(["Grace Hopper", "Ada Lovelace"], model.Columns.Select(x => x.CandidateName));
        Assert.Equal([b, a], model.Columns.Select(x => x.TicketId));
        Assert.All(model.Columns, x => Assert.Equal("Phone screen", x.StageName));
        Assert.True(model.CanViewCandidateFacts);
    }

    [Fact]
    public async Task ThreeTickets_AreAllowed()
    {
        var (world, a, b) = TwoTickets();
        var c = SeedTicket(world, candidateId: SeedCandidate("Katherine", "Johnson"));

        var model = await Service().GetAt(Query(a, b, c), Now);

        Assert.Equal(3, model.Columns.Count);
    }

    [Fact]
    public async Task FourTickets_AreAllowed_InTheOrderAsked()
    {
        var (world, a, b) = TwoTickets();
        var c = SeedTicket(world, candidateId: SeedCandidate("Katherine", "Johnson"));
        var d = SeedTicket(world, candidateId: SeedCandidate("Mary", "Nolan"));

        var model = await Service().GetAt(Query(d, a, c, b), Now);

        Assert.Equal([d, a, c, b], model.Columns.Select(x => x.TicketId));
    }

    [Fact]
    public async Task TicketsOfDifferentJobs_AreRefused()
    {
        var (world, a, _) = TwoTickets();
        var other = SeedTicket(world, jobId: SeedJob(world, title: "ICU Nurse"));

        var failure = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().GetAt(Query(a, other), Now));

        Assert.Equal("compare_different_jobs", failure.Code);
    }

    [Fact]
    public async Task TooFewOrTooManyTickets_AreAValidationError()
    {
        var (world, a, b) = TwoTickets();
        var c = SeedTicket(world);
        var d = SeedTicket(world);
        var e = SeedTicket(world);

        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetAt(Query(a), Now));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetAt(Query(a, b, c, d, e), Now));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetAt(Query(a, a), Now));
    }

    [Fact]
    public async Task AnUnknownTicket_IsNotFound()
    {
        var (_, a, _) = TwoTickets();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetAt(Query(a, Guid.NewGuid()), Now));
    }

    [Fact]
    public async Task ATicketOnAConfidentialJobTheCallerCannotSee_MakesTheWholeCallANotFound()
    {
        var world = SeedWorld(confidentialJob: true);
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var a = SeedTicket(world);
        var b = SeedTicket(world);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetAt(Query(a, b), Now));
    }

    [Fact]
    public async Task WithoutViewCandidates_TheCandidateFactsAreFlaggedAsNotShown()
    {
        var (_, a, b) = TwoTickets(PermissionConstants.ViewKanbanBoard);

        var model = await Service().GetAt(Query(a, b), Now);

        Assert.False(model.CanViewCandidateFacts);
        Assert.All(model.Columns, x =>
        {
            Assert.Empty(x.LicenceStates);
            Assert.Null(x.AvailableFrom);
        });
    }

    private Guid SeedFacility(Guid jobId, string? zip)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = $"client-{Guid.NewGuid():N}" };
        context.Client.Add(client);
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = "Cedar Grove Riverside", PostalCode = zip };
        context.Facility.Add(facility);
        context.Job.Single(x => x.Id == jobId).FacilityId = facility.Id;
        context.SaveChanges();
        return facility.Id;
    }

    private void SeedHome(Guid candidateId, string? city, string? state, string? zip)
    {
        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == candidateId);
        Nullref.HireHub.Services.Core.Features.Geography.Utilities.CandidateHomeLocation.Apply(candidate, city, state, zip, Nullref.HireHub.Geo.ZipCentroids.Shared);
        context.SaveChanges();
    }

    [Fact]
    public async Task TheColumns_CarryTheHomeAreaAndTheMilesToTheJobsFacility_OnlyWithViewCandidates()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(Board);
        SeedFacility(world.JobId, "97201");
        var near = SeedCandidate("Ada", "Lovelace");
        var far = SeedCandidate("Grace", "Hopper");
        var noZip = SeedCandidate("Katherine", "Johnson");
        SeedHome(near, "Gresham", "OR", "97030");
        SeedHome(far, "Seattle", "WA", "98104");
        SeedHome(noZip, "Salem", "OR", null);
        var a = SeedTicket(world, candidateId: near);
        var b = SeedTicket(world, candidateId: far);
        var c = SeedTicket(world, candidateId: noZip);

        var model = await Service().GetAt(Query(a, b, c), Now);

        Assert.Equal("Gresham, OR", model.Columns[0].HomeArea);
        Assert.InRange(model.Columns[0].DistanceMiles!.Value, 11, 14);
        Assert.Equal("Seattle, WA", model.Columns[1].HomeArea);
        Assert.InRange(model.Columns[1].DistanceMiles!.Value, 144, 147);
        Assert.Equal("Salem, OR", model.Columns[2].HomeArea);
        Assert.Null(model.Columns[2].DistanceMiles);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var hidden = await Service().GetAt(Query(a, b, c), Now);
        Assert.False(hidden.CanViewCandidateFacts);
        Assert.All(hidden.Columns, x =>
        {
            Assert.Null(x.HomeArea);
            Assert.Null(x.DistanceMiles);
        });
    }

    [Fact]
    public async Task AJobWithoutAFacility_OrAFacilityWithAnUnknownZip_GivesTheAreaButNoMiles()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(Board);
        var candidate = SeedCandidate("Ada", "Lovelace");
        SeedHome(candidate, "Gresham", "OR", "97030");
        var a = SeedTicket(world, candidateId: candidate);
        var b = SeedTicket(world, candidateId: SeedCandidate("Grace", "Hopper"));

        var withoutFacility = await Service().GetAt(Query(a, b), Now);
        Assert.Equal("Gresham, OR", withoutFacility.Columns[0].HomeArea);
        Assert.Null(withoutFacility.Columns[0].DistanceMiles);

        SeedFacility(world.JobId, "99999");
        var unknownZip = await Service().GetAt(Query(a, b), Now);
        Assert.Null(unknownZip.Columns[0].DistanceMiles);
    }

    [Fact]
    public async Task Submittals_AreNewestFirst_AndTheRatePresentedIsTheNewestOneThatHasOne_OnlyWithViewRates()
    {
        var (_, a, b) = TwoTickets([.. Board, PermissionConstants.ViewRates]);
        SeedSubmittal(a, Now.AddDays(-5), 90m, 60m);
        SeedSubmittal(a, Now.AddDays(-1), null, null, SubmittalStatusConstants.ClientReviewing);

        var model = await Service().GetAt(Query(a, b), Now);

        Assert.True(model.CanViewRates);
        var column = model.Columns[0];
        Assert.Equal([Now.AddDays(-1), Now.AddDays(-5)], column.Submittals.Select(x => x.SubmittedAt));
        Assert.Equal(SubmittalStatusConstants.ClientReviewing, column.Submittals[0].Status);
        Assert.Equal((90m, 60m), (column.BillRatePresented, column.PayRatePresented));
        Assert.Empty(model.Columns[1].Submittals);
        Assert.Null(model.Columns[1].BillRatePresented);
    }

    [Fact]
    public async Task WithoutViewRates_NoRateIsEverReturned()
    {
        var (_, a, b) = TwoTickets();
        SeedSubmittal(a, Now.AddDays(-2), 90m, 60m);

        var model = await Service().GetAt(Query(a, b), Now);

        Assert.False(model.CanViewRates);
        Assert.Single(model.Columns[0].Submittals);
        Assert.All(model.Columns, x =>
        {
            Assert.Null(x.BillRatePresented);
            Assert.Null(x.PayRatePresented);
        });
    }

    [Fact]
    public async Task ScorecardAverages_ArePerAttribute_OnTheOneToFourScale_WithRecommendationCounts()
    {
        var (world, a, b) = TwoTickets([.. Board, PermissionConstants.ViewScorecards]);
        var attributes = SeedScorecardAttributes(world.JobId, "Clinical skills", "Teamwork");
        var kitA = SeedPanel(a, Now.AddDays(-3), [SeedUser("Ivy"), SeedUser("Jon")]).KitId!.Value;
        SeedRatedScorecard(kitA, SeedUser("Ivy"), ScorecardRatingConstants.StrongYes, (attributes[0], ScorecardRatingConstants.StrongYes), (attributes[1], ScorecardRatingConstants.Yes));
        SeedRatedScorecard(kitA, SeedUser("Jon"), ScorecardRatingConstants.No, (attributes[0], ScorecardRatingConstants.Yes));

        var model = await Service().GetAt(Query(a, b), Now);

        Assert.Equal(["Clinical skills", "Teamwork"], model.ScorecardAttributes.Select(x => x.Name));
        Assert.Equal(4, model.ScaleMax);
        var first = model.Columns[0];
        Assert.Null(first.ScorecardWithheldReason);
        Assert.Equal((2, 1, 1), (first.ScorecardCount, first.RecommendYes, first.RecommendNo));
        Assert.Equal((3.5m, 2), (first.Averages[0].Average, first.Averages[0].Ratings));
        Assert.Equal((3m, 1), (first.Averages[1].Average, first.Averages[1].Ratings));
        var second = model.Columns[1];
        Assert.Equal(0, second.ScorecardCount);
        Assert.All(second.Averages, x => Assert.Null(x.Average));
    }

    [Fact]
    public async Task WithoutViewScorecards_TheScorecardIsWithheld_WithTheReason()
    {
        var (world, a, b) = TwoTickets();
        SeedScorecardAttributes(world.JobId, "Clinical skills");

        var model = await Service().GetAt(Query(a, b), Now);

        Assert.Empty(model.ScorecardAttributes);
        Assert.All(model.Columns, x =>
        {
            Assert.Equal(TicketCompareService.NeedsPermissionReason, x.ScorecardWithheldReason);
            Assert.Empty(x.Averages);
        });
    }

    [Fact]
    public async Task AnInterviewerWhoHasNotHandedInTheirOwnScorecard_DoesNotSeeTheOthers_UntilTheyHave()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions([.. Board, PermissionConstants.ViewScorecards]);
        var a = SeedTicket(world, candidateId: SeedCandidate("Ada", "Lovelace"));
        var b = SeedTicket(world, candidateId: SeedCandidate("Grace", "Hopper"));
        var attributes = SeedScorecardAttributes(world.JobId, "Clinical skills");
        var kit = SeedPanel(a, Now.AddDays(-3), [me, SeedUser("Ivy")]).KitId!.Value;
        SeedRatedScorecard(kit, SeedUser("Ivy"), ScorecardRatingConstants.Yes, (attributes[0], ScorecardRatingConstants.Yes));

        var before = await Service().GetAt(Query(a, b), Now);

        Assert.Equal(TicketCompareService.HandInYoursFirstReason, before.Columns[0].ScorecardWithheldReason);
        Assert.Null(before.Columns[1].ScorecardWithheldReason);

        SeedRatedScorecard(kit, me, ScorecardRatingConstants.StrongYes, (attributes[0], ScorecardRatingConstants.StrongYes));

        var after = await Service().GetAt(Query(a, b), Now);

        Assert.Null(after.Columns[0].ScorecardWithheldReason);
        Assert.Equal(2, after.Columns[0].ScorecardCount);
    }
}
