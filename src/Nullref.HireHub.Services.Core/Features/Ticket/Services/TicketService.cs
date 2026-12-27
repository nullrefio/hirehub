using Nullref.Common.EFFunctional;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Services;

public interface ITicketService
{
    /// <summary>The kanban board: every ticket the caller may see, unpaged, except closed ones (Hired, Rejected, Withdrawn) that have been
    /// in that stage for longer than Company.BoardHideClosedAfterDays (Chunk 52c; null means never hide, OnHold is never hidden). Kept distinct from
    /// <see cref="List"/> — the board renders every column at once and paging it would
    /// break the drag-and-drop columns, whereas a plain ticket list (e.g. "my tickets") is
    /// exactly what paging/filtering is for.</summary>
    /// <param name="savedViewId">Chunk 52e: an optional SavedView (the viewer's own or a tenant-shared one) whose filter narrows the board, applied exactly as
    /// <see cref="List"/> applies it (<see cref="SavedViewTicketFilter"/>); anything else is a 404. The card signals take the same parameter, so both return the same tickets.</param>
    /// <param name="clientId">Chunk 57b: keeps the tickets whose job is at this client (a link from the client page), ANDed with the saved view. The card signals take it too.</param>
    /// <param name="facilityId">Chunk 57b: keeps the tickets whose job is at this facility.</param>
    [QueryMethod]
    Task<ListItemsModel<TicketModel>> ListBoard(Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null);

    [QueryMethod]
    Task<PaginatedResponseModel<TicketModel>> List(TicketListQueryModel query);

    [QueryMethod]
    Task<TicketModel> Get(Guid id);

    [CommandMethod]
    Task<TicketModel> Create(CreateTicketModel model);

    [CommandMethod]
    Task<TicketModel> Update(Guid id, UpdateTicketModel model);

    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>The core kanban-board operation: move a ticket to a new column. Authorization
    /// (PermissionConstants.MoveTicketStage) is enforced at the controller via [HasPermission],
    /// not here — this method assumes the caller is already allowed to act, per ServiceBase's
    /// design (services trust IUserContextService, they don't re-check route-level
    /// permissions).</summary>
    [CommandMethod]
    Task<TicketModel> MoveStage(Guid id, MoveTicketStageModel model);

    /// <summary>Marks a ticket blocked with a reason (Chunk 52c). Permission (EditCandidates) is enforced at the controller; the ticket must
    /// also be one the caller may see on the board (job access and confidentiality, through TicketVisibility), else NotFound. Blocking again
    /// replaces the reason. It never stops a stage move and stays through one. Audited as an Update of the Ticket.</summary>
    [CommandMethod]
    Task<TicketModel> Block(Guid id, BlockTicketModel model);

    /// <summary>Clears the blocked flag (Chunk 52c); a no-op (and no audit entry) on a ticket that is not blocked. Same access rules as
    /// <see cref="Block"/>.</summary>
    [CommandMethod]
    Task<TicketModel> Unblock(Guid id);

    /// <summary>Chunk 59a, the pipeline grid's in-place edit: changes only the fields that are present in <paramref name="model"/> - the assignee (422 <c>assignee_not_found</c> for a user who does not exist or is inactive), the blocked reason (a blank string clears it) and custom field
    /// values (422 <c>custom_field_not_found</c> for an unknown field; a confidential field is ignored for a caller without ViewConfidentialFields). Nothing else can be changed here: the stage goes through <see cref="MoveStage"/> so the workflow rules run. Permission (EditCandidates) is
    /// enforced at the controller; the ticket must also be one the caller may see on the board, else NotFound. Audited as an Update of the Ticket.</summary>
    [CommandMethod]
    Task<TicketModel> PatchFields(Guid id, PatchTicketFieldsModel model);

    /// <summary>A ticket's full stage history, oldest first. Reads the append-only transition
    /// log, which is the source of truth — not Ticket.CurrentStageId.</summary>
    [QueryMethod]
    Task<ListItemsModel<TicketStageTransitionModel>> GetHistory(Guid ticketId);

    /// <summary>The anonymous public status portal (TIER0-CHUNK13-SPEC.md §0 Decisions 1/2/7/8/9)
    /// — looks a Ticket up by PortalToken, no authentication. Throws EntityNotFoundException for
    /// an unknown token, mapped to 404 by PublicPortalController, same pattern every other
    /// Public*Controller uses.</summary>
    [QueryMethod]
    Task<PublicTicketStatusModel> GetPublicStatus(string portalToken);

    /// <summary>The ghosted-tickets worklist (TIER0-CHUNK13-SPEC.md §0 Decisions 5/6) — empty
    /// immediately, at zero query cost, when Company.GuaranteedOutcomeNotificationEnabled is
    /// false. This is a read-only worklist, not a write-time gate on MoveStage.</summary>
    [QueryMethod]
    Task<ListItemsModel<GhostedTicketModel>> GetGhostedTickets();

    /// <summary>POST /tickets/bulk/move-stage — moves a batch of tickets to the same target
    /// stage, partial-success/per-item (TIER0-CHUNK14-SPEC.md §0 Decisions 3-6). Authorization is
    /// checked PER TICKET, inside this method, rather than at the controller — a deliberate,
    /// documented exception to this project's usual "authorization lives at the controller" rule
    /// (Decision 4): a batch can span tickets on different jobs with different job-scoped grants
    /// that the single-resource [HasJobPermission] attribute has no route parameter to express.
    /// A ticket the caller isn't authorized for, or that fails MoveStage's own validation, is
    /// recorded as a Failed result and does not block the rest of the batch. Rejects the whole
    /// request up front (no partial writes at all) when TicketIds.Count exceeds
    /// BulkActionMaxItems.</summary>
    [CommandMethod]
    Task<ListItemsModel<BulkActionResultModel>> BulkMoveStage(BulkMoveStageModel model);

    /// <summary>Every stage of the ticket's job's pipeline other than its current one, with
    /// whether a move there is currently available and why not when it isn't
    /// (TIER0-CHUNK16-SPEC.md §7). Evaluates only Condition-phase rules — for greying out UI
    /// options, never a substitute for MoveStage's own server-side Validator+Condition check at
    /// submission time. Never omits a reachable stage, even one a rule currently blocks.</summary>
    [QueryMethod]
    Task<ListItemsModel<AvailableTransitionModel>> GetAvailableTransitions(Guid ticketId);
}

