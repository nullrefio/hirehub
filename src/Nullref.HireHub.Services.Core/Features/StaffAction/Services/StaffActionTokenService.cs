using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;
using Nullref.HireHub.Services.Core.Features.StaffAction.Models;
using Nullref.HireHub.Services.Core.Features.StaffAction.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.StaffAction.Services;

public interface IStaffActionTokenService
{
    /// <summary>Creates a link token for one person and one action and returns the PLAIN token (the caller puts it in the email;
    /// only its hash is stored). Older unused links of the same person for the same action are revoked, so only the newest one
    /// works. Not exposed over HTTP: it is called by <see cref="IStaffActionNotifier"/>.</summary>
    Task<string> Issue(StaffActionPurposeConstants purpose, Guid userId, Guid subjectId, Guid? stageId = null, Guid? targetStageId = null, TimeSpan? lifetime = null);

    /// <summary>Read-only: what the link is for and whether it can be used now. Changes nothing (the link is not consumed) and
    /// reveals nothing about the tenant unless the link is fully valid, so it is safe to call on page load.</summary>
    [QueryMethod]
    Task<StaffActionSummaryModel> Resolve(ResolveStaffActionModel model);

    /// <summary>Uses the link: re-checks everything, claims the token (single use, atomic), then runs the action as the person it
    /// was issued to. Never throws for a link problem: the answer is a result whose State says why nothing was done. Only a
    /// malformed request (blank token, a decision that does not belong to this link) is an error.</summary>
    [CommandMethod]
    Task<StaffActionResultModel> Execute(ExecuteStaffActionModel model);
}

