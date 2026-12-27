using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Models;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Utilities;

namespace Nullref.HireHub.Services.Core.Features.TicketCompare.Services;

public interface ITicketCompareService
{
    /// <summary>Two to four tickets of the same job as side-by-side columns (Chunk 63f): readiness, licence states, availability, scorecard averages per attribute, submittal history and the rate presented. The tickets are the board's: a ticket the caller may not see
    /// (or that does not exist) makes the whole call a 404; tickets of different jobs, or fewer than two or more than four, are a 422 (<c>compare_different_jobs</c>, or a validation error on <c>ticketIds</c>). What the caller may not see is left out here on the server: the
    /// rate presented needs ViewRates, licence states and availability need ViewCandidates, the scorecard figures need ViewScorecards. ViewKanbanBoard is enforced at the controller. Read only.</summary>
    [QueryMethod]
    Task<TicketCompareModel> Get(TicketCompareQueryModel query);

    Task<TicketCompareModel> GetAt(TicketCompareQueryModel query, DateTime nowUtc);
}

/// <summary>
/// Chunk 63f (AGENCY-WORKFLOW-PLAN.md): the compare view of the pipeline grid / board. It reuses what already decides visibility and nulling instead of repeating it: the grid's rows (<see cref="ITicketGridService.RowsForTickets"/>: board visibility, readiness, licence
/// states, availability) and each ticket's submittal list (<see cref="ISubmittalService.ListForTicket"/>: rates nulled without ViewRates). The only reading done here is the scorecard averages, with the same rules as the board's tally: ViewScorecards, and an
/// interviewer who has not handed in their own scorecard on the ticket does not see the others'. A fixed number of queries whatever the tickets (four at most).
/// </summary>
[ScopedLifetime]
public class TicketCompareService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    ITicketGridService ticketGridService,
    ISubmittalService submittalService,
    IZipCentroids centroids)
    : ServiceBase(serviceConfiguration), ITicketCompareService
{
    public const string NeedsPermissionReason = "Seeing scorecards needs the View scorecards permission.";
    public const string HandInYoursFirstReason = "Hand in your own scorecard for this candidate to see the others'.";

    public Task<TicketCompareModel> Get(TicketCompareQueryModel query) => GetAt(query, DateTime.UtcNow);

    public async Task<TicketCompareModel> GetAt(TicketCompareQueryModel query, DateTime nowUtc)
    {
        query.Validate();
        var viewerId = UserContextService.UserId;
        var ids = query.TicketIds.ToList();

        var rows = await ticketGridService.RowsForTickets(ids, nowUtc);
        if (rows.Count != ids.Count)
            throw new EntityNotFoundException(nameof(Get));

        if (rows.Select(x => x.JobId).Distinct().Count() != 1)
            throw new CodedUnprocessableException("compare_different_jobs", "Only candidates on the same job can be compared.");

        var first = rows[0];
        var model = new TicketCompareModel
        {
            GeneratedAt = nowUtc,
            JobId = first.JobId,
            JobTitle = first.JobTitle,
            ClientName = first.ClientName,
            CanViewCandidateFacts = await jobAuthorizationService.HasTenantWidePermission(viewerId, PermissionConstants.ViewCandidates),
        };

        var submittals = new Dictionary<Guid, TicketSubmittalsModel>();
        foreach (var row in rows)
            submittals[row.TicketId] = await submittalService.ListForTicket(row.TicketId);
        model.CanViewRates = submittals.Values.All(x => x.CanViewRates);

        var scorecards = await LoadScorecards(viewerId, first.JobId, rows.Select(x => x.TicketId).ToList());
        model.ScorecardAttributes = scorecards.Attributes;

        var homes = model.CanViewCandidateFacts ? await LoadHomes(first.JobId, rows.Select(x => x.CandidateId).Distinct().ToList()) : null;

        foreach (var row in rows)
        {
            var column = ToColumn(row, submittals[row.TicketId], scorecards.For(row.TicketId), model.CanViewRates);
            if (homes != null && homes.TryGetValue(row.CandidateId, out var home))
            {
                column.HomeArea = home.Area;
                column.DistanceMiles = home.Miles;
            }
            model.Columns.Add(column);
        }

        return model;
    }

    private static TicketCompareColumnModel ToColumn(TicketGridRowModel row, TicketSubmittalsModel submittals, ScorecardFigures scorecard, bool canViewRates)
    {
        var readiness = row.Signals?.Readiness;
        var newestFirst = submittals.Items.OrderByDescending(x => x.SubmittedAt).ToList();
        return new TicketCompareColumnModel
        {
            TicketId = row.TicketId,
            CandidateId = row.CandidateId,
            CandidateName = row.CandidateName,
            StageName = row.StageName,
            StageKind = row.StageKind,
            AssignedToName = row.AssignedToName,
            DaysInStage = row.Signals?.DaysInStage,
            ReadinessRequired = readiness?.Required,
            ReadinessSatisfied = readiness?.Satisfied,
            ReadinessMissing = readiness?.Missing.Select(x => x.Name).ToList() ?? [],
            LicenceStates = row.LicenceStates,
            AvailableFrom = row.AvailableFrom,
            ScorecardWithheldReason = scorecard.WithheldReason,
            ScorecardCount = scorecard.Count,
            RecommendYes = scorecard.Yes,
            RecommendNo = scorecard.No,
            Averages = scorecard.Averages,
            Submittals = newestFirst.Select(x => new TicketCompareSubmittalModel { SubmittedAt = x.SubmittedAt, ContactName = x.ContactName, Status = x.Status }).ToList(),
            BillRatePresented = canViewRates ? newestFirst.Select(x => x.BillRatePresented).FirstOrDefault(x => x != null) : null,
            PayRatePresented = canViewRates ? newestFirst.Select(x => x.PayRatePresented).FirstOrDefault(x => x != null) : null,
        };
    }

    /// <summary>Chunk 68a: each candidate's home area text and miles to the job's facility, from one query for the candidates and one for the facility. Only called when the viewer has ViewCandidates.</summary>
    private async Task<Dictionary<Guid, (string? Area, int? Miles)>> LoadHomes(Guid jobId, List<Guid> candidateIds)
    {
        var facility = await TenantContext.Job.AsNoTracking()
            .Where(j => j.Id == jobId && j.ClientFacility != null)
            .Select(j => new { j.ClientFacility!.Latitude, j.ClientFacility.Longitude, j.ClientFacility.PostalCode })
            .FirstOrDefaultAsync();
        var facilityPoint = facility == null ? null : GeoPoints.ForFacility(facility.Latitude, facility.Longitude, facility.PostalCode, centroids);

        var candidates = await TenantContext.Candidate.AsNoTracking()
            .Where(c => candidateIds.Contains(c.Id))
            .Select(c => new { c.Id, c.HomeCity, c.HomeState, c.HomeLatitude, c.HomeLongitude })
            .ToListAsync();
        return candidates.ToDictionary(
            c => c.Id,
            c =>
            {
                var home = GeoPoints.Of(c.HomeLatitude, c.HomeLongitude);
                int? miles = home != null && facilityPoint != null ? GeoPoints.Miles(home.Value, facilityPoint.Value) : null;
                return (GeoPoints.Area(c.HomeCity, c.HomeState), miles);
            });
    }

    /// <summary>The scorecard side: attributes of the job's scorecard, and per ticket the submitted ratings, unless the caller may not see them.</summary>
    private async Task<ScorecardData> LoadScorecards(Guid viewerId, Guid jobId, List<Guid> ticketIds)
    {
        var canView = await jobAuthorizationService.HasTenantWidePermission(viewerId, PermissionConstants.ViewScorecards);
        if (!canView)
            return new ScorecardData([], ticketIds.ToDictionary(x => x, _ => new ScorecardFigures { WithheldReason = NeedsPermissionReason }));

        var attributes = (await TenantContext.ScorecardAttribute.AsNoTracking()
                .Where(a => a.ScorecardCategory!.Scorecard!.JobId == jobId)
                .Select(a => new { a.Id, a.Name, CategoryName = a.ScorecardCategory!.Name, CategoryOrder = a.ScorecardCategory.DisplayOrder, a.DisplayOrder })
                .ToListAsync())
            .OrderBy(a => a.CategoryOrder).ThenBy(a => a.DisplayOrder).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var attributeModels = attributes.Select(a => new TicketCompareAttributeModel { Id = a.Id, Name = a.Name, CategoryName = a.CategoryName }).ToList();

        var panels = await TenantContext.InterviewPanel.AsNoTracking().Where(p => ticketIds.Contains(p.TicketId)).Select(p => new { p.Id, p.TicketId }).ToListAsync();
        var panelIds = panels.Select(p => p.Id).ToList();
        var kits = panelIds.Count == 0
            ? []
            : await TenantContext.InterviewKit.AsNoTracking().Where(k => panelIds.Contains(k.InterviewPanelId)).Select(k => new { k.Id, k.InterviewPanelId }).ToListAsync();
        var participants = panelIds.Count == 0
            ? []
            : await TenantContext.InterviewPanelParticipant.AsNoTracking().Where(x => panelIds.Contains(x.InterviewPanelId)).Select(x => new { x.InterviewPanelId, x.UserId }).ToListAsync();
        var kitIds = kits.Select(k => k.Id).ToList();
        var submissions = kitIds.Count == 0
            ? []
            : await TenantContext.ScorecardSubmission.AsNoTracking()
                .Where(s => kitIds.Contains(s.InterviewKitId) && s.Status == ScorecardSubmissionStatusConstants.Submitted)
                .Select(s => new { s.Id, s.InterviewKitId, s.InterviewerUserId, s.OverallRecommendation })
                .ToListAsync();
        var submissionIds = submissions.Select(s => s.Id).ToList();
        var ratings = submissionIds.Count == 0
            ? []
            : await TenantContext.ScorecardSubmissionRating.AsNoTracking()
                .Where(r => submissionIds.Contains(r.ScorecardSubmissionId))
                .Select(r => new { r.ScorecardSubmissionId, r.ScorecardAttributeId, r.Rating })
                .ToListAsync();

        var figures = new Dictionary<Guid, ScorecardFigures>();
        foreach (var ticketId in ticketIds)
        {
            var ticketPanels = panels.Where(p => p.TicketId == ticketId).Select(p => p.Id).ToHashSet();
            var ticketKits = kits.Where(k => ticketPanels.Contains(k.InterviewPanelId)).ToList();
            var ticketKitIds = ticketKits.Select(k => k.Id).ToHashSet();

            // The board's rule: an interviewer who has not yet handed in their own scorecard on one of this ticket's panels does not see the others'.
            var anchored = ticketKits.Any(k => participants.Any(x => x.InterviewPanelId == k.InterviewPanelId && x.UserId == viewerId)
                && !submissions.Any(s => s.InterviewKitId == k.Id && s.InterviewerUserId == viewerId));
            if (anchored)
            {
                figures[ticketId] = new ScorecardFigures { WithheldReason = HandInYoursFirstReason };
                continue;
            }

            var ticketSubmissions = submissions.Where(s => ticketKitIds.Contains(s.InterviewKitId)).ToList();
            var ticketSubmissionIds = ticketSubmissions.Select(s => s.Id).ToHashSet();
            var ticketRatings = ratings.Where(r => ticketSubmissionIds.Contains(r.ScorecardSubmissionId)).ToList();
            figures[ticketId] = new ScorecardFigures
            {
                Count = ticketSubmissions.Count,
                Yes = ticketSubmissions.Count(s => TicketCompareRules.IsYes(s.OverallRecommendation)),
                No = ticketSubmissions.Count(s => TicketCompareRules.IsNo(s.OverallRecommendation)),
                Averages = attributes.Select(a => TicketCompareRules.AverageOf(a.Id, ticketRatings.Where(r => r.ScorecardAttributeId == a.Id).Select(r => r.Rating).ToList())).ToList(),
            };
        }

        return new ScorecardData(attributeModels, figures);
    }

    private sealed class ScorecardFigures
    {
        public string? WithheldReason { get; init; }
        public int Count { get; init; }
        public int Yes { get; init; }
        public int No { get; init; }
        public List<TicketCompareAverageModel> Averages { get; init; } = [];
    }

    private sealed record ScorecardData(List<TicketCompareAttributeModel> Attributes, Dictionary<Guid, ScorecardFigures> Figures)
    {
        public ScorecardFigures For(Guid ticketId) => Figures[ticketId];
    }
}
