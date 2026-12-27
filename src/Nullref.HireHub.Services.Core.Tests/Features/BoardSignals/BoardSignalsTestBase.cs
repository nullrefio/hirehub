using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Seeding helpers for the Chunk 52a board-signals tests. Every test names its own clock: <see cref="Now"/> is passed to
/// <c>ListSignals(DateTime)</c> and every seeded timestamp is written relative to it, so nothing depends on the wall clock.
/// One pipeline per <see cref="SeedWorld"/> with an Active stage (target 4 days), an OnHold stage and Hired / Rejected stages.
/// </summary>
public abstract class BoardSignalsTestBase : TestBase
{
    protected static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);

    protected sealed record World(Guid PipelineId, Guid ActiveStageId, Guid NoTargetStageId, Guid OnHoldStageId, Guid HiredStageId, Guid RejectedStageId, Guid JobId, Guid CandidateId);

    protected BoardSignalsService BuildService() => GetService<BoardSignalsService>(GetJobAuthorizationService(), new TicketFilterEvaluator());

    protected async Task<BoardCardSignalsModel> SignalsFor(Guid ticketId)
    {
        var items = (await BuildService().ListSignals(Now)).Items;
        return Assert.Single(items, x => x.TicketId == ticketId);
    }

    /// <summary>A pipeline (Active target 4 days / Active no target / OnHold target 4 / Hired / Rejected), one job on it and one candidate.</summary>
    protected World SeedWorld(bool confidentialJob = false, string jobTitle = "Staff Nurse")
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);

        TenantEntity.PipelineStage Stage(string name, int ordinal, StageKindConstants kind, int? target)
        {
            var stage = new TenantEntity.PipelineStage
            {
                PipelineId = pipeline.Id, Name = name, Ordinal = ordinal, Kind = kind, TargetDays = target, Milestone = StageMilestoneConstants.Applied,
            };
            context.PipelineStage.Add(stage);
            return stage;
        }

        var active = Stage("Phone screen", 0, StageKindConstants.Active, 4);
        var noTarget = Stage("Review", 1, StageKindConstants.Active, null);
        var onHold = Stage("On hold", 2, StageKindConstants.OnHold, 4);
        var hired = Stage("Hired", 3, StageKindConstants.Hired, 4);
        var rejected = Stage("Rejected", 4, StageKindConstants.Rejected, 4);
        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipeline.Id, IsConfidential = confidentialJob };
        context.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();

        return new World(pipeline.Id, active.Id, noTarget.Id, onHold.Id, hired.Id, rejected.Id, job.Id, candidate.Id);
    }

    /// <summary>Sets Company.BoardHideClosedAfterDays (Chunk 52c), creating the Company row if the tenant has none. Closed cards older than this
    /// disappear from the board and the signals, so a test that seeds an old Hired or Rejected ticket and expects a row passes null ("never").</summary>
    protected void SetHideClosedAfterDays(int? days)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        company.BoardHideClosedAfterDays = days;
        context.SaveChanges();
    }

    /// <summary>Sets Company.BoardCardColorMode (Chunk 52d), creating the Company row if the tenant has none.</summary>
    protected void SetColorMode(BoardCardColorModeConstants mode)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        company.BoardCardColorMode = mode;
        context.SaveChanges();
    }

    /// <summary>A saved board view whose filter is "Job equals <paramref name="jobId"/>", owned by <paramref name="ownerUserId"/> (default: a stranger).</summary>
    protected Guid SeedJobView(Guid jobId, SavedViewShareScopeConstants scope = SavedViewShareScopeConstants.Tenant, Guid? ownerUserId = null, string? name = null)
    {
        using var context = OpenTenantContext();
        var view = new TenantEntity.SavedView
        {
            Name = name ?? $"Job {jobId:N}",
            OwnerUserId = ownerUserId ?? Guid.NewGuid(),
            ShareScope = scope,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new TenantEntity.FilterNode { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.JobId, Operator = FilterOperatorConstants.Equals, Value = jobId.ToString() },
        };
        context.SavedView.Add(view);
        context.SaveChanges();
        return view.Id;
    }

    protected Guid SeedColorRule(Guid savedViewId, string colorKey, int ordinal)
    {
        using var context = OpenTenantContext();
        var rule = new TenantEntity.BoardCardColorRule { SavedViewId = savedViewId, ColorKey = colorKey, Ordinal = ordinal };
        context.BoardCardColorRule.Add(rule);
        context.SaveChanges();
        return rule.Id;
    }

    protected Guid SeedJob(World world, bool confidential = false, string title = "Other job")
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = title, PipelineId = world.PipelineId, IsConfidential = confidential };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    protected Guid SeedCandidate(string first = "Grace", string last = "Hopper")
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = first, LastName = last };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    /// <summary>A ticket in <paramref name="stageId"/> that entered it <paramref name="daysInStage"/> days before <see cref="Now"/>.</summary>
    protected Guid SeedTicket(World world, Guid? stageId = null, double daysInStage = 0, Guid? jobId = null, Guid? candidateId = null)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"),
            Title = "card",
            CandidateId = candidateId ?? world.CandidateId,
            JobId = jobId ?? world.JobId,
            CurrentStageId = stageId ?? world.ActiveStageId,
            CurrentStageEnteredAt = Now.AddDays(-daysInStage),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    /// <summary>An assignment row (Chunk 54a) for the ticket, with the dates given. <paramref name="stored"/> is the stored status, which only ended-early and cancelled use.</summary>
    protected Guid SeedAssignment(Guid ticketId, DateOnly start, DateOnly end, AssignmentStatusConstants? stored = null)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.IgnoreQueryFilters().Single(x => x.Id == ticketId);
        var assignment = new TenantEntity.Assignment
        {
            TicketId = ticketId,
            CandidateId = ticket.CandidateId,
            JobId = ticket.JobId,
            StartDate = start,
            EndDate = end,
            Status = stored,
        };
        context.Assignment.Add(assignment);
        context.SaveChanges();
        return assignment.Id;
    }

    protected Guid SeedUser(string first)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = first, LastName = "User", Email = $"{first}.{Guid.NewGuid():N}@acme.test".ToLowerInvariant(), IsActive = true };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    protected record Interview(Guid PanelId, Guid? KitId);

    /// <summary>A Scheduled panel that starts at <paramref name="start"/>, lasts an hour, has the given interviewers and (optionally) a kit.</summary>
    protected Interview SeedPanel(Guid ticketId, DateTime start, IEnumerable<Guid>? interviewers = null, bool withKit = true,
        InterviewPanelStatusConstants status = InterviewPanelStatusConstants.Scheduled)
    {
        using var context = OpenTenantContext();
        var panel = new TenantEntity.InterviewPanel { TicketId = ticketId, Status = status, ScheduledStart = start, ScheduledEnd = start.AddHours(1) };
        context.InterviewPanel.Add(panel);
        foreach (var userId in interviewers ?? [])
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = userId });
        TenantEntity.InterviewKit? kit = null;
        if (withKit)
        {
            kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
            context.InterviewKit.Add(kit);
        }
        context.SaveChanges();
        return new Interview(panel.Id, kit?.Id);
    }

    protected void SeedScorecard(Guid kitId, Guid userId, ScorecardRatingConstants? recommendation,
        ScorecardSubmissionStatusConstants status = ScorecardSubmissionStatusConstants.Submitted)
    {
        using var context = OpenTenantContext();
        context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission
        {
            InterviewKitId = kitId, InterviewerUserId = userId, Status = status, OverallRecommendation = recommendation,
        });
        context.SaveChanges();
    }

    protected void SeedSlotOffer(Guid ticketId, DateTime expiresAt, InterviewSlotOfferStatusConstants status = InterviewSlotOfferStatusConstants.Open)
    {
        using var context = OpenTenantContext();
        context.InterviewSlotOffer.Add(new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticketId, Token = Guid.NewGuid().ToString("N"), Status = status, ExpiresAt = expiresAt, CreatedByUserId = Guid.NewGuid(),
        });
        context.SaveChanges();
    }

    protected void SeedOffer(Guid ticketId, OfferStatusConstants status, DateTime startDate, decimal amount = 123456.78m, string? token = null)
    {
        using var context = OpenTenantContext();
        context.Offer.Add(new TenantEntity.Offer
        {
            TicketId = ticketId, Status = status, StartDate = startDate, CompensationAmount = amount, Token = token,
            ExtendedAt = status == OfferStatusConstants.Extended ? Now.AddDays(-1) : null,
        });
        context.SaveChanges();
    }

    protected void GrantJobRole(Guid jobId, Guid userId, JobRoleConstants role = JobRoleConstants.Interviewer)
    {
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, UserId = userId, JobRole = role });
        context.SaveChanges();
    }
}
