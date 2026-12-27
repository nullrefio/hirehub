using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterInterviewService
{
    /// <summary>My interview schedule in a window (default: the next seven days) and every scorecard I still owe. Needs no permission: the list is made of the
    /// caller's own panels, like the Today feed.</summary>
    [QueryMethod]
    Task<RecruiterInterviewsModel> List(MobileInterviewsQueryModel model);

    /// <summary>The same with the clock passed in, so the window rules are testable.</summary>
    Task<RecruiterInterviewsModel> ListAt(DateTime nowUtc, MobileInterviewsQueryModel model);
}

/// <summary>
/// The Interviews screen of the recruiter app (MOBILE-APP-PLAN.md section 5.2): the Scheduled <c>InterviewPanel</c>s the caller is a participant of that start
/// inside a window, with where and with whom, the candidate and the state of the caller's scorecard. A fixed number of queries whatever the data: the panels
/// with the candidate, job and stage joined, then one query for the other interviewers and one for the caller's submissions.
/// </summary>
[ScopedLifetime]
public class RecruiterInterviewService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IRecruiterInterviewService
{
    public const int DefaultWindowDays = 7;

    /// <summary>The longest window served (a request for more is a 422).</summary>
    public const int MaxWindowDays = 62;

    /// <summary>How far back a finished interview still counts as "scorecard due" (as on the Today feed).</summary>
    public const int ScorecardLookbackDays = RecruiterTodayService.ScorecardLookbackDays;

    public const int MaxScorecardsDue = 50;

    public const int MaxItems = 200;

    public Task<RecruiterInterviewsModel> List(MobileInterviewsQueryModel model) => ListAt(DateTime.UtcNow, model);

    public async Task<RecruiterInterviewsModel> ListAt(DateTime nowUtc, MobileInterviewsQueryModel model)
    {
        model.Validate();
        var from = AsUtc(model.From ?? nowUtc);
        var to = AsUtc(model.To ?? from.AddDays(DefaultWindowDays));
        if (to <= from)
            throw new RequestValidationException(nameof(model.To), "To must be after From.");
        if (to - from > TimeSpan.FromDays(MaxWindowDays))
            throw new RequestValidationException(nameof(model.To), $"The window is at most {MaxWindowDays} days.");

        var userId = UserContextService.UserId;
        var mine = TenantContext.InterviewPanel.AsNoTracking()
            .Where(p => p.Status == InterviewPanelStatusConstants.Scheduled && p.Participants.Any(x => x.UserId == userId));

        var inWindow = await Project(mine.Where(p => p.ScheduledStart >= from && p.ScheduledStart < to).OrderBy(p => p.ScheduledStart).Take(MaxItems)).ToListAsync();

        var since = nowUtc.AddDays(-ScorecardLookbackDays);
        var submitted = TenantContext.ScorecardSubmission.AsNoTracking().Where(s => s.InterviewerUserId == userId && s.Status == ScorecardSubmissionStatusConstants.Submitted);
        var kits = TenantContext.InterviewKit.AsNoTracking();
        var owed = await Project(mine
                .Where(p => p.ScheduledEnd < nowUtc && p.ScheduledEnd >= since
                    && kits.Any(k => k.InterviewPanelId == p.Id)
                    && !submitted.Any(s => s.InterviewKit!.InterviewPanelId == p.Id)
                    && (p.Ticket!.CurrentStage!.Kind == StageKindConstants.Active || p.Ticket.CurrentStage.Kind == StageKindConstants.OnHold))
                .OrderBy(p => p.ScheduledEnd)
                .Take(MaxScorecardsDue))
            .ToListAsync();

        var panelIds = inWindow.Concat(owed).Select(x => x.PanelId).Distinct().ToList();
        var kitByPanel = await kits.Where(k => panelIds.Contains(k.InterviewPanelId)).Select(k => new { k.Id, k.InterviewPanelId }).ToDictionaryAsync(k => k.InterviewPanelId, k => k.Id);
        var kitIds = kitByPanel.Values.ToList();
        var myStatus = await TenantContext.ScorecardSubmission.AsNoTracking()
            .Where(s => s.InterviewerUserId == userId && kitIds.Contains(s.InterviewKitId))
            .Select(s => new { s.InterviewKitId, s.Status })
            .ToDictionaryAsync(s => s.InterviewKitId, s => s.Status);

        var others = await TenantContext.InterviewPanelParticipant.AsNoTracking()
            .Where(x => panelIds.Contains(x.InterviewPanelId) && x.UserId != userId)
            .Join(TenantContext.UserAccount.AsNoTracking(), x => x.UserId, u => u.UserId, (x, u) => new { x.InterviewPanelId, u.FirstName, u.LastName })
            .ToListAsync();
        var othersByPanel = others.ToLookup(x => x.InterviewPanelId, x => $"{x.FirstName} {x.LastName}".Trim());

        RecruiterInterviewModel Finish(Row row)
        {
            kitByPanel.TryGetValue(row.PanelId, out var kitId);
            var state = kitId == Guid.Empty
                ? InterviewScorecardStateConstants.NotAvailable
                : !myStatus.TryGetValue(kitId, out var status)
                    ? InterviewScorecardStateConstants.NotStarted
                    : status == ScorecardSubmissionStatusConstants.Submitted ? InterviewScorecardStateConstants.Submitted : InterviewScorecardStateConstants.Draft;

            return new RecruiterInterviewModel
            {
                InterviewPanelId = row.PanelId,
                TicketId = row.TicketId,
                CandidateId = row.CandidateId,
                CandidateName = row.CandidateName,
                JobId = row.JobId,
                JobTitle = row.JobTitle,
                StageName = row.StageName,
                ScheduledStart = DateTime.SpecifyKind(row.Start, DateTimeKind.Utc),
                ScheduledEnd = DateTime.SpecifyKind(row.End, DateTimeKind.Utc),
                Location = row.Location,
                JoinUrl = JoinUrlOf(row.Location),
                OtherInterviewers = othersByPanel[row.PanelId].Order().ToList(),
                ScorecardState = state,
                ScorecardDue = row.End < nowUtc && state is InterviewScorecardStateConstants.NotStarted or InterviewScorecardStateConstants.Draft,
            };
        }

        return new RecruiterInterviewsModel
        {
            From = from,
            To = to,
            Items = inWindow.Select(Finish).ToList(),
            ScorecardsDue = owed.Select(Finish).ToList(),
        };
    }

    /// <summary>The location as a link the app may open: an absolute http(s) URL, trimmed. Anything else (an address, a room, a phone number) is not a link.</summary>
    public static string? JoinUrlOf(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
            return null;

        var trimmed = location.Trim();
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? trimmed : null;
    }

    private static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

    private sealed record Row(Guid PanelId, Guid TicketId, Guid CandidateId, string CandidateName, Guid JobId, string JobTitle, string StageName, DateTime Start, DateTime End, string? Location);

    private static IQueryable<Row> Project(IQueryable<TenantDataContext.Entity.InterviewPanel> panels)
        => panels.Select(p => new Row(
            p.Id, p.TicketId, p.Ticket!.CandidateId, p.Ticket.Candidate!.FirstName + " " + p.Ticket.Candidate.LastName, p.Ticket.JobId, p.Ticket.Job!.Title,
            p.Ticket.CurrentStage!.Name, p.ScheduledStart, p.ScheduledEnd, p.Location));
}
