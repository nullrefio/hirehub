using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Features.Workflow.Services;

public interface ITransitionRuleEvaluationService
{
    /// <summary>Resolves the one applicable StageTransition for (pipelineId, fromStageId,
    /// toStageId) per TIER0-CHUNK16-SPEC.md §0 Decision 8 (a specific, non-null-FromStageId match
    /// takes precedence over a global one to the same ToStageId), or null if none is configured —
    /// a null result means "no rules apply, the move is unconditionally allowed," preserving
    /// today's behavior for every pipeline that hasn't configured any transitions yet. Only
    /// active (IsActive) StageTransition rows are resolved — an inactive one is treated as not
    /// configured, the same way PipelineStage/Pipeline.IsActive gate other lookups elsewhere in
    /// this codebase (an interpretive call: the spec's StageTransition.IsActive column has no
    /// explicit resolution-time semantics spelled out beyond its own doc comment, and this is the
    /// only reading consistent with that field having a purpose at all).</summary>
    Task<Guid?> ResolveStageTransition(Guid pipelineId, Guid? fromStageId, Guid toStageId);

    /// <summary>The ONE workflow check every stage change goes through (MoveStage, and so BulkMoveStage, automation, the offer and
    /// hire flows, integration withdrawals and email-link actions): may a ticket on <paramref name="fromStageId"/> move to
    /// <paramref name="toStageId"/> of this pipeline? True for an exact from-to transition, or for a from-any transition
    /// (FromStageId null) when the from-stage is Active-kind; the pipeline's persisted active transitions decide, or, when it has
    /// none at all, the defaults derived on the fly (PipelineTransitionDefaults). A from-stage outside the pipeline is allowed.</summary>
    Task<bool> IsMoveAllowed(Guid pipelineId, Guid fromStageId, Guid toStageId);

    /// <summary>Throws a <see cref="ConflictException"/> (409, code <c>workflow_transition_not_allowed</c>) naming both stages and the
    /// stages the ticket can move to, unless <see cref="IsMoveAllowed"/>.</summary>
    Task EnsureMoveAllowed(Guid pipelineId, Guid fromStageId, Guid toStageId);

    /// <summary>Evaluates every rule (both phases) on the given StageTransition against the
    /// given ticket/actor. Used by MoveStage.</summary>
    Task<RuleEvaluationResultModel> EvaluateAll(Guid stageTransitionId, Guid ticketId, Guid actorUserId);

    /// <summary>Evaluates only Condition-phase rules. Used by GetAvailableTransitions.</summary>
    Task<RuleEvaluationResultModel> EvaluateConditions(Guid stageTransitionId, Guid ticketId, Guid actorUserId);

    /// <summary>Chunk 53a: the checks a company switch adds to EVERY move, whether or not the pipeline has a StageTransition row for it, run through this same
    /// engine so MoveStage, BulkMoveStage, automation, the offer flow and the email-link advance all get them from the one place. Today: <b>always</b> (no company switch), a move into a ClientSubmitted-, Offer- or Hired-milestone stage fails when the
    /// candidate is Do Not Return at the job's facility or client (Chunk 67b; the message names the facility). With
    /// <c>Company.BlockDuplicateSubmittals</c> on (Chunk 58c), a move into a ClientSubmitted-milestone stage fails the same way when the candidate was already sent to the job's client inside <c>Company.SubmittalOwnershipDays</c>.
    /// With <c>Company.BlockSubmitWhenCredentialsMissing</c> on, a move into an Offer- or ClientSubmitted-milestone stage fails (422 <c>transition_rule_failed</c>, like any rule) unless every
    /// credential the job requires is ready for the candidate (<see cref="CredentialReadinessRules"/>), and the message names what is missing. Passes at once
    /// (no queries beyond the company switch) for any other target milestone and when the switch is off; the Do Not Return check is the one exception, it runs (one to three small queries) for the three milestones above whatever the switches say.</summary>
    Task<RuleEvaluationResultModel> EvaluateCompanyPolicies(Guid ticketId, StageMilestoneConstants targetMilestone);