[ScopedLifetime]
public class TicketService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    ITicketFilterEvaluator filterEvaluator,
    ITicketEmailService ticketEmailService,
    ITransitionRuleEvaluationService transitionRuleEvaluationService,
    ITransitionEffectExecutionService transitionEffectExecutionService,
    IAutomationTriggerService automationTriggerService,
    IChatNotifier? chatNotifier,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), ITicketService
{
    /// <summary>Chat notifier but no mobile notifications (tests): nothing is written to the notification inbox.</summary>
    public TicketService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IAuditService auditService,
        ITicketFilterEvaluator filterEvaluator,
        ITicketEmailService ticketEmailService,
        ITransitionRuleEvaluationService transitionRuleEvaluationService,
        ITransitionEffectExecutionService transitionEffectExecutionService,
        IAutomationTriggerService automationTriggerService,
        IChatNotifier? chatNotifier)
        : this(serviceConfiguration, jobAuthorizationService, auditService, filterEvaluator, ticketEmailService,
            transitionRuleEvaluationService, transitionEffectExecutionService, automationTriggerService, chatNotifier, null)
    {
    }

    /// <summary>Without chat or mobile notifications (tests, the MockData seeder): nothing is ever posted to Slack / Teams or written to the inbox. DI uses the
    /// constructor with both notifiers.</summary>
    public TicketService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IAuditService auditService,
        ITicketFilterEvaluator filterEvaluator,
        ITicketEmailService ticketEmailService,
        ITransitionRuleEvaluationService transitionRuleEvaluationService,
        ITransitionEffectExecutionService transitionEffectExecutionService,
        IAutomationTriggerService automationTriggerService)
        : this(serviceConfiguration, jobAuthorizationService, auditService, filterEvaluator, ticketEmailService,
            transitionRuleEvaluationService, transitionEffectExecutionService, automationTriggerService, null, null)
    {
    }

    /// <summary>TIER0-CHUNK13-SPEC.md §0 Decision 6 — how many days must have elapsed since
    /// Ticket.CurrentStageEnteredAt, with no TicketEmail sent since, before a Rejected/Withdrawn
    /// ticket counts as "ghosted." Three days allows for a recruiter's own manual follow-up
    /// without leaving a real candidate hanging materially longer.</summary>
    public const int GhostedThresholdDays = 3;

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decision 6 — a flat cap on BulkMoveStage. The real risk
    /// being bounded is a fat-fingered or scripted bulk call accidentally emailing hundreds of
    /// candidates from one click, not network abuse (these are authenticated staff actions, a
    /// different threat model than the anonymous-public EnableRateLimiting("public-application")
    /// policy already gates elsewhere in this project).</summary>
    public const int BulkActionMaxItems = 200;

    /// <summary>
    /// Applies both list-scoping concerns from TIER0-CHUNK2-SPEC.md §7 (job-scoping and job confidentiality) to a Ticket queryable,
    /// before paging/projection. The rules live in <see cref="TicketVisibility"/> (Chunk 52a moved them there so the board-signals
    /// endpoint shares them); this only feeds it the current caller.
    /// </summary>
    private Task<IQueryable<TenantDataContext.Entity.Ticket>> ApplyVisibility(IQueryable<TenantDataContext.Entity.Ticket> tickets)
        => TicketVisibility.Apply(jobAuthorizationService, UserContextService.UserId, tickets);

    /// <summary>Strips CustomFieldValues entries keyed by a confidential CustomField for any
    /// caller without ViewConfidentialFields tenant-wide (TIER0-CHUNK2-SPEC.md §7) — field-level
    /// permissions have no job-scoped fallback, unlike Job.IsConfidential. Mutates in place after
    /// materialisation: Dictionary key removal isn't something the jsonb ToModel() projection
    /// can express in SQL, and this needs one confidential-field-id lookup regardless of how
    /// many tickets are in the batch, not one query per ticket.</summary>
    private async Task StripConfidentialFields(List<TicketModel> tickets)
    {
        if (tickets.Count == 0 || tickets.All(x => x.CustomFieldValues.Count == 0))
            return;

        if (await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewConfidentialFields))
            return;

        var confidentialFieldIds = await TenantContext.CustomField.AsNoTracking()
            .Where(x => x.IsConfidential)
            .Select(x => x.Id)
            .ToListAsync();

        if (confidentialFieldIds.Count == 0)
            return;

        foreach (var ticket in tickets)
        {
            foreach (var fieldId in confidentialFieldIds)
                ticket.CustomFieldValues.Remove(fieldId);
        }
    }

    /// <summary>The write-side twin of <see cref="StripConfidentialFields"/>: drops incoming entries keyed by a confidential
    /// CustomField when the caller lacks ViewConfidentialFields tenant-wide. Such a caller is never sent those values (the read
    /// strips them), so the staff UI shows the field empty and a save posts it as null -- without this, that save would silently
    /// wipe the stored value, and a value they typed would be saved but never shown back ("did not persist").</summary>
    private async Task<Dictionary<Guid, string?>> WithoutUnviewableConfidentialValues(Dictionary<Guid, string?> values)
    {
        if (values.Count == 0)
            return values;

        if (await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewConfidentialFields))
            return values;

        var confidentialFieldIds = await TenantContext.CustomField.AsNoTracking()
            .Where(x => x.IsConfidential)
            .Select(x => x.Id)
            .ToListAsync();

        return values.Where(x => !confidentialFieldIds.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
    }

    /// <summary>Fills <see cref="TicketModel.IntegrationClientName"/> (one query for the batch, and none when no ticket
    /// came from an integration client) so the staff UI can say "Submitted via {client}".</summary>
    private async Task FillIntegrationClientNames(List<TicketModel> tickets)
    {
        var clientIds = tickets.Where(x => x.IntegrationClientId != null).Select(x => x.IntegrationClientId!.Value).Distinct().ToList();
        if (clientIds.Count == 0)
            return;

        var names = await TenantContext.IntegrationClient.AsNoTracking()
            .Where(x => clientIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name);

        foreach (var ticket in tickets.Where(x => x.IntegrationClientId != null))
            ticket.IntegrationClientName = names.GetValueOrDefault(ticket.IntegrationClientId!.Value);
    }

    public async Task<ListItemsModel<TicketModel>> ListBoard(Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null)
    {
        var tickets = await ApplyVisibility(TenantContext.Ticket.AsNoTracking());
        tickets = TicketVisibility.ApplyAutoHide(tickets, await TicketVisibility.LoadHideClosedAfterDays(TenantContext), DateTime.UtcNow);
        tickets = await SavedViewTicketFilter.Apply(filterEvaluator, TenantContext, UserContextService.UserId, tickets, savedViewId);
        tickets = await SavedViewTicketFilter.ApplyScope(filterEvaluator, TenantContext, tickets, clientId, facilityId);
        var items = await tickets.Select(x => x.ToModel()).ToListAsync();
        await StripConfidentialFields(items);
        await FillIntegrationClientNames(items);
        return new ListItemsModel<TicketModel> { Items = items };
    }

    public async Task<PaginatedResponseModel<TicketModel>> List(TicketListQueryModel query)
    {
        query.Validate();

        var tickets = await ApplyVisibility(TenantContext.Ticket.AsNoTracking().AsQueryable());

        tickets = tickets
            .WhereNotNull(query.AssignedTo, value => x => x.AssignedToUserId == value)
            .WhereNotNull(query.StageId, value => x => x.CurrentStageId == value)
            // Filtering by Kind rather than by a specific stage is what survives a tenant
            // renaming or inserting stages — "show me only live candidates" must not be a list
            // of stage ids.
            .WhereNotNull(query.StageKind, value => x => x.CurrentStage!.Kind == value)
            // TIER0-CHUNK22-SPEC.md §0 Decision 15 — this filter, plus the existing GET /tickets
            // endpoint, is the whole "flagged applications" review queue this chunk builds.
            .WhereNotNull(query.IntegrityFlagged, value => x => x.IntegrityFlagged == value);

        // TIER0-CHUNK5-SPEC.md §8: FilterAst/SavedViewId are additive, ANDed with the ad-hoc
        // fields above and with ApplyVisibility's row-level scoping — the filter AST never
        // widens past what visibility already narrowed to. query.Validate() above already
        // rejected both being supplied at once.
        // Chunk 52e: the saved-view lookup is shared with ListBoard and the board signals (SavedViewTicketFilter); an unusable view is a 404 (it was
        // an ArgumentException, which the API did not map, so it surfaced as a 500).
        var filterNode = query.SavedViewId.HasValue
            ? await SavedViewTicketFilter.ResolveFilter(TenantContext, UserContextService.UserId, query.SavedViewId.Value)
            : query.FilterAst;
        tickets = await filterEvaluator.Apply(tickets, filterNode, TenantContext);

        var result = await tickets
            .OrderByDescending(x => x.ModifiedTimestamp)
            .Mapper(query, x => x.ToModel())
            .ApplySearch()
            .ApplySort()
            .ToPagedModel();

        await StripConfidentialFields(result.Items);
        await FillIntegrationClientNames(result.Items);

        return result;
    }

    public async Task<TicketModel> Get(Guid id)
    {
        var model = await TenantContext.Ticket.AsNoTracking().Where(x => x.Id == id).Select(x => x.ToModel()).FirstOrDefaultAsync();

        // Permission on the ticket itself (ViewKanbanBoard, or AssignedToUserId) was already
        // checked at the controller via [HasJobPermission]. Confidentiality is layered on top
        // and deliberately not folded into that check (TIER0-CHUNK2-SPEC.md §5/§7) — a
        // confidential job's ticket 404s here even for a caller who passed the permission check,
        // unless they also hold a confidentiality grant.
        if (model != null)
        {
            var jobIsConfidential = await TenantContext.Job.AsNoTracking()
                .Where(x => x.Id == model.JobId)
                .Select(x => x.IsConfidential)
                .FirstOrDefaultAsync();

            if (jobIsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, model.JobId))
                model = null;
        }

        model = model.ThrowIfNotFound(nameof(Get));
        await StripConfidentialFields([model]);
        await FillIntegrationClientNames([model]);
        return model;
    }

    public async Task<TicketModel> Create(CreateTicketModel model)
    {
        // A ticket enters at the first stage of its job's pipeline. Resolve it before inserting:
        // CurrentStageId is required, and a ticket with no initial transition row would be
        // invisible to every cohort report forever.
        var job = await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == model.JobId)
            .ThrowIfNotFoundAsync(nameof(Create));

        var firstStage = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == job.PipelineId)
            .OrderBy(x => x.Ordinal)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException(
                $"{nameof(Create)}: pipeline {job.PipelineId} has no stages; a job cannot accept candidates.");

        var occurredAt = DateTime.UtcNow;

        var entity = new TenantDataContext.Entity.Ticket
        {
            Title = model.Title,
            CandidateId = model.CandidateId,
            JobId = model.JobId,
            AssignedToUserId = model.AssignedToUserId,
            CurrentStageId = firstStage.Id,
            CurrentStageEnteredAt = occurredAt,
            // TIER0-CHUNK13-SPEC.md §0 Decision 4: generated once here, never rotated, same
            // pattern InterviewSlotOffer.Token/Offer.Token already establish.
            PortalToken = OpaqueTokenGenerator.Generate(),
            CustomFieldValues = model.CustomFieldValues.Count == 0
                ? []
                : new Dictionary<Guid, string?>(model.CustomFieldValues),
        };

        TenantContext.Ticket.Add(entity);

        // The initial transition: FromStageId null means "entered the pipeline".
        TenantContext.TicketStageTransition.Add(new TenantDataContext.Entity.TicketStageTransition
        {
            TicketId = entity.Id,
            FromStageId = null,
            ToStageId = firstStage.Id,
            OccurredAt = occurredAt,
            ActorUserId = UserContextService.UserId,
            WasSkipped = false,
            IsAutomated = false,
        });

        await TenantContext.SaveChangesAsync();

        // TIER0-CHUNK17-SPEC.md Section 5 -- fired after this SaveChangesAsync commits,
        // awaited inline (not detached) so the scoped TenantDataContext is not disposed out
        // from under it; never throws out to this caller.
        await automationTriggerService.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: entity.Id);

        // Chunk 50b: a staff-created ticket is a "new application" for the chat channels (queue only, never throws).
        if (chatNotifier != null)
            await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.NewApplication, entity.Id));

        // Mobile inbox: the job's owners hear about the new applicant (never throws).
        if (notificationEvents != null)
            await notificationEvents.TicketCreated(entity.Id);

        return await Get(entity.Id);
    }

    public async Task<TicketModel> Update(Guid id, UpdateTicketModel model)
    {
        var entity = await TenantContext.Ticket
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.Title = model.Title;
        entity.AssignedToUserId = model.AssignedToUserId;
        ApplyCustomFieldValues(entity, await WithoutUnviewableConfidentialValues(model.CustomFieldValues));
        await TenantContext.SaveChangesAsync();

        return await Get(id);
    }

    /// <summary>Tombstones a ticket — never physically removes it (TIER0-CHUNK21-SPEC.md §0
    /// Decisions 2/4, FEATURES.md §8.2). Sets IsDeleted/DeletedAt/DeletedByUserId; the
    /// TicketStageTransition history, and every Offer/TicketEmail/InterviewPanel/
    /// InterviewSlotOffer cascaded off this ticket, are all left exactly as they were — nothing is
    /// destroyed by this call. Deliberately does NOT check LegalHold here (Decision 9) — hold
    /// enforcement is the purge worker's job, since tombstoning destroys nothing a hold needs to
    /// protect against. Same route, same EditCandidates permission, same 204 contract as before
    /// this chunk.
    ///
    /// Looks the entity up with .IgnoreQueryFilters() — an addition beyond the spec's own §7
    /// code sketch, needed for the idempotency behaviour that same section's comment and §11's
    /// test list both require ("a second delete of an already-tombstoned ticket is a no-op...
    /// no exception"): TicketConfiguration's HasQueryFilter(x => !x.IsDeleted) would otherwise
    /// hide an already-tombstoned row from this exact query, turning the intended no-op into a
    /// NotFound throw on the second call. Flagged in PROGRESS.md as a spec-code/spec-test
    /// discrepancy resolved in favor of the explicitly-stated idempotent/no-exception intent,
    /// not a new IgnoreQueryFilters call site added to Decision 5's own two-exception list for
    /// any other reason — this one only ever needs to see a row this exact caller already knows
    /// the id of.</summary>
    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.Ticket
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        if (entity.IsDeleted) return; // idempotent — a second delete of an already-tombstoned ticket is a no-op

        entity.IsDeleted = true;
        entity.DeletedAt = DateTime.UtcNow;
        entity.DeletedByUserId = UserContextService.UserId;
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Ticket, id, AuditActionConstants.Delete,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
    }

    public async Task<TicketModel> Block(Guid id, BlockTicketModel model)
    {
        model.Validate();

        var entity = await LoadVisibleForBlocking(id, nameof(Block));

        entity.BlockedReason = model.Reason.Trim();
        entity.BlockedAt = DateTime.UtcNow;
        entity.BlockedByUserId = UserContextService.UserId;
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Ticket, id, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return await Get(id);
    }

    public async Task<TicketModel> Unblock(Guid id)
    {
        var entity = await LoadVisibleForBlocking(id, nameof(Unblock));

        if (entity.BlockedReason == null)
            return await Get(id);

        entity.BlockedReason = null;
        entity.BlockedAt = null;
        entity.BlockedByUserId = null;
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Ticket, id, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return await Get(id);
    }

    public async Task<TicketModel> PatchFields(Guid id, PatchTicketFieldsModel model)
    {
        model.Validate();

        var entity = await LoadVisibleForBlocking(id, nameof(PatchFields));

        if (model.ClearAssignee == true)
        {
            entity.AssignedToUserId = null;
        }
        else if (model.AssignedToUserId is { } assigneeId)
        {
            if (!await TenantContext.UserAccount.AsNoTracking().AnyAsync(x => x.UserId == assigneeId && x.IsActive))
                throw new CodedUnprocessableException("assignee_not_found", "That user does not exist or is no longer active.");
            entity.AssignedToUserId = assigneeId;
        }

        if (model.BlockedReason != null)
        {
            var reason = model.BlockedReason.Trim();
            if (reason.Length == 0)
            {
                entity.BlockedReason = null;
                entity.BlockedAt = null;
                entity.BlockedByUserId = null;
            }
            else
            {
                entity.BlockedReason = reason;
                entity.BlockedAt = DateTime.UtcNow;
                entity.BlockedByUserId = UserContextService.UserId;
            }
        }

        if (model.CustomFieldValues is { Count: > 0 } customFields)
        {
            var fieldIds = customFields.Keys.ToList();
            var known = await TenantContext.CustomField.AsNoTracking().Where(x => fieldIds.Contains(x.Id)).Select(x => x.Id).ToListAsync();
            if (known.Count != fieldIds.Count)
                throw new CodedUnprocessableException("custom_field_not_found", "One of the custom fields does not exist.");

            ApplyCustomFieldValues(entity, await WithoutUnviewableConfidentialValues(customFields));
        }

        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Ticket, id, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return await Get(id);
    }

    /// <summary>The tracked ticket, only if the caller may see it on the board (job access and confidentiality); otherwise NotFound, the same
    /// answer a confidential job's ticket gets everywhere else.</summary>
    private async Task<TenantDataContext.Entity.Ticket> LoadVisibleForBlocking(Guid id, string operation)
    {
        var tickets = await ApplyVisibility(TenantContext.Ticket.AsQueryable());
        return await tickets.FirstOrDefaultAsync(x => x.Id == id).ThrowIfNotFoundAsync(operation);
    }

    /// <summary>
    /// Moves a ticket and records the move. Everything here happens in one SaveChanges so the
    /// denormalised Ticket.CurrentStageId/CurrentStageEnteredAt cache can never drift from the
    /// append-only transition log that is the actual source of truth.
    ///
    /// Skipped stages get synthetic rows. Without them "reached stage N or later" is
    /// uncomputable and intermediate stage counts are silently inflated — the exact defect
    /// Greenhouse documents in its own funnel reporting.
    /// </summary>
    public async Task<TicketModel> MoveStage(Guid id, MoveTicketStageModel model)
    {
        var isAutomationOriginated = model.IsAutomationOriginated;

        var entity = await TenantContext.Ticket
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(MoveStage));

        if (entity.CurrentStageId == model.StageId)
            return await Get(id);

        var job = await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == entity.JobId)
            .ThrowIfNotFoundAsync(nameof(MoveStage));

        var pipelineStages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == job.PipelineId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        var target = pipelineStages.FirstOrDefault(x => x.Id == model.StageId)
            ?? throw new ArgumentException(
                $"{nameof(MoveStage)}: stage {model.StageId} does not belong to pipeline {job.PipelineId}.");

        var current = pipelineStages.FirstOrDefault(x => x.Id == entity.CurrentStageId);
        var occurredAt = DateTime.UtcNow;
        // TIER0-CHUNK17-SPEC.md Section 0 Decision 9 -- an automation-originated move
        // (isAutomationOriginated: true, only ever passed by
        // IAutomationActionExecutionService's own MoveStage action) records the system
        // sentinel actor here, not whatever human happens to be signed in for the current
        // request -- the same actorId then flows into rule evaluation below, so an
        // automated move is evaluated as the system actor too, not exempted from any gate.
        var actorId = isAutomationOriginated ? Guid.Empty : UserContextService.UserId;

        // The pipeline's workflow: only a move some transition allows (an exact from-to one, or an "any Active stage" one such as
        // Reject/Withdraw) goes ahead; anything else is refused with a 409 that names both stages and the allowed targets. This is
        // the one place every stage change passes through (drag and drop, bulk move, automation, hire, integration withdraw,
        // email-link advance), so nothing else needs its own check. Asked first: a move the workflow forbids never reaches the
        // Opening/OutcomeReason gates below. Moving to the stage the ticket is already on returned above, and a ticket's first
        // placement (Create, the public and integration apply flows) is not a move.
        await transitionRuleEvaluationService.EnsureMoveAllowed(job.PipelineId, entity.CurrentStageId, target.Id);

        // Chunk 58a: what the move dialog supplied for the submittal (contact, note, presented rates) is checked BEFORE the ticket moves, so a bad pick refuses the move instead of
        // leaving a moved card with no submittal. Only read for a move into a Submitted-to-client stage; the CreateSubmittal effect on the transition uses it after the commit.
        var submittalDetails = target.Milestone == StageMilestoneConstants.ClientSubmitted ? model.Submittal : null;
        if (submittalDetails != null)
        {
            submittalDetails.Validate();
            if (submittalDetails.HasAnyRate() && !isAutomationOriginated
                && !await jobAuthorizationService.HasTenantWidePermission(actorId, PermissionConstants.ViewRates))
            {
                throw new CodedForbiddenException("view_rates_required", "Pay and bill rates need the View Rates permission.");
            }

            if (submittalDetails.ClientContactId is { } submittalContactId)
                await SubmittalContacts.Validate(TenantContext, job.FacilityId, submittalContactId);
        }

        // TIER0-CHUNK4-SPEC.md §0/§5: a Hired-kind transition can be asked to consume a
        // specific, approved, unfilled Opening on this ticket's Job — required when the tenant's
        // Company.RequireOpeningsForHires is on, honoured (not required) otherwise. Resolved
        // before any transition rows are written so a bad OpeningId fails the whole call rather
        // than leaving a stage-transition row with no matching fill.
        TenantDataContext.Entity.Opening? openingToFill = null;
        if (target.Kind == StageKindConstants.Hired)
        {
            var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
            var openingsRequired = company?.RequireOpeningsForHires == true;

            if (model.OpeningId == null)
            {
                if (openingsRequired)
                {
                    throw new InvalidOperationException(
                        $"{nameof(MoveStage)}: this tenant requires an Opening to complete a hire, and none was supplied.");
                }
            }
            else
            {
                openingToFill = await TenantContext.Opening.FirstOrDefaultAsync(x => x.Id == model.OpeningId);
                if (openingToFill == null || openingToFill.JobId != entity.JobId)
                {
                    throw new ArgumentException(
                        $"{nameof(MoveStage)}: Opening {model.OpeningId} does not belong to Job {entity.JobId}.");
                }
                if (openingToFill.ApprovalStatus != OpeningApprovalStatusConstants.Approved)
                {
                    throw new ArgumentException(
                        $"{nameof(MoveStage)}: Opening {model.OpeningId} is not Approved.");
                }
                if (openingToFill.FilledByTicketId != null)
                {
                    throw new ArgumentException(
                        $"{nameof(MoveStage)}: Opening {model.OpeningId} is already filled.");
                }
                if (openingToFill.ClosedAt != null)
                {
                    throw new ArgumentException(
                        $"{nameof(MoveStage)}: Opening {model.OpeningId} is already closed.");
                }
            }
        }

        // TIER0-CHUNK9-SPEC.md §0 Decision 2/§7: independent of, and alongside, the Opening gate
        // above (a stage has exactly one Kind, so in practice at most one gate is ever active per
        // call — Decision 11). Mandatory entering a Rejected-kind stage, optional entering a
        // Withdrawn-kind stage, forbidden on any other target.
        if (target.Kind == StageKindConstants.Rejected)
        {
            if (model.OutcomeReasonId == null)
            {
                throw new InvalidOperationException(
                    $"{nameof(MoveStage)}: an OutcomeReasonId is required when moving to a Rejected-kind stage.");
            }

            var reason = await TenantContext.OutcomeReason.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == model.OutcomeReasonId.Value);
            if (reason == null || reason.StageKind != StageKindConstants.Rejected)
            {
                throw new ArgumentException(
                    $"{nameof(MoveStage)}: OutcomeReason {model.OutcomeReasonId} does not exist or is not a Rejected-kind reason.");
            }
        }
        else if (target.Kind == StageKindConstants.Withdrawn)
        {
            if (model.OutcomeReasonId != null)
            {
                var reason = await TenantContext.OutcomeReason.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == model.OutcomeReasonId.Value);
                if (reason == null || reason.StageKind != StageKindConstants.Withdrawn)
                {
                    throw new ArgumentException(
                        $"{nameof(MoveStage)}: OutcomeReason {model.OutcomeReasonId} does not exist or is not a Withdrawn-kind reason.");
                }
            }
        }
        else if (model.OutcomeReasonId != null)
        {
            throw new ArgumentException(
                $"{nameof(MoveStage)}: an OutcomeReasonId may only be supplied when moving to a Rejected- or Withdrawn-kind stage.");
        }

        // TIER0-CHUNK16-SPEC.md §0 Decision 5/§7 step 1: rule evaluation runs after the existing
        // Kind-based gates above (Opening resolution, OutcomeReason validation) and before any
        // TicketStageTransition row is written below. A null ResolveStageTransition result means
        // no StageTransition is configured for this (pipeline, from, to) pair — proceed exactly
        // as today, unconditionally. This preserves zero behavior change for every tenant/
        // pipeline that has not configured a transition. When one IS resolved, both phases of its
        // rules are evaluated regardless of Phase (Condition-phase rules are never trusted
        // client-side only) and a failure throws a CodedUnprocessableException (422), so the API
        // returns the real reason and BulkMoveStage's existing per-ticket
        // try/catch handles it with zero changes to BulkMoveStage itself.
        var stageTransitionId = await transitionRuleEvaluationService.ResolveStageTransition(
            job.PipelineId, entity.CurrentStageId, target.Id);

        if (stageTransitionId != null)
        {
            var evaluation = await transitionRuleEvaluationService.EvaluateAll(stageTransitionId.Value, entity.Id, actorId);
            if (!evaluation.Passed)
            {
                // Typed (422 transition_rule_failed) so the API answers with the rule's own message instead of a 500;
                // BulkMoveStage still surfaces ex.Message per ticket.
                throw new CodedUnprocessableException("transition_rule_failed",
                    string.Join(" ", evaluation.FailureMessages));
            }
        }

        // Chunk 53a: the company switches that apply to every move, with or without a StageTransition row (today: BlockSubmitWhenCredentialsMissing
        // for a move into an Offer-milestone stage). The same engine and the same 422 as a failed rule above.
        var companyPolicies = await transitionRuleEvaluationService.EvaluateCompanyPolicies(entity.Id, target.Milestone);
        if (!companyPolicies.Passed)
            throw new CodedUnprocessableException("transition_rule_failed", string.Join(" ", companyPolicies.FailureMessages));

        // Forward jumps leave a gap. Record each bypassed stage so the funnel still sees the
        // candidate pass through it. Backward moves get a single row and no skips — moving back
        // does not mean the candidate "un-reached" anything.
        TenantDataContext.Entity.TicketStageTransition finalTransition;

        if (current != null && target.Ordinal > current.Ordinal + 1)
        {
            var skipped = pipelineStages
                .Where(x => x.Ordinal > current.Ordinal && x.Ordinal < target.Ordinal)
                .OrderBy(x => x.Ordinal)
                .ToList();

            var fromId = current.Id;
            foreach (var stage in skipped)
            {
                TenantContext.TicketStageTransition.Add(new TenantDataContext.Entity.TicketStageTransition
                {
                    TicketId = entity.Id,
                    FromStageId = fromId,
                    ToStageId = stage.Id,
                    OccurredAt = occurredAt,
                    ActorUserId = actorId,
                    WasSkipped = true,
                    IsAutomated = false,
                });
                fromId = stage.Id;
            }

            finalTransition = new TenantDataContext.Entity.TicketStageTransition
            {
                TicketId = entity.Id,
                FromStageId = fromId,
                ToStageId = target.Id,
                OccurredAt = occurredAt,
                ActorUserId = actorId,
                WasSkipped = false,
                IsAutomated = false,
                Note = model.Note,
                OutcomeReasonId = model.OutcomeReasonId,
            };
            TenantContext.TicketStageTransition.Add(finalTransition);
        }
        else
        {
            finalTransition = new TenantDataContext.Entity.TicketStageTransition
            {
                TicketId = entity.Id,
                FromStageId = entity.CurrentStageId,
                ToStageId = target.Id,
                OccurredAt = occurredAt,
                ActorUserId = actorId,
                WasSkipped = false,
                IsAutomated = false,
                Note = model.Note,
                OutcomeReasonId = model.OutcomeReasonId,
            };
            TenantContext.TicketStageTransition.Add(finalTransition);
        }

        entity.CurrentStageId = target.Id;
        entity.CurrentStageEnteredAt = occurredAt;

        // Same SaveChanges as the transition row above — the fill and the hire must commit
        // atomically, same rule the CurrentStageId/CurrentStageEnteredAt cache already follows.
        if (openingToFill != null)
        {
            openingToFill.FilledByTicketId = entity.Id;
            openingToFill.ClosedAt = occurredAt;
        }

        await TenantContext.SaveChangesAsync();

        // TIER0-CHUNK16-SPEC.md §0 Decision 10/§7 step 2: effects run after this same
        // SaveChangesAsync has committed the transition row, CurrentStageId cache and Opening
        // fill together — deliberately outside that atomic write, since effects are best-effort
        // and must never roll back or block the already-committed move.
        if (stageTransitionId != null)
        {
            await transitionEffectExecutionService.Execute(stageTransitionId.Value, entity.Id, finalTransition.Id, actorId, submittalDetails);
        }

        // TIER0-CHUNK17-SPEC.md Section 5 -- fired after the transition/effect work above has
        // committed. isAutomationOriginated is threaded straight through: Section 0 Decision 13
        // -- an automation-caused move must never re-trigger TicketEnteredStage again.
        await automationTriggerService.Fire(
            AutomationTriggerKindConstants.TicketEnteredStage,
            ticketId: entity.Id,
            stageId: target.Id,
            isAutomationOriginated: isAutomationOriginated);

        // Chunk 50b: a move into a Hired-kind stage (by anyone, including an automation rule or a one-click email link).
        if (target.Kind == StageKindConstants.Hired && chatNotifier != null)
            await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.CandidateHired, entity.Id));

        // Mobile inbox: the candidate hears about it only when the candidate-facing stage label changed (never throws).
        if (notificationEvents != null)
            await notificationEvents.StageChanged(entity.Id, current?.Id, target.Id);

        return await Get(id);
    }

    public async Task<ListItemsModel<TicketStageTransitionModel>> GetHistory(Guid ticketId)
    {
        // Same 404-shaped confidentiality rule as Get — permission on the ticket itself was
        // already checked at the controller via [HasJobPermission].
        var jobId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => (Guid?)x.JobId)
            .FirstOrDefaultAsync();

        if (jobId != null)
        {
            var jobIsConfidential = await TenantContext.Job.AsNoTracking()
                .Where(x => x.Id == jobId)
                .Select(x => x.IsConfidential)
                .FirstOrDefaultAsync();

            if (jobIsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, jobId.Value))
                jobId = null;
        }

        if (jobId == null)
            return new ListItemsModel<TicketStageTransitionModel> { Items = [] };

        return new ListItemsModel<TicketStageTransitionModel>
        {
            Items = await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => x.TicketId == ticketId)
            .OrderBy(x => x.OccurredAt)
            .ThenBy(x => x.CreatedTimestamp)
            // A single MoveStage call can add several rows (skipped-stage fill-ins plus the final
            // move) that all share the same OccurredAt, and even CreatedTimestamp when the clock's
            // resolution is coarser than the time it takes to add them within one SaveChanges. The
            // target stage's own pipeline Ordinal breaks that tie deterministically: skip rows are
            // always created in ascending Ordinal order ending with the final (highest-Ordinal, for
            // a forward move) row, so this reproduces that same order rather than an arbitrary one.
            .ThenBy(x => x.ToStage!.Ordinal)
            .Select(x => new TicketStageTransitionModel
            {
                Id = x.Id,
                FromStageId = x.FromStageId,
                FromStageName = x.FromStage != null ? x.FromStage.Name : null,
                ToStageId = x.ToStageId,
                ToStageName = x.ToStage!.Name,
                OccurredAt = x.OccurredAt,
                ActorUserId = x.ActorUserId,
                WasSkipped = x.WasSkipped,
                IsAutomated = x.IsAutomated,
                Note = x.Note,
                OutcomeReasonId = x.OutcomeReasonId,
            })
            .ToListAsync()
        };
    }

    /// <summary>
    /// The anonymous public status portal (TIER0-CHUNK13-SPEC.md §0 Decisions 1/2/7/8/9) —
    /// looks a Ticket up by PortalToken alone, no authentication of any kind. Decision 9's
    /// Kind-based fallback covers a null CandidateFacingName; Decision 8 omits the contact
    /// section entirely (rather than inventing a fallback contact) when AssignedToUserId is
    /// null; Decision 1/7 exposes OutcomeReason.Name only when both the current stage is
    /// Rejected/Withdrawn-kind AND Company.ShowOutcomeReasonToCandidates is true, matched to the
    /// specific TicketStageTransition that moved this ticket into its current stage (TicketId +
    /// ToStageId == CurrentStageId, most recent OccurredAt) — not any OutcomeReasonId ever
    /// recorded on any transition for this ticket. The mapping itself lives in
    /// <see cref="CandidateFacingStatusBuilder"/>, shared with the candidate hub.
    /// </summary>
    public async Task<PublicTicketStatusModel> GetPublicStatus(string portalToken)
    {
        var entity = await TenantContext.Ticket.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PortalToken == portalToken)
            .ThrowIfNotFoundAsync(nameof(GetPublicStatus));

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync()
            ?? new TenantDataContext.Entity.Company { Name = string.Empty };

        var statuses = await CandidateFacingStatusBuilder.Build(TenantContext, [entity], company.ShowOutcomeReasonToCandidates);

        // The builder omits a ticket whose job or current stage is gone: not found, same as before.
        var status = statuses.GetValueOrDefault(entity.Id);
        status.ThrowIfNotFound(nameof(GetPublicStatus));

        return new PublicTicketStatusModel
        {
            JobTitle = status!.JobTitle,
            CompanyName = company.Name,
            CompanyLogoUrl = company.LogoUrl,
            CompanyPrimaryColorHex = company.PrimaryColorHex,
            StageLabel = status.StageLabel,
            StageKind = status.StageKind,
            ContactName = status.ContactName,
            ContactEmail = status.ContactEmail,
            OutcomeReasonName = status.OutcomeReasonName,
        };
    }

    /// <summary>
    /// TIER0-CHUNK16-SPEC.md §7 — every stage of the ticket's job's pipeline other than its
    /// current one, resolved and Condition-evaluated the same way MoveStage's own step 1 resolves
    /// a StageTransition, but only Condition-phase rules (GetAvailableTransitions never
    /// substitutes for MoveStage's own full, both-phase server-side check at submission time — §0
    /// Decision 5). A stage the pipeline's workflow does not allow a move to at all (no transition from the ticket's stage, see
    /// ITransitionRuleEvaluationService.IsMoveAllowed) is returned unavailable, with the workflow's refusal as its reason. An
    /// allowed stage with no rules on its transition is available. A
    /// stage whose resolved StageTransition's conditions fail is still returned, marked
    /// unavailable with its reasons — never omitted, the same "never let something disappear
    /// silently" principle TIER0-CHUNK1-SPEC.md §9 applied to the board's Unmapped column.
    /// </summary>
    public async Task<ListItemsModel<AvailableTransitionModel>> GetAvailableTransitions(Guid ticketId)
    {
        var entity = await TenantContext.Ticket.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == ticketId)
            .ThrowIfNotFoundAsync(nameof(GetAvailableTransitions));

        var job = await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == entity.JobId)
            .ThrowIfNotFoundAsync(nameof(GetAvailableTransitions));

        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == job.PipelineId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        var actorId = UserContextService.UserId;
        var results = new List<AvailableTransitionModel>();
        var workflow = await PipelineWorkflowResolver.Load(TenantContext, job.PipelineId);

        foreach (var stage in stages)
        {
            if (stage.Id == entity.CurrentStageId)
                continue;

            // The pipeline's workflow does not allow this move at all: listed, but unavailable, with the reason.
            if (!workflow.IsAllowed(entity.CurrentStageId, stage.Id))
            {
                results.Add(new AvailableTransitionModel
                {
                    StageId = stage.Id,
                    StageName = stage.Name,
                    StageTransitionId = null,
                    TransitionName = null,
                    IsAvailable = false,
                    DisabledReasons = [workflow.DescribeRefusal(entity.CurrentStageId, stage.Id)],
                });
                continue;
            }

            var stageTransitionId = await transitionRuleEvaluationService.ResolveStageTransition(job.PipelineId, entity.CurrentStageId, stage.Id);

            if (stageTransitionId == null)
            {
                results.Add(new AvailableTransitionModel
                {
                    StageId = stage.Id,
                    StageName = stage.Name,
                    StageTransitionId = null,
                    TransitionName = null,
                    IsAvailable = true,
                    DisabledReasons = [],
                });
                continue;
            }

            var transitionName = await TenantContext.StageTransition.AsNoTracking()
                .Where(x => x.Id == stageTransitionId.Value)
                .Select(x => x.Name)
                .FirstOrDefaultAsync();

            var evaluation = await transitionRuleEvaluationService.EvaluateConditions(stageTransitionId.Value, ticketId, actorId);

            results.Add(new AvailableTransitionModel
            {
                StageId = stage.Id,
                StageName = stage.Name,
                StageTransitionId = stageTransitionId,
                TransitionName = transitionName,
                IsAvailable = evaluation.Passed,
                DisabledReasons = evaluation.Passed ? [] : evaluation.FailureMessages,
            });
        }

        // Chunk 53a: a stage the company's switches would refuse (BlockSubmitWhenCredentialsMissing) is listed unavailable with the reason, like a failed condition.
        foreach (var result in results.Where(x => x.IsAvailable))
        {
            var stage = stages.First(x => x.Id == result.StageId);
            var policies = await transitionRuleEvaluationService.EvaluateCompanyPolicies(ticketId, stage.Milestone);
            if (policies.Passed)
                continue;

            result.IsAvailable = false;
            result.DisabledReasons = [.. result.DisabledReasons, .. policies.FailureMessages];
        }

        return new ListItemsModel<AvailableTransitionModel> { Items = results };
    }

    /// <summary>
    /// TIER0-CHUNK13-SPEC.md §0 Decision 5/6 — off (the default) returns an empty list at zero
    /// query cost. On, surfaces every Ticket whose CurrentStage.Kind is Rejected/Withdrawn, whose
    /// CurrentStageEnteredAt is more than GhostedThresholdDays old, and for which no TicketEmail
    /// row has SentAt >= CurrentStageEnteredAt — keyed off CurrentStageEnteredAt specifically so
    /// a reactivated-then-re-rejected ticket's clock genuinely restarts.
    /// </summary>
    public async Task<ListItemsModel<GhostedTicketModel>> GetGhostedTickets()
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        if (company?.GuaranteedOutcomeNotificationEnabled != true)
            return new ListItemsModel<GhostedTicketModel> { Items = [] };

        var threshold = DateTime.UtcNow.AddDays(-GhostedThresholdDays);

        var candidateTickets = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.CurrentStage!.Kind == StageKindConstants.Rejected || x.CurrentStage!.Kind == StageKindConstants.Withdrawn)
            .Where(x => x.CurrentStageEnteredAt <= threshold)
            .Select(x => new
            {
                x.Id,
                x.CandidateId,
                x.JobId,
                x.CurrentStageId,
                StageName = x.CurrentStage!.Name,
                x.CurrentStageEnteredAt,
            })
            .ToListAsync();

        if (candidateTickets.Count == 0)
            return new ListItemsModel<GhostedTicketModel> { Items = [] };

        var ticketIds = candidateTickets.Select(x => x.Id).ToList();

        // TicketId -> the most recent SentAt among that ticket's emails, so "sent since
        // CurrentStageEnteredAt" is a single per-ticket comparison rather than a correlated
        // subquery per row.
        var lastSentByTicket = await TenantContext.TicketEmail.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId))
            .GroupBy(x => x.TicketId)
            .Select(g => new { TicketId = g.Key, LastSentAt = g.Max(e => e.SentAt) })
            .ToDictionaryAsync(x => x.TicketId, x => x.LastSentAt);

        var ghosted = candidateTickets
            .Where(x => !lastSentByTicket.TryGetValue(x.Id, out var lastSentAt) || lastSentAt < x.CurrentStageEnteredAt)
            .ToList();

        if (ghosted.Count == 0)
            return new ListItemsModel<GhostedTicketModel> { Items = [] };

        var candidateIds = ghosted.Select(x => x.CandidateId).Distinct().ToList();
        var candidateNames = await TenantContext.Candidate.AsNoTracking()
            .Where(x => candidateIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        var jobIds = ghosted.Select(x => x.JobId).Distinct().ToList();
        var jobTitles = await TenantContext.Job.AsNoTracking()
            .Where(x => jobIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Title);

        var now = DateTime.UtcNow;
        return new ListItemsModel<GhostedTicketModel>
        {
            Items = ghosted.Select(x => new GhostedTicketModel
            {
                TicketId = x.Id,
                CandidateId = x.CandidateId,
                CandidateDisplayName = candidateNames.GetValueOrDefault(x.CandidateId, string.Empty),
                JobId = x.JobId,
                JobTitle = jobTitles.GetValueOrDefault(x.JobId, string.Empty),
                StageId = x.CurrentStageId,
                StageName = x.StageName,
                DaysSinceEnteredStage = (int)(now - x.CurrentStageEnteredAt).TotalDays,
            }).ToList()
        };
    }

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decision 4 — reproduces CheckJobPermissionFilter's exact
    /// two-step logic (tenant-wide fast path, then job-scoped grant lookup) per ticket, by calling
    /// IJobAuthorizationService.HasResourcePermission directly rather than duplicating its
    /// internals (confirmed identical by reading CheckJobPermissionFilter in full per spec §2).
    /// Decision 5: never all-or-nothing — an unauthorized or invalid-transition ticket is a Failed
    /// result, the rest of the batch still runs. Decision 3's "-with-template" half: a supplied
    /// EmailTemplateId additionally emails each successfully-moved ticket's candidate; a failed
    /// send does not undo the already-successful move, but is reported as its own distinct
    /// partial failure so the caller isn't misled into thinking silence means the candidate was
    /// notified.</summary>
    public async Task<ListItemsModel<BulkActionResultModel>> BulkMoveStage(BulkMoveStageModel model)
    {
        model.Validate();

        if (model.TicketIds.Count > BulkActionMaxItems)
        {
            throw new ArgumentException(
                $"{nameof(BulkMoveStage)}: a batch may contain at most {BulkActionMaxItems} tickets (received {model.TicketIds.Count}).");
        }

        var results = new List<BulkActionResultModel>();
        var userId = UserContextService.UserId;

        foreach (var ticketId in model.TicketIds)
        {
            var authorized = await jobAuthorizationService.HasResourcePermission(
                userId, ticketId, JobResourceKind.Ticket, PermissionConstants.MoveTicketStage);

            if (!authorized)
            {
                results.Add(new BulkActionResultModel { TicketId = ticketId, Succeeded = false, Error = "Not authorized to move this ticket." });
                continue;
            }

            // Sending the template email is the same action as TicketController.SendEmail, which
            // requires EditCandidates. Check it before moving so a user who may move but not email
            // (e.g. the built-in Manager role) cannot email candidates through a bulk move.
            if (model.EmailTemplateId != null && !await jobAuthorizationService.HasResourcePermission(
                    userId, ticketId, JobResourceKind.Ticket, PermissionConstants.EditCandidates))
            {
                results.Add(new BulkActionResultModel { TicketId = ticketId, Succeeded = false, Error = "Not authorized to email this candidate." });
                continue;
            }

            try
            {
                await MoveStage(ticketId, new MoveTicketStageModel
                {
                    StageId = model.ToStageId,
                    OutcomeReasonId = model.OutcomeReasonId,
                });
            }
            catch (Exception ex)
            {
                results.Add(new BulkActionResultModel { TicketId = ticketId, Succeeded = false, Error = ex.Message });
                continue;
            }

            if (model.EmailTemplateId == null)
            {
                results.Add(new BulkActionResultModel { TicketId = ticketId, Succeeded = true });
                continue;
            }

            try
            {
                await ticketEmailService.Send(ticketId, new SendTicketEmailModel { EmailTemplateId = model.EmailTemplateId });
                results.Add(new BulkActionResultModel { TicketId = ticketId, Succeeded = true });
            }
            catch (Exception ex)
            {
                // The stage move already committed (Decision 3) — reported as a distinct partial
                // failure, not silently swallowed, so the caller knows the candidate was NOT
                // notified even though the move succeeded.
                results.Add(new BulkActionResultModel { TicketId = ticketId, Succeeded = false, Error = $"Moved but email failed: {ex.Message}" });
            }
        }

        return new ListItemsModel<BulkActionResultModel> { Items = results };
    }

    /// <summary>
    /// Partial upsert into the jsonb map, preserving the semantics the old EAV table had: values
    /// NOT present in the payload are left untouched, so a client only has to send the fields it
    /// actually changed; and a null/empty value *clears* the entry rather than removing the key,
    /// so IsRequired custom fields stay discoverable on the ticket even when unset.
    ///
    /// The dictionary is replaced rather than mutated in place: EF change tracking on a
    /// converted jsonb column compares snapshots, and mutating the existing instance is the
    /// classic way to have an edit silently not persist.
    /// </summary>
    private static void ApplyCustomFieldValues(TenantDataContext.Entity.Ticket entity, Dictionary<Guid, string?> values)
    {
        if (values.Count == 0)
            return;

        var merged = new Dictionary<Guid, string?>(entity.CustomFieldValues);
        foreach (var (fieldId, value) in values)
            merged[fieldId] = string.IsNullOrEmpty(value) ? null : value;

        entity.CustomFieldValues = merged;
    }

}