/// <summary>
/// One-click staff actions from email (Chunk 51). Security model, in the order the checks run:
/// <list type="number">
/// <item>The token is 256 bits of randomness; only its SHA-256 is stored; the lookup runs in the tenant schema the URL slug
/// resolved to, so another tenant's token simply is not found.</item>
/// <item>Resolve never mutates. Execute is the only writer and is reached by a POST that the page sends only when a button is
/// pressed (the token rides in the URL fragment), so a link scanner cannot use the link up.</item>
/// <item>Every condition is checked again at the moment of use, not trusted from issue time: 72 hours, unused, the person still
/// active and still holding the permission (ApproveOffer tenant-wide, or MoveTicketStage on the job), able to see a
/// confidential job, not blocked by separation of duties, and the offer still pending or the ticket still in the stage it was in.</item>
/// <item>The token is claimed with one conditional UPDATE (ConsumedAt IS NULL) before anything is done, so two simultaneous
/// requests cannot both win. A link is burned even when the action then fails: it fails closed, and the person continues in the app.</item>
/// <item>The action runs through the ordinary OfferService / TicketService with the ambient user set to the token's owner, so
/// CreatedBy / ModifiedBy, the transition log and the audit trail name the real person, plus one extra audit entry with purpose
/// EmailLinkAction. A genuine link that fails a check is recorded as a Denied audit entry.</item>
/// </list>
/// OfferService and TicketService are resolved lazily from the service provider: TicketService (through the automation
/// action runner) reaches <see cref="IStaffActionNotifier"/>, which needs this service, so constructor injection would be a cycle.
/// </summary>
[ScopedLifetime]
public class StaffActionTokenService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    ITransitionRuleEvaluationService transitionRuleEvaluationService,
    IServiceProvider serviceProvider)
    : ServiceBase(serviceConfiguration), IStaffActionTokenService
{
    public const string DefaultRejectionReason = "Rejected from an email link.";

    public async Task<string> Issue(StaffActionPurposeConstants purpose, Guid userId, Guid subjectId, Guid? stageId = null, Guid? targetStageId = null, TimeSpan? lifetime = null)
    {
        var now = DateTime.UtcNow;

        // Only the newest link of a person for an action works: revoke older unused ones, and forget the long-expired.
        var forgetBefore = now - TimeSpan.FromDays(7);
        var older = await TenantContext.StaffActionToken
            .Where(x => x.SubjectId == subjectId && x.UserId == userId && x.Purpose == purpose
                && ((x.ConsumedAt == null && x.ExpiresAt > now) || x.ExpiresAt <= forgetBefore))
            .ToListAsync();
        foreach (var row in older)
        {
            if (row.ExpiresAt <= forgetBefore)
                TenantContext.StaffActionToken.Remove(row);
            else
                row.ExpiresAt = now;
        }

        var token = OpaqueTokenGenerator.Generate();
        var entity = new TenantEntity.StaffActionToken
        {
            TokenHash = StaffActionTokenHasher.Hash(token),
            Purpose = purpose,
            UserId = userId,
            SubjectId = subjectId,
            StageId = stageId,
            TargetStageId = targetStageId,
            CreatedAt = now,
            ExpiresAt = now + (lifetime ?? StaffActionRules.LinkLifetime),
        };
        TenantContext.StaffActionToken.Add(entity);

        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch
        {
            // Do not leave a half-written row tracked for the caller's next SaveChanges.
            TenantContext.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return token;
    }

    public async Task<StaffActionSummaryModel> Resolve(ResolveStaffActionModel model)
    {
        model.Validate();

        var evaluation = await Evaluate(model.Token, DateTime.UtcNow);
        if (evaluation.State != StaffActionStateConstants.Valid)
            return new StaffActionSummaryModel { State = evaluation.State };

        var row = evaluation.Row!;
        var candidate = evaluation.Candidate!;
        var job = evaluation.Job!;

        return new StaffActionSummaryModel
        {
            State = StaffActionStateConstants.Valid,
            Purpose = row.Purpose,
            AllowedDecisions = evaluation.AllowedDecisions,
            ActingAsName = evaluation.User!.FullName,
            CandidateName = $"{candidate.FirstName} {candidate.LastName}".Trim(),
            JobTitle = job.Title,
            CurrentStageName = evaluation.CurrentStage?.Name,
            NextStageName = evaluation.Target?.Name,
            StartDate = evaluation.Offer?.StartDate,
            CompensationAmount = evaluation.Offer != null && evaluation.CanViewCompensation ? evaluation.Offer.CompensationAmount : null,
            CompensationCurrency = evaluation.Offer != null && evaluation.CanViewCompensation ? evaluation.Offer.CompensationCurrency : null,
            CompensationHidden = evaluation.Offer != null && !evaluation.CanViewCompensation,
            TicketId = evaluation.Ticket!.Id,
            ExpiresAtUtc = row.ExpiresAt,
        };
    }

    public async Task<StaffActionResultModel> Execute(ExecuteStaffActionModel model)
    {
        model.Validate();

        var now = DateTime.UtcNow;
        var evaluation = await Evaluate(model.Token, now);

        if (evaluation.State != StaffActionStateConstants.Valid)
        {
            // A genuine link that no longer works is worth an audit line (a replayed or stale link, a revoked permission).
            // An unknown token has no owner and no tenant record to attach one to, so it is not audited.
            if (evaluation.Row != null)
                await TryAudit(evaluation.Row, evaluation.Ticket, AuditResultConstants.Denied);

            return new StaffActionResultModel { Succeeded = false, State = evaluation.State };
        }

        var row = evaluation.Row!;
        if (!evaluation.AllowedDecisions.Contains(model.Decision))
        {
            throw new RequestValidationException(nameof(ExecuteStaffActionModel.Decision), "This link cannot be used for that decision.");
        }

        // Claim first, atomically. Whoever gets the row's single "unused" state owns the action.
        if (!await Claim(row, now, UserContextService.IpAddress))
            return new StaffActionResultModel { Succeeded = false, State = StaffActionStateConstants.Used };

        using (ActAs(row.UserId))
        {
            try
            {
                var outcome = await Perform(evaluation, model);
                await auditService.Log(
                    evaluation.AuditSubjectType, evaluation.AuditSubjectId, AuditActionConstants.Update,
                    DataClassConstants.Recruiting, PurposeCodeConstants.EmailLinkAction, AuditResultConstants.Success);

                return new StaffActionResultModel
                {
                    Succeeded = true,
                    State = StaffActionStateConstants.Valid,
                    Purpose = row.Purpose,
                    Outcome = outcome,
                    TicketId = evaluation.Ticket!.Id,
                };
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or EntityNotFoundException or RequestValidationException or ConflictException)
            {
                // The state moved under us (or a workflow rule refused the move). The link stays used: fail closed.
                _logger.LogWarning(ex, "Staff action {Purpose} for user {UserId} on {SubjectId} was refused after the link was claimed.", row.Purpose, row.UserId, row.SubjectId);
                await TryAudit(row, evaluation.Ticket, AuditResultConstants.Denied);
                return new StaffActionResultModel { Succeeded = false, State = StaffActionStateConstants.NoLongerValid };
            }
        }
    }

    private async Task<string> Perform(Evaluation evaluation, ExecuteStaffActionModel model)
    {
        var row = evaluation.Row!;
        var ticketId = evaluation.Ticket!.Id;

        switch (model.Decision)
        {
            case StaffActionDecisionConstants.Approve:
                await serviceProvider.GetRequiredService<IOfferService>()
                    .Approve(ticketId, new ApproveOfferModel { OfferId = row.SubjectId });
                return "Approved";

            case StaffActionDecisionConstants.Reject:
                await serviceProvider.GetRequiredService<IOfferService>()
                    .Reject(ticketId, new RejectOfferModel
                    {
                        OfferId = row.SubjectId,
                        RejectionReason = string.IsNullOrWhiteSpace(model.Comment) ? DefaultRejectionReason : model.Comment.Trim(),
                    });
                return "Rejected";

            case StaffActionDecisionConstants.Advance:
                await serviceProvider.GetRequiredService<ITicketService>()
                    .MoveStage(ticketId, new MoveTicketStageModel
                    {
                        StageId = evaluation.Target!.Id,
                        Note = "Advanced from an email link.",
                    });
                return $"Moved to {evaluation.Target.Name}";

            default:
                throw new InvalidOperationException($"Unsupported decision {model.Decision}.");
        }
    }

    /// <summary>Marks the link used only if it still is unused. Against a real database this is one conditional UPDATE, so of
    /// several simultaneous requests exactly one sees a row change. The EF InMemory provider used by the unit tests has no
    /// ExecuteUpdate, so it falls back to load-and-save (there is no concurrency to lose there).</summary>
    private async Task<bool> Claim(TenantEntity.StaffActionToken row, DateTime now, string? ip)
    {
        var truncatedIp = ip is { Length: > TenantEntity.StaffActionToken.MaxLengthValues.ConsumedIp }
            ? ip[..TenantEntity.StaffActionToken.MaxLengthValues.ConsumedIp]
            : ip;

        if (TenantContext.Database.IsRelational())
        {
            var id = row.Id;
            var changed = await TenantContext.StaffActionToken
                .Where(x => x.Id == id && x.ConsumedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ConsumedAt, now)
                    .SetProperty(x => x.ConsumedIp, truncatedIp));
            TenantContext.Entry(row).State = EntityState.Detached;
            return changed == 1;
        }

        if (row.ConsumedAt != null)
            return false;

        row.ConsumedAt = now;
        row.ConsumedIp = truncatedIp;
        await TenantContext.SaveChangesAsync();
        return true;
    }

    /// <summary>Everything that decides whether a link can be used right now. Read-only. Any doubt is NoLongerValid.</summary>
    private async Task<Evaluation> Evaluate(string rawToken, DateTime now)
    {
        if (UserContextService.TenantId == Guid.Empty || string.IsNullOrWhiteSpace(rawToken))
            return Evaluation.Of(StaffActionStateConstants.Invalid);

        var hash = StaffActionTokenHasher.Hash(rawToken.Trim());
        var row = await TenantContext.StaffActionToken.FirstOrDefaultAsync(x => x.TokenHash == hash);
        if (row == null)
            return Evaluation.Of(StaffActionStateConstants.Invalid);

        if (row.ConsumedAt != null)
            return Evaluation.Of(StaffActionStateConstants.Used, row);
        if (row.ExpiresAt <= now)
            return Evaluation.Of(StaffActionStateConstants.Expired, row);

        var user = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == row.UserId && x.IsActive);
        if (user == null)
            return Evaluation.Of(StaffActionStateConstants.NoLongerValid, row);

        return row.Purpose switch
        {
            StaffActionPurposeConstants.OfferDecision => await EvaluateOfferDecision(row, user),
            StaffActionPurposeConstants.TicketAdvance => await EvaluateTicketAdvance(row, user),
            _ => Evaluation.Of(StaffActionStateConstants.NoLongerValid, row),
        };
    }

    private async Task<Evaluation> EvaluateOfferDecision(TenantEntity.StaffActionToken row, TenantEntity.UserAccount user)
    {
        var stale = Evaluation.Of(StaffActionStateConstants.NoLongerValid, row);

        var offer = await TenantContext.Offer.AsNoTracking().FirstOrDefaultAsync(x => x.Id == row.SubjectId);
        if (offer == null)
            return stale;

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offer.TicketId);
        if (ticket == null)
            return stale;

        stale = stale with { Ticket = ticket };
        if (offer.Status != OfferStatusConstants.PendingApproval)
            return stale;

        var job = await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var candidate = await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.CandidateId);
        if (job == null || candidate == null)
            return stale;

        if (!await jobAuthorizationService.HasTenantWidePermission(user.UserId, PermissionConstants.ApproveOffer))
            return stale;
        if (job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(user.UserId, job.Id))
            return stale;
        if (await OfferSeparationOfDuties.HasScorecardConflict(TenantContext, user.UserId, ticket.Id))
            return stale;

        return new Evaluation(StaffActionStateConstants.Valid, row, user, offer, ticket, job, candidate, null, null,
            await jobAuthorizationService.HasTenantWidePermission(user.UserId, PermissionConstants.ViewCompensation),
            [StaffActionDecisionConstants.Approve, StaffActionDecisionConstants.Reject],
            AuditSubjectTypeConstants.Candidate, ticket.CandidateId);
    }

    private async Task<Evaluation> EvaluateTicketAdvance(TenantEntity.StaffActionToken row, TenantEntity.UserAccount user)
    {
        var stale = Evaluation.Of(StaffActionStateConstants.NoLongerValid, row);

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == row.SubjectId);
        if (ticket == null)
            return stale;

        stale = stale with { Ticket = ticket };
        if (row.StageId == null || row.TargetStageId == null || ticket.CurrentStageId != row.StageId)
            return stale;

        var job = await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var candidate = await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.CandidateId);
        if (job == null || candidate == null)
            return stale;

        if (!await jobAuthorizationService.HasJobPermission(user.UserId, job.Id, PermissionConstants.MoveTicketStage))
            return stale;
        if (job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(user.UserId, job.Id))
            return stale;

        var stages = await TenantContext.PipelineStage.AsNoTracking().Where(x => x.PipelineId == job.PipelineId).ToListAsync();
        var target = StaffActionRules.FindAdvanceTarget(stages, ticket.CurrentStageId);
        if (target == null || target.Id != row.TargetStageId)
            return stale;

        // The pipeline's workflow and any transition rule that would refuse this move in the app refuse it here too (MoveStage
        // checks again on execution).
        if (!await transitionRuleEvaluationService.IsMoveAllowed(job.PipelineId, ticket.CurrentStageId, target.Id))
            return stale;

        var stageTransitionId = await transitionRuleEvaluationService.ResolveStageTransition(job.PipelineId, ticket.CurrentStageId, target.Id);
        if (stageTransitionId != null)
        {
            var rules = await transitionRuleEvaluationService.EvaluateAll(stageTransitionId.Value, ticket.Id, user.UserId);
            if (!rules.Passed)
                return stale;
        }

        // Chunk 53a: the company switches that apply to every move (e.g. credentials required before an Offer stage) refuse the link as well.
        if (!(await transitionRuleEvaluationService.EvaluateCompanyPolicies(ticket.Id, target.Milestone)).Passed)
            return stale;

        return new Evaluation(StaffActionStateConstants.Valid, row, user, null, ticket, job, candidate,
            stages.First(x => x.Id == ticket.CurrentStageId), target, false,
            [StaffActionDecisionConstants.Advance],
            AuditSubjectTypeConstants.Ticket, ticket.Id);
    }

    /// <summary>The audit subject of a link that is not being carried out, resolved from the row (a Denied entry). Best effort:
    /// a link whose subject is gone is simply not audited.</summary>
    private async Task TryAudit(TenantEntity.StaffActionToken row, TenantEntity.Ticket? knownTicket, AuditResultConstants result)
    {
        try
        {
            var ticket = knownTicket;
            if (ticket == null)
            {
                var ticketId = row.Purpose == StaffActionPurposeConstants.OfferDecision
                    ? await TenantContext.Offer.AsNoTracking().Where(x => x.Id == row.SubjectId).Select(x => (Guid?)x.TicketId).FirstOrDefaultAsync()
                    : row.SubjectId;
                ticket = ticketId == null ? null : await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
            }
            if (ticket == null)
                return;

            using (ActAs(row.UserId))
            {
                if (row.Purpose == StaffActionPurposeConstants.OfferDecision)
                {
                    await auditService.Log(AuditSubjectTypeConstants.Candidate, ticket.CandidateId, AuditActionConstants.Update,
                        DataClassConstants.Recruiting, PurposeCodeConstants.EmailLinkAction, result);
                }
                else
                {
                    await auditService.Log(AuditSubjectTypeConstants.Ticket, ticket.Id, AuditActionConstants.Update,
                        DataClassConstants.Recruiting, PurposeCodeConstants.EmailLinkAction, result);
                }
            }
        }
        catch (Exception ex)
        {
            // A failed audit line for a refused request must not turn the friendly answer into a 500.
            _logger.LogError(ex, "Could not write the audit entry for a refused staff action link.");
        }
    }

    /// <summary>Sets the ambient user to the link's owner for the duration of the action and restores it afterwards.</summary>
    private ActingScope ActAs(Guid userId) => new(UserContextService, userId);

    private sealed class ActingScope : IDisposable
    {
        private readonly IUserContextService _context;
        private readonly Guid _previous;

        public ActingScope(IUserContextService context, Guid userId)
        {
            _context = context;
            _previous = context.UserId;
            context.UserId = userId;
        }

        public void Dispose() => _context.UserId = _previous;
    }

    private sealed record Evaluation(
        StaffActionStateConstants State,
        TenantEntity.StaffActionToken? Row,
        TenantEntity.UserAccount? User,
        TenantEntity.Offer? Offer,
        TenantEntity.Ticket? Ticket,
        TenantEntity.Job? Job,
        TenantEntity.Candidate? Candidate,
        TenantEntity.PipelineStage? CurrentStage,
        TenantEntity.PipelineStage? Target,
        bool CanViewCompensation,
        List<StaffActionDecisionConstants> AllowedDecisions,
        AuditSubjectTypeConstants AuditSubjectType,
        Guid AuditSubjectId)
    {
        public static Evaluation Of(StaffActionStateConstants state, TenantEntity.StaffActionToken? row = null)
            => new(state, row, null, null, null, null, null, null, null, false, [], AuditSubjectTypeConstants.Ticket, Guid.Empty);
    }
}