    /// <summary>Chunk 58c: the duplicate-submittal policy on its own, for sending a candidate to a client WITHOUT a stage move (recording a submittal by hand). With <c>Company.BlockDuplicateSubmittals</c> on, fails (the same result shape
    /// and message as a refused move) when the ticket's candidate (or another record with the same email) was already submitted to the job's client inside <c>Company.SubmittalOwnershipDays</c>; a withdrawn submittal does not count. Passes at once
    /// (one query) when the switch is off. <see cref="EvaluateCompanyPolicies"/> applies the same check to a move into a ClientSubmitted-milestone stage.</summary>
    Task<RuleEvaluationResultModel> EvaluateDuplicateSubmittalPolicy(Guid ticketId);
}

/// <summary>
/// The ten in-scope RuleKindConstants predicates (TIER0-CHUNK16-SPEC.md §5), each evaluated
/// against a specific TransitionRule's Config against one Ticket/actor pair.
///
/// Deviation from the spec's literal wording, flagged per CONVENTIONS.md Amendment A6 item 5:
/// §5's ActorHasJobRole row says "delegate to IJobAuthorizationService... do not duplicate
/// HasJobPermission's resolution logic a second time." IJobAuthorizationService, however, exposes
/// no method that answers "does this user hold this SPECIFIC JobRoleConstants role on this job" —
/// only permission-shaped questions (HasJobPermission/HasTenantWidePermission/HasResourcePermission),
/// which resolve a JobRoleConstants role to the PermissionConstants it implies, not the other way
/// around. ActorHasJobRole needs the raw role membership itself, not a permission implication, so
/// this evaluator reads TenantContext.JobRoleActor directly (JobId == ticket's Job, UserId ==
/// actorUserId, JobRole == Config.JobRole) — the exact same one-line existence query
/// JobAuthorizationService.HasJobPermission itself runs internally, not a re-implementation of
/// its permission-resolution dictionary. No IJobAuthorizationService dependency was added to this
/// service as a result. Flagged in PROGRESS.md for whoever reviews this session.
///
/// A second deviation: CustomFieldMatches's row says to "delegate to [TicketFilterEvaluator's]
/// comparison helper" for its "same string-vs-numeric comparison semantics... already implements
/// for custom fields." TicketFilterEvaluator, however, has no custom-field comparison of any kind
/// — FilterFieldConstants (its only supported field enum) has no CustomField member, and its
/// comparison logic is baked into per-property Expression-tree construction against known,
/// strongly-typed Ticket CLR properties (ParseSingle/BuildConstant), not exposed as a callable,
/// string-in/bool-out helper. There is nothing to delegate to. CompareCustomFieldValue below
/// implements the same OPERATOR SEMANTICS (numeric comparison when both sides parse as a number,
/// ordinal string comparison otherwise) as a small local helper instead — not a rebuild of
/// TicketFilterEvaluator's Expression-tree machinery, just the comparison rule itself.
/// </summary>
[ScopedLifetime]
public class TransitionRuleEvaluationService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), ITransitionRuleEvaluationService
{
    /// <summary>The <c>code</c> of the 409 a refused move answers with.</summary>
    public const string WorkflowTransitionNotAllowedCode = "workflow_transition_not_allowed";

    public async Task<Guid?> ResolveStageTransition(Guid pipelineId, Guid? fromStageId, Guid toStageId)
    {
        if (fromStageId != null)
        {
            var specific = await TenantContext.StageTransition.AsNoTracking()
                .Where(x => x.PipelineId == pipelineId && x.FromStageId == fromStageId.Value && x.ToStageId == toStageId && x.IsActive)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync();

            if (specific != null)
                return specific;
        }

        return await TenantContext.StageTransition.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId && x.FromStageId == null && x.ToStageId == toStageId && x.IsActive)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();
    }

    public virtual async Task<bool> IsMoveAllowed(Guid pipelineId, Guid fromStageId, Guid toStageId)
    {
        var workflow = await PipelineWorkflowResolver.Load(TenantContext, pipelineId);
        return workflow.IsAllowed(fromStageId, toStageId);
    }

    public virtual async Task EnsureMoveAllowed(Guid pipelineId, Guid fromStageId, Guid toStageId)
    {
        var workflow = await PipelineWorkflowResolver.Load(TenantContext, pipelineId);
        if (workflow.IsAllowed(fromStageId, toStageId))
            return;

        var extensions = new Dictionary<string, object?>
        {
            ["fromStageId"] = fromStageId,
            ["toStageId"] = toStageId,
            ["allowedStageIds"] = workflow.AllowedTargets(fromStageId).Select(x => x.Id).ToList(),
        };
        throw new ConflictException(WorkflowTransitionNotAllowedCode, workflow.DescribeRefusal(fromStageId, toStageId), extensions);
    }

    public async Task<RuleEvaluationResultModel> EvaluateAll(Guid stageTransitionId, Guid ticketId, Guid actorUserId)
        => await Evaluate(stageTransitionId, ticketId, actorUserId, phase: null);

    public async Task<RuleEvaluationResultModel> EvaluateConditions(Guid stageTransitionId, Guid ticketId, Guid actorUserId)
        => await Evaluate(stageTransitionId, ticketId, actorUserId, phase: RulePhaseConstants.Condition);

    public async Task<RuleEvaluationResultModel> EvaluateCompanyPolicies(Guid ticketId, StageMilestoneConstants targetMilestone)
    {
        var result = new RuleEvaluationResultModel();

        // Chunk 67b: Do Not Return comes first, before the early return below and before the company switches, because it has no switch. It applies to a move into a Submitted-to-client, Offer or Hired stage.
        if (targetMilestone is StageMilestoneConstants.ClientSubmitted or StageMilestoneConstants.Offer or StageMilestoneConstants.Hired)
        {
            foreach (var hit in await DoNotReturnLookup.ForTicket(TenantContext, ticketId))
            {
                result.Passed = false;
                result.FailureMessages.Add(DoNotReturnLookup.Message(hit));
            }
        }

        // Chunk 58a: the guard fires on a move into Submitted-to-client as well as into Offer ("submit" is exactly what the switch is named for).
        if (targetMilestone is not (StageMilestoneConstants.Offer or StageMilestoneConstants.ClientSubmitted))
            return result;

        var switches = await TenantContext.Company.AsNoTracking()
            .Select(x => new { x.BlockSubmitWhenCredentialsMissing, x.BlockDuplicateSubmittals, x.SubmittalOwnershipDays })
            .Take(1)
            .ToListAsync();
        if (switches.Count == 0)
            return result;

        if (switches[0].BlockSubmitWhenCredentialsMissing)
        {
            var ticket = await TenantContext.Ticket.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == ticketId)
                .ThrowIfNotFoundAsync(nameof(EvaluateCompanyPolicies));

            var (passed, message) = await EvaluateCredentialsReady(ticket);
            if (!passed)
            {
                result.Passed = false;
                result.FailureMessages.Add(message);
            }
        }

        // Chunk 58c: sending a candidate to a client they were already sent to inside the ownership window (only a move into Submitted-to-client is a "send").
        if (targetMilestone == StageMilestoneConstants.ClientSubmitted && switches[0].BlockDuplicateSubmittals)
        {
            var duplicate = await EvaluateDuplicates(ticketId, switches[0].SubmittalOwnershipDays);
            if (duplicate != null)
            {
                result.Passed = false;
                result.FailureMessages.Add(duplicate);
            }
        }

        return result;
    }

    public async Task<RuleEvaluationResultModel> EvaluateDuplicateSubmittalPolicy(Guid ticketId)
    {
        var result = new RuleEvaluationResultModel();
        var (days, block) = await SubmittalDuplicates.LoadSettings(TenantContext);
        if (!block)
            return result;

        var duplicate = await EvaluateDuplicates(ticketId, days);
        if (duplicate != null)
        {
            result.Passed = false;
            result.FailureMessages.Add(duplicate);
        }

        return result;
    }

    /// <summary>The refusal text for a duplicate submittal, or null when there is none. Runs without a viewer, so the title of a confidential job is left out of the message.</summary>
    private async Task<string?> EvaluateDuplicates(Guid ticketId, int ownershipDays)
    {
        var scan = await SubmittalDuplicates.Find(TenantContext, ticketId, DateTime.UtcNow, ownershipDays, visibility: null);
        return scan.Items.Count == 0 ? null : $"{scan.Items[0].Message}. Duplicate submittals to a client are blocked for {ownershipDays} days.";
    }

    /// <summary>Chunk 53a: every credential the job requires must be ready for the candidate. The one readiness rule (<see cref="CredentialReadinessEngine"/>) the board card
    /// shows; a job with no required credential passes.</summary>
    private async Task<(bool Passed, string Message)> EvaluateCredentialsReady(TenantDataContext.Entity.Ticket ticket)
    {
        var tickets = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticket.Id)
            .Select(x => new ReadinessTicket
            {
                TicketId = x.Id,
                JobId = x.JobId,
                CandidateEmail = x.Candidate!.Email,
                JobStartDate = x.Job!.StartDate,
                JobDurationWeeks = x.Job!.DurationWeeks,
            })
            .ToListAsync();

        var readiness = await CredentialReadinessEngine.ForTickets(TenantContext, tickets, DateOnly.FromDateTime(DateTime.UtcNow));
        if (!readiness.TryGetValue(ticket.Id, out var model) || model.Missing.Count == 0)
            return (true, string.Empty);

        return (false, $"Required credentials are not ready: {CredentialReadinessRules.Describe(model.Missing)}.");
    }

    private async Task<RuleEvaluationResultModel> Evaluate(Guid stageTransitionId, Guid ticketId, Guid actorUserId, RulePhaseConstants? phase)
    {
        var rules = await TenantContext.TransitionRule.AsNoTracking()
            .Where(x => x.StageTransitionId == stageTransitionId)
            .Where(x => phase == null || x.Phase == phase.Value)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        var result = new RuleEvaluationResultModel();

        if (rules.Count == 0)
            return result;

        var ticket = await TenantContext.Ticket.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == ticketId)
            .ThrowIfNotFoundAsync(nameof(Evaluate));

        foreach (var rule in rules)
        {
            var (passed, defaultMessage) = await EvaluateRule(rule, ticket, actorUserId);
            if (!passed)
            {
                result.Passed = false;
                result.FailureMessages.Add(string.IsNullOrEmpty(rule.ErrorMessage) ? defaultMessage : rule.ErrorMessage);
            }
        }

        return result;
    }

    private async Task<(bool Passed, string Message)> EvaluateRule(
        TenantDataContext.Entity.TransitionRule rule, TenantDataContext.Entity.Ticket ticket, Guid actorUserId)
    {
        return rule.RuleKind switch
        {
            RuleKindConstants.ActorHasJobRole => await EvaluateActorHasJobRole(rule.Config, ticket, actorUserId),
            RuleKindConstants.HasPassedStage => await EvaluateHasPassedStage(rule.Config, ticket),
            RuleKindConstants.FieldRequired => EvaluateFieldRequired(rule.Config, ticket),
            RuleKindConstants.CustomFieldMatches => EvaluateCustomFieldMatches(rule.Config, ticket),
            RuleKindConstants.MinScorecards => await EvaluateMinScorecards(rule.Config, ticket),
            RuleKindConstants.NotSameActorAs => await EvaluateNotSameActorAs(ticket, actorUserId),
            RuleKindConstants.AllInterviewsComplete => await EvaluateAllInterviewsComplete(ticket),
            RuleKindConstants.OpeningApproved => await EvaluateOpeningApproved(ticket),
            RuleKindConstants.DaysInStageAtLeast => EvaluateDaysInStageAtLeast(rule.Config, ticket),
            RuleKindConstants.HasAttachment => await EvaluateHasAttachment(ticket),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.RuleKind, "Unrecognised RuleKindConstants."),
        };
    }

    /// <summary>See this class's own doc comment for why this queries JobRoleActor directly
    /// rather than through IJobAuthorizationService.</summary>
    private async Task<(bool, string)> EvaluateActorHasJobRole(TenantDataContext.Entity.TransitionRuleConfig config, TenantDataContext.Entity.Ticket ticket, Guid actorUserId)
    {
        var hasRole = await TenantContext.JobRoleActor.AsNoTracking()
            .AnyAsync(x => x.JobId == ticket.JobId && x.UserId == actorUserId && x.JobRole == config.JobRole);

        return (hasRole, "You do not hold the required job role for this transition.");
    }

    /// <summary>"Reached stage N or later" — TIER0-CHUNK1-SPEC.md's own skip-row semantics, reused
    /// verbatim: any TicketStageTransition row into Config.StageId counts, WasSkipped or not.</summary>
    private async Task<(bool, string)> EvaluateHasPassedStage(TenantDataContext.Entity.TransitionRuleConfig config, TenantDataContext.Entity.Ticket ticket)
    {
        var passed = await TenantContext.TicketStageTransition.AsNoTracking()
            .AnyAsync(x => x.TicketId == ticket.Id && x.ToStageId == config.StageId);

        return (passed, "This candidate has not yet reached the required stage.");
    }

    private static (bool, string) EvaluateFieldRequired(TenantDataContext.Entity.TransitionRuleConfig config, TenantDataContext.Entity.Ticket ticket)
    {
        var hasValue = config.CustomFieldId != null
            && ticket.CustomFieldValues.TryGetValue(config.CustomFieldId.Value, out var value)
            && !string.IsNullOrEmpty(value);

        return (hasValue, "A required field is missing.");
    }

    private static (bool, string) EvaluateCustomFieldMatches(TenantDataContext.Entity.TransitionRuleConfig config, TenantDataContext.Entity.Ticket ticket)
    {
        var actual = config.CustomFieldId != null && ticket.CustomFieldValues.TryGetValue(config.CustomFieldId.Value, out var value)
            ? value
            : null;

        var passed = CompareCustomFieldValue(actual, config.Operator ?? FilterOperatorConstants.Equals, config.Value);
        return (passed, "A field value does not meet the required condition.");
    }

    /// <summary>Compares a Ticket.CustomFieldValues entry against Config.Value/Config.Operator —
    /// see this class's own doc comment for why this is a small local helper rather than a call
    /// into TicketFilterEvaluator (no such reusable helper exists there). Numeric comparison via
    /// decimal parsing when both sides parse as a number, ordinal string comparison otherwise —
    /// the same rule TicketFilterEvaluator's own ParseSingle/BuildConstant apply for the typed
    /// Ticket properties it does support.</summary>
    private static bool CompareCustomFieldValue(string? actual, FilterOperatorConstants op, string? expected)
    {
        if (op == FilterOperatorConstants.IsNull)
            return string.IsNullOrEmpty(actual);

        if (op == FilterOperatorConstants.IsNotNull)
            return !string.IsNullOrEmpty(actual);

        if (op == FilterOperatorConstants.In)
        {
            var tokens = (expected ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return tokens.Any(token => CompareCustomFieldValue(actual, FilterOperatorConstants.Equals, token));
        }

        var actualNumber = 0m;
        var expectedNumber = 0m;
        var bothNumeric = decimal.TryParse(actual, out actualNumber) && decimal.TryParse(expected, out expectedNumber);
        var comparison = bothNumeric
            ? actualNumber.CompareTo(expectedNumber)
            : string.CompareOrdinal(actual ?? string.Empty, expected ?? string.Empty);

        return op switch
        {
            FilterOperatorConstants.Equals => bothNumeric ? comparison == 0 : string.Equals(actual, expected, StringComparison.Ordinal),
            FilterOperatorConstants.NotEquals => bothNumeric ? comparison != 0 : !string.Equals(actual, expected, StringComparison.Ordinal),
            FilterOperatorConstants.GreaterThan => comparison > 0,
            FilterOperatorConstants.LessThan => comparison < 0,
            FilterOperatorConstants.GreaterThanOrEqual => comparison >= 0,
            FilterOperatorConstants.LessThanOrEqual => comparison <= 0,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unrecognised FilterOperatorConstants for CustomFieldMatches."),
        };
    }

    /// <summary>Count of Submitted ScorecardSubmission rows across every InterviewKit whose
    /// InterviewPanel.TicketId is this ticket.</summary>
    private async Task<(bool, string)> EvaluateMinScorecards(TenantDataContext.Entity.TransitionRuleConfig config, TenantDataContext.Entity.Ticket ticket)
    {
        var count = await TenantContext.ScorecardSubmission.AsNoTracking()
            .Where(x => x.Status == ScorecardSubmissionStatusConstants.Submitted)
            .Where(x => x.InterviewKit!.InterviewPanel!.TicketId == ticket.Id)
            .CountAsync();

        return (count >= (config.MinCount ?? 0), "Not enough submitted scorecards yet.");
    }

    /// <summary>Only CompareTo == ScorecardSubmitter exists this cut (TIER0-CHUNK16-SPEC.md §4) —
    /// actorUserId must not equal any InterviewerUserId on a Submitted ScorecardSubmission for
    /// this ticket, the same separation-of-duties check TIER0-CHUNK11B-SPEC.md's Offer.Approve
    /// already does ad hoc.</summary>
    private async Task<(bool, string)> EvaluateNotSameActorAs(TenantDataContext.Entity.Ticket ticket, Guid actorUserId)
    {
        var submittedByActor = await TenantContext.ScorecardSubmission.AsNoTracking()
            .Where(x => x.Status == ScorecardSubmissionStatusConstants.Submitted)
            .Where(x => x.InterviewKit!.InterviewPanel!.TicketId == ticket.Id)
            .AnyAsync(x => x.InterviewerUserId == actorUserId);

        return (!submittedByActor, "You cannot perform this transition on a ticket you submitted a scorecard for.");
    }

    /// <summary>Interpretive proxy, explicitly reasoned through by the spec itself
    /// (TIER0-CHUNK16-SPEC.md §5): InterviewPanelStatusConstants has no Completed member, so
    /// "complete" is read as every non-Cancelled InterviewPanel on this ticket having
    /// ScheduledEnd in the past. Not ground truth — revisit once InterviewPanel gets a real
    /// completion signal.</summary>
    private async Task<(bool, string)> EvaluateAllInterviewsComplete(TenantDataContext.Entity.Ticket ticket)
    {
        var now = DateTime.UtcNow;
        var incomplete = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.TicketId == ticket.Id && x.Status != InterviewPanelStatusConstants.Cancelled)
            .AnyAsync(x => x.ScheduledEnd >= now);

        return (!incomplete, "Not all scheduled interviews have concluded.");
    }

    /// <summary>The exact "open, approved, unfilled" predicate MoveStage's own Hired-kind gate
    /// already resolves for model.OpeningId, reused here as a read-only existence check.</summary>
    private async Task<(bool, string)> EvaluateOpeningApproved(TenantDataContext.Entity.Ticket ticket)
    {
        var exists = await TenantContext.Opening.AsNoTracking()
            .AnyAsync(x => x.JobId == ticket.JobId
                && x.ApprovalStatus == OpeningApprovalStatusConstants.Approved
                && x.ClosedAt == null
                && x.FilledByTicketId == null);

        return (exists, "This job has no approved, unfilled opening.");
    }

    private static (bool, string) EvaluateDaysInStageAtLeast(TenantDataContext.Entity.TransitionRuleConfig config, TenantDataContext.Entity.Ticket ticket)
    {
        var days = (DateTime.UtcNow - ticket.CurrentStageEnteredAt).TotalDays;
        return (days >= (config.Days ?? 0), "This candidate has not been in the current stage long enough.");
    }

    /// <summary>The only attachment-like field anywhere in this codebase (TIER0-CHUNK16-SPEC.md
    /// §5) — Candidate.ResumeFileName via the ticket's CandidateId.</summary>
    private async Task<(bool, string)> EvaluateHasAttachment(TenantDataContext.Entity.Ticket ticket)
    {
        var fileName = await TenantContext.Candidate.AsNoTracking()
            .Where(x => x.Id == ticket.CandidateId)
            .Select(x => x.ResumeFileName)
            .FirstOrDefaultAsync();

        return (!string.IsNullOrEmpty(fileName), "Required attachment is missing.");
    }
}
