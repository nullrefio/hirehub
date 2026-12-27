using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Utilities;

namespace Nullref.HireHub.Services.Core.Features.RecordKeeping.Services;

public interface IRetentionPurgeService
{
    /// <summary>One tenant's retention sweep (TIER0-CHUNK21-SPEC.md §0 Decisions 9/12/13, §9).
    /// No-ops immediately if Company.RetentionPurgeEnabled is false (checked here, not the
    /// caller — same "the flag lives in the service" shape TIER0-CHUNK18-SPEC.md §0 Decision 16
    /// established for Company.SlaAlertingEnabled/StaleCandidateAlertService.SendDigests).
    /// Otherwise: loads the current RetentionPolicy for TicketApplicationRecord (no-ops if none
    /// exists — never guesses a duration); finds every tombstoned Ticket (.IgnoreQueryFilters())
    /// whose retention anchor (Max(CreatedTimestamp, its latest terminal-kind
    /// TicketStageTransition's OccurredAt) — Decision 12) is at or before now minus
    /// DurationDays; for each, re-checks LegalHold (LegalHoldChecks.IsHeld, Decision 9)
    /// immediately before acting — if held, logs a Denied refusal and moves on (every run, for
    /// as long as the hold stays open — Decision 9's "more audit trail is the point" reasoning);
    /// if not held, physically removes the Ticket and every real child row anywhere underneath
    /// it (Offer/TicketEmail/TicketStageTransition/AutomationRun/InterviewPanel/
    /// InterviewSlotOffer and everything scoped under those two — see the class doc comment
    /// below for why this is explicit, not cascade), inside one per-ticket transaction, then
    /// logs a Success Delete entry. One ticket's failure is caught and logged without stopping
    /// the rest of the tenant's sweep and without leaking any of its own partial work into the
    /// next ticket's attempt (PROGRESS.md "Chunk 21 Session 4b" — see the class doc comment)
    /// — the same partial-failure principle AutomationPollingBackgroundService.PollOnce already
    /// applies one level up.</summary>
    Task PurgeEligibleTickets();

    /// <summary>Chunk 57a guardrail 8: the retired-client-contact sweep for one tenant. Same gates as <see cref="PurgeEligibleTickets"/> (Company.RetentionPurgeEnabled, and the current TicketApplicationRecord
    /// policy's DurationDays, never a made-up default; no new record class). A contact is eligible when it is retired (IsActive false) and its retirement time (RetiredAt, else ModifiedTimestamp for a row retired before
    /// that column existed) is at or before now minus DurationDays. An active contact is never touched. A contact whose submittals sit on a held ticket or job is skipped with a Denied audit entry, every run
    /// while the hold is open. Otherwise, in one transaction: each submittal's ClientContactId is set to null (the submittal stays), each hotlist item that listed the contact is removed (its exactly-one-target check
    /// forbids a null) and those lists renumbered, then the contact is deleted and a Success Delete entry logged. One contact's failure is logged and does not stop the sweep.</summary>
    Task PurgeRetiredClientContacts();
}

/// <summary>
/// TIER0-CHUNK21-SPEC.md §9 — the one place in this whole codebase that ever physically,
/// permanently removes a row from the database as a matter of normal, ongoing, automated
/// operation. Every other delete in this system is either append-only/audit-logged
/// (TicketStageTransition/JobEvent/AuditEntry) or, as of this same chunk's Session 2, a
/// soft-delete tombstone (TicketService.Delete). This service is what eventually, and only once
/// a tenant has explicitly opted in (Company.RetentionPurgeEnabled, default false — Decision
/// 14), turns an already-tombstoned Ticket's soft delete into a real one, once its retention
/// window has genuinely expired and no LegalHold protects it.
///
/// [ScopedLifetime], ServiceBase(IServiceConfiguration), plus IAuditService as an explicit
/// sibling-service dependency — the same shape RecordKeepingService/DemographicDataService
/// already use, since every compliance-sensitive write in this codebase is logged
/// (TicketService.Delete, Decision 11, is the other example).
///
/// Background-only: no [CommandMethod]/[QueryMethod] on IRetentionPurgeService — this is never
/// REST-callable, the same shape IStaleCandidateAlertService.SendDigests already has (Decision
/// 16). Called once per tenant per tick by AutomationPollingBackgroundService's third loop
/// (RunRetentionPurgeLoop/PollRetentionPurgeOnce/PollRetentionPurgeForTenant).
///
/// <b>PROGRESS.md "Chunk 21 Session 4" found this service, exactly as spec'd (relying on FK
/// cascade to take Offer/TicketEmail/InterviewPanel/InterviewSlotOffer down with the Ticket), was
/// never actually able to purge a ticket with any real interview/offer/email history. Session 4b
/// fixed the two defects that caused that, both scoped to this service only — the shared
/// TenantContextBase&lt;Guid&gt; base class that causes Defect 1 is a separate, deliberately
/// unfixed, codebase-wide issue (PROGRESS.md "Chunk 16 follow-up", 2026-09-22).</b>
///
/// <b>Defect 1 — every FK in this schema is Restrict at runtime, not what its own Configuration
/// class says.</b> Confirmed by reading the decompiled <c>Nullref.EFCore.Extensions</c> package
/// (version pinned in <c>src/Directory.Packages.props</c>) directly:
/// <c>TenantContextBase&lt;Guid&gt;.OnModelCreating</c> calls
/// <c>modelBuilder.ApplyConfigurationsFromAssembly(...)</c> (which is where every
/// <c>OfferConfiguration</c>/<c>TicketEmailConfiguration</c>/etc.'s own
/// <c>.OnDelete(DeleteBehavior.X)</c> call runs) and THEN, inside its own
/// <c>CreateMappings</c>, does <c>foreach (var fk in entityType.GetForeignKeys()) fk.DeleteBehavior
/// = DeleteBehavior.Restrict;</c> for literally every foreign key on every non-owned entity type
/// in the model — unconditionally, regardless of whether that FK's own Configuration class said
/// Cascade, SetNull, or an already-explicit Restrict. This is a real, live, in-process defect
/// (not merely a migration-SQL curiosity), and it is codebase-wide — this service works around it
/// only for its own one call site, exactly as this session's task described; it does not touch
/// TenantContextBase itself.
///
/// This service's fix: never rely on cascade/SetNull for anything reachable from Ticket. Before
/// removing a Ticket row, every real descendant row anywhere underneath it is queried and removed
/// explicitly, in dependency order (deepest first) — the full list and graph, verified by
/// grepping every <c>HasForeignKey</c>/<c>HasOne</c> call in
/// <c>TenantDataContext/Configuration/*.cs</c> for a transitive path down to <c>Ticket</c> (not
/// assumed from Session 4's own narrower list, which only exercised
/// Offer/TicketEmail/TicketStageTransition):
/// <code>
/// Ticket
/// ├─ Offer                      (leaf)
/// ├─ TicketEmail                (leaf)
/// ├─ Conversation               (Conversation.TicketId is a bare Guid, not an FK, but the thread is
/// │  ├─ Message                  candidate data and goes with the ticket; Message and
/// │  └─ ConversationParticipant  ConversationParticipant are leaves under it, Restrict FKs)
/// ├─ Assignment                 (Chunk 54a: the placement record, one per ticket)
/// │  ├─ AssignmentExtension      (leaf under it, Restrict FK)
/// │  ├─ AssignmentRedeployOutcome (leaf under it, Restrict FK, Chunk 54c)
/// │  └─ AssignmentEvaluation     (leaf under it, Restrict FK, Chunk 67b: the facility's rating and any Do Not Return go with the placement)
/// ├─ Submittal                  (leaf, Chunk 58a: the candidate sent to a client contact; its ClientContact FK is the other way round, so purging the TICKET leaves the contact)
/// ├─ TicketStageTransition      (leaf)
/// ├─ AutomationRun              (leaf — TicketId is nullable, but a real row still blocks)
/// ├─ InterviewPanel
/// │  ├─ InterviewPanelParticipant   (leaf)
/// │  ├─ FeedbackReminder            (leaf, Chunk 50a)
/// │  └─ InterviewKit
/// │     ├─ CustomQuestion            (leaf, but see ScorecardSubmissionAnswer below)
/// │     ├─ InterviewKitFocusAttribute (leaf)
/// │     └─ ScorecardSubmission
/// │        ├─ ScorecardSubmissionAnswer (also FKs to CustomQuestion — Restrict — above)
/// │        └─ ScorecardSubmissionRating
/// └─ InterviewSlotOffer
///    ├─ InterviewSlotOption      (leaf)
///    └─ InterviewPanel (again — InterviewPanel.InterviewSlotOfferId is its own real, if
///       optional, FK to InterviewSlotOffer, also forced Restrict — InterviewPanel rows must be
///       gone before InterviewSlotOffer, not just before Ticket)
/// </code>
/// This is not a rare shape for a terminal (Hired/Rejected) ticket — a ticket that actually went
/// through a real interview loop with scorecards leaves exactly this tree behind, so this is the
/// common case this purge worker needs to handle, not an edge case. Nothing else in the schema
/// references any of these entity types (confirmed by grepping every <c>HasForeignKey</c> in the
/// same folder for a match against each of their names) — this list is closed.
///
/// A second, separate tree, swept by <c>PurgeRetiredClientContacts</c> (Chunk 57a guardrail 8) and never reached from a Ticket: a retired
/// business contact is a PARENT of rows that other things own, so purging it rewrites or removes the pointers, never the owners.
/// <code>
/// ClientContact (only IsActive = false, anchored on RetiredAt, same DurationDays as the ticket policy; an open hold on any ticket/job of its submittals blocks it)
/// ├─ Submittal.ClientContactId   (nullable FK: set to null, the submittal and its ticket stay)
/// └─ HotlistItem                 (removed, the exactly-one-target check forbids a null; the affected hotlist is renumbered)
/// </code>
/// Order there: null the submittals, remove the hotlist items, renumber, then remove the contact, all in one transaction. A future FK onto ClientContact needs its line here too.
///
/// <b>There is no structural guarantee this list stays complete as the schema evolves</b> — a
/// future chunk that adds a new Ticket-scoped (or InterviewPanel/InterviewSlotOffer-scoped) child
/// table needs its own removal added here too, the same way <c>TicketService.Delete</c> itself
/// needed rewriting when this concern first surfaced (Decision 2/3). This is recorded here,
/// deliberately, rather than solved with a generic reflection-based graph walk: this is the one
/// place in the codebase that permanently destroys data, and an explicit, readable, individually
/// reviewable list of queries is judged safer for that than a clever mechanism nobody has to look
/// at again — the same reasoning already used for the two competing designs task's own brief for
/// Defect 2 mentions.
///
/// <b>Defect 2 — one poisoned ticket contaminated every ticket after it in the same sweep.</b>
/// All tickets in one tenant's sweep share a single <c>TenantContext</c> ([ScopedLifetime], one
/// instance per tenant per tick — not one per ticket). When a ticket's delete failed partway
/// through (before this fix, that meant an FK-Restrict violation; after this fix it could still
/// mean any other unexpected failure), its staged-but-uncommitted removals stayed in the
/// ChangeTracker, so the next ticket's own, otherwise-healthy, SaveChangesAsync call was forced to
/// flush that leftover state too and failed for a reason that had nothing to do with it.
///
/// Fixed with the lighter of the two options this session's own task brief offered, not a fresh
/// DbContext/scope per ticket (a materially bigger architectural change than this session's own
/// scope): each ticket's delete now runs inside its own
/// <c>TenantContext.Database.BeginTransactionAsync()</c>, committed on success; on any exception,
/// the transaction is rolled back AND <c>TenantContext.ChangeTracker.Clear()</c> is called before
/// the loop continues. The transaction gives each ticket's multi-table delete a real atomic unit
/// against a real (Postgres) database — matching this interface's own "inside one transaction"
/// doc comment, which was already true in spirit before this fix (a single SaveChangesAsync call
/// is itself one implicit transaction against a relational provider) but is now explicit. The
/// actual fix for the contamination itself is <c>ChangeTracker.Clear()</c>: a rolled-back
/// transaction only undoes what reached the database, not what this ticket's own failed attempt
/// left behind as tracked, staged entity state in this shared context — <c>Clear()</c> detaches
/// all of it, so the next ticket starts from a clean tracker regardless of what state this one's
/// failure left. <c>BeginTransactionAsync()</c> against EF Core's InMemory provider (used by every
/// test in this project) is a documented no-op that only logs a warning — already suppressed
/// tenant-wide in <c>TestBase</c> (<c>ConfigureWarnings(w =&gt;
/// w.Ignore(InMemoryEventId.TransactionIgnoredWarning))</c>), the same "InMemory can't give the
/// real guarantee, but the surrounding logic should still run" reasoning
/// <c>AuditService.Log</c>'s own <c>isRelational</c> check already documents for this exact
/// codebase/provider combination — proven directly by
/// <c>RetentionPurgeServiceTests.PurgeEligibleTickets_OneTicketsUnrecoverableFailure_
/// DoesNotContaminateALaterHealthyTicketInTheSameSweep</c> below, where a genuinely irrecoverable
/// first ticket (an FK-Restrict-blocked child row this fix's own removal list cannot satisfy —
/// see that test's own doc comment for why) still lets a second, healthy ticket purge
/// successfully in the same sweep.
/// </summary>
[ScopedLifetime]
public class RetentionPurgeService(IServiceConfiguration serviceConfiguration, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IRetentionPurgeService
{
    public async Task PurgeEligibleTickets()
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        if (company?.RetentionPurgeEnabled != true) return;

        // Never guess a duration — a tenant that has turned purging on but hasn't yet set a
        // retention policy for TicketApplicationRecord gets zero purge activity, not a made-up
        // default (TIER0-CHUNK21-SPEC.md §0 Decision 11).
        var policy = await TenantContext.RetentionPolicy.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RecordClass == RecordClassConstants.TicketApplicationRecord && x.ValidTo == null);
        if (policy == null) return;

        var cutoff = DateTime.UtcNow.AddDays(-policy.DurationDays);

        // .IgnoreQueryFilters() — the purge worker is one of exactly two call sites in this
        // codebase allowed to see a tombstoned Ticket (Decision 5), since seeing it is the whole
        // point.
        var tombstonedTickets = await TenantContext.Ticket
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.IsDeleted)
            .Select(x => new { x.Id, x.JobId, x.CreatedTimestamp })
            .ToListAsync();

        if (tombstonedTickets.Count == 0) return;

        var ticketIds = tombstonedTickets.Select(x => x.Id).ToList();

        // The three StageKindConstants members each documented "Terminal" on the enum itself
        // (Decision 12) — Active and OnHold are deliberately excluded, OnHold by its own doc
        // comment's explicit "the ticket is not closed." Explicit OR-of-equality, not a
        // Contains(array), matching AnalyticsService's own established idiom for this same kind
        // of "which stage ids count as X" lookup.
        var terminalStageIds = (await TenantContext.PipelineStage
            .AsNoTracking()
            .Where(x => x.Kind == StageKindConstants.Hired
                     || x.Kind == StageKindConstants.Rejected
                     || x.Kind == StageKindConstants.Withdrawn)
            .Select(x => x.Id)
            .ToListAsync())
            .ToHashSet();

        // Real (non-skip) transitions only — a skip row shares the OccurredAt of the real move
        // that caused it and never reflects an actual personnel action of its own (same
        // WasSkipped-exclusion reasoning AnalyticsService/GetComparablePositions already apply).
        var latestTerminalOccurredAtByTicket = (await TenantContext.TicketStageTransition
            .AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId) && !x.WasSkipped)
            .Select(x => new { x.TicketId, x.ToStageId, x.OccurredAt })
            .ToListAsync())
            .Where(x => terminalStageIds.Contains(x.ToStageId))
            .GroupBy(x => x.TicketId)
            .ToDictionary(g => g.Key, g => g.Max(x => x.OccurredAt));

        foreach (var ticket in tombstonedTickets)
        {
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;

            try
            {
                // Decision 12: Max(CreatedTimestamp, latest terminal-kind transition's
                // OccurredAt). A ticket with no terminal transition yet (still active, or on
                // hold, but tombstoned anyway) falls back to CreatedTimestamp alone.
                var anchor = latestTerminalOccurredAtByTicket.TryGetValue(ticket.Id, out var terminalOccurredAt)
                    && terminalOccurredAt > ticket.CreatedTimestamp
                    ? terminalOccurredAt
                    : ticket.CreatedTimestamp;

                if (anchor > cutoff) continue; // not yet eligible

                // Re-check the hold immediately before acting, not once at the top of the sweep
                // — a hold opened between this loop starting and this ticket's own turn must
                // still block it (§1's Known Gaps note on the purge-vs-hold race).
                if (await LegalHoldChecks.IsHeld(TenantContext, ticket.Id, ticket.JobId))
                {
                    await auditService.Log(AuditSubjectTypeConstants.Ticket, ticket.Id, AuditActionConstants.Delete,
                        DataClassConstants.Recruiting, PurposeCodeConstants.SystemAutomation, AuditResultConstants.Denied);
                    continue;
                }

                // Defect 2 fix (class doc comment above, PROGRESS.md "Chunk 21 Session 4b"): this
                // ticket's whole delete gets its own transaction boundary, isolated from the rest
                // of this tenant's sweep even though every ticket shares one TenantContext.
                transaction = await TenantContext.Database.BeginTransactionAsync();

                // Defect 1 fix (class doc comment above): every FK onto Ticket, and onto
                // InterviewPanel/InterviewSlotOffer/InterviewKit/ScorecardSubmission/
                // CustomQuestion underneath it, is forced to Restrict at runtime regardless of
                // what its own Configuration class says — so nothing here is removed by relying
                // on cascade or SetNull. Every real descendant row is queried and removed
                // explicitly, leaves first, so that by the time each principal is itself removed
                // every row that still pointed at it is already gone (or, under the EF Core
                // InMemory provider this project's own tests run against, already tracked as
                // Deleted — the provider-specific detail RetentionPurgeServiceTests' own Model_...
                // test below documents).
                var panels = await TenantContext.InterviewPanel
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                var panelIds = panels.Select(x => x.Id).ToList();

                var slotOffers = await TenantContext.InterviewSlotOffer
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                var slotOfferIds = slotOffers.Select(x => x.Id).ToList();

                var kits = await TenantContext.InterviewKit
                    .Where(x => panelIds.Contains(x.InterviewPanelId))
                    .ToListAsync();
                var kitIds = kits.Select(x => x.Id).ToList();

                var submissions = await TenantContext.ScorecardSubmission
                    .Where(x => kitIds.Contains(x.InterviewKitId))
                    .ToListAsync();
                var submissionIds = submissions.Select(x => x.Id).ToList();

                var submissionAnswers = await TenantContext.ScorecardSubmissionAnswer
                    .Where(x => submissionIds.Contains(x.ScorecardSubmissionId))
                    .ToListAsync();
                var submissionRatings = await TenantContext.ScorecardSubmissionRating
                    .Where(x => submissionIds.Contains(x.ScorecardSubmissionId))
                    .ToListAsync();
                var customQuestions = await TenantContext.CustomQuestion
                    .Where(x => kitIds.Contains(x.InterviewKitId))
                    .ToListAsync();
                var kitFocusAttributes = await TenantContext.InterviewKitFocusAttribute
                    .Where(x => kitIds.Contains(x.InterviewKitId))
                    .ToListAsync();
                var panelParticipants = await TenantContext.InterviewPanelParticipant
                    .Where(x => panelIds.Contains(x.InterviewPanelId))
                    .ToListAsync();
                var feedbackReminders = await TenantContext.FeedbackReminder
                    .Where(x => panelIds.Contains(x.InterviewPanelId))
                    .ToListAsync();
                var slotOptions = await TenantContext.InterviewSlotOption
                    .Where(x => slotOfferIds.Contains(x.InterviewSlotOfferId))
                    .ToListAsync();
                var offers = await TenantContext.Offer
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                var ticketEmails = await TenantContext.TicketEmail
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                // Messaging: Conversation.TicketId is a bare Guid (no FK), so nothing blocks the ticket's
                // delete, but the recruiter <-> candidate thread about it is candidate data that must go
                // with it. Messages and participants FK to the conversation (Restrict), so they go first.
                var conversations = await TenantContext.Conversation
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                var conversationIds = conversations.Select(x => x.Id).ToList();
                var messages = await TenantContext.Message
                    .Where(x => conversationIds.Contains(x.ConversationId))
                    .ToListAsync();
                var conversationParticipants = await TenantContext.ConversationParticipant
                    .Where(x => conversationIds.Contains(x.ConversationId))
                    .ToListAsync();
                var automationRuns = await TenantContext.AutomationRun
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                var transitionsToRemove = await TenantContext.TicketStageTransition
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                // Chunk 54a: the ticket's assignment and its extension history. Extensions FK to the assignment (Restrict), so they go first.
                var assignments = await TenantContext.Assignment
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();
                var assignmentIds = assignments.Select(x => x.Id).ToList();
                var assignmentExtensions = await TenantContext.AssignmentExtension
                    .Where(x => assignmentIds.Contains(x.AssignmentId))
                    .ToListAsync();
                // Chunk 54c: the redeployment outcomes logged against that assignment (the same Restrict FK).
                var assignmentRedeployOutcomes = await TenantContext.AssignmentRedeployOutcome
                    .Where(x => assignmentIds.Contains(x.AssignmentId))
                    .ToListAsync();
                // Chunk 67b: the facility evaluations (and any Do Not Return) of that assignment (the same Restrict FK). The 67b-2 e-mail tokens are removed here too once that sub-chunk adds its purpose.
                var assignmentEvaluations = await TenantContext.AssignmentEvaluation
                    .Where(x => assignmentIds.Contains(x.AssignmentId))
                    .ToListAsync();
                // Chunk 58a: the ticket's submittals (a Restrict FK to the ticket). The client contact they point at is a business contact and stays.
                var submittals = await TenantContext.Submittal
                    .Where(x => x.TicketId == ticket.Id)
                    .ToListAsync();

                // Leaves first — order is load-bearing (class doc comment's dependency tree).
                TenantContext.ScorecardSubmissionAnswer.RemoveRange(submissionAnswers);
                TenantContext.ScorecardSubmissionRating.RemoveRange(submissionRatings);
                TenantContext.CustomQuestion.RemoveRange(customQuestions);
                TenantContext.InterviewKitFocusAttribute.RemoveRange(kitFocusAttributes);
                TenantContext.ScorecardSubmission.RemoveRange(submissions);
                TenantContext.InterviewPanelParticipant.RemoveRange(panelParticipants);
                TenantContext.FeedbackReminder.RemoveRange(feedbackReminders);
                TenantContext.InterviewKit.RemoveRange(kits);
                // InterviewPanel before InterviewSlotOffer — InterviewPanel.InterviewSlotOfferId
                // is its own real (if optional) FK to InterviewSlotOffer, also forced Restrict.
                TenantContext.InterviewPanel.RemoveRange(panels);
                TenantContext.InterviewSlotOption.RemoveRange(slotOptions);
                TenantContext.InterviewSlotOffer.RemoveRange(slotOffers);
                TenantContext.Offer.RemoveRange(offers);
                TenantContext.TicketEmail.RemoveRange(ticketEmails);
                TenantContext.Message.RemoveRange(messages);
                TenantContext.ConversationParticipant.RemoveRange(conversationParticipants);
                TenantContext.Conversation.RemoveRange(conversations);
                TenantContext.AutomationRun.RemoveRange(automationRuns);
                TenantContext.AssignmentExtension.RemoveRange(assignmentExtensions);
                TenantContext.AssignmentRedeployOutcome.RemoveRange(assignmentRedeployOutcomes);
                TenantContext.AssignmentEvaluation.RemoveRange(assignmentEvaluations);
                TenantContext.Assignment.RemoveRange(assignments);
                TenantContext.Submittal.RemoveRange(submittals);
                TenantContext.TicketStageTransition.RemoveRange(transitionsToRemove);

                var trackedTicket = await TenantContext.Ticket
                    .IgnoreQueryFilters()
                    .FirstAsync(x => x.Id == ticket.Id);
                TenantContext.Ticket.Remove(trackedTicket);

                await TenantContext.SaveChangesAsync();
                await transaction.CommitAsync();

                await auditService.Log(AuditSubjectTypeConstants.Ticket, ticket.Id, AuditActionConstants.Delete,
                    DataClassConstants.Recruiting, PurposeCodeConstants.SystemAutomation);
            }
            catch (Exception ex)
            {
                if (transaction != null)
                {
                    try
                    {
                        await transaction.RollbackAsync();
                    }
                    catch
                    {
                        // Best-effort — whatever broke this ticket's transaction in the first
                        // place may also make rolling it back itself fail (e.g. the connection is
                        // already gone). ChangeTracker.Clear() below is what actually matters for
                        // the next ticket, regardless of whether this rollback itself succeeded.
                    }
                }

                // Defect 2 fix (class doc comment above): a rolled-back transaction only undoes
                // what reached the database. It does nothing about entities this ticket's own
                // failed attempt left behind as tracked, staged state in this shared TenantContext
                // (marked Deleted mid-cascade, or staged before a synchronous exception ever let
                // SaveChangesAsync run at all) — Clear() detaches all of it, so the NEXT ticket in
                // this same sweep starts from a clean tracker instead of being forced to flush
                // this one's leftover state too.
                TenantContext.ChangeTracker.Clear();

                // One ticket's failure must never stop the rest of this tenant's sweep — the
                // same partial-failure principle AutomationPollingBackgroundService.PollOnce
                // already applies one level up (one tenant's failure never stops the rest of a
                // tick). Logged via the DI-supplied LoggerFactory (inherited from
                // ServiceBase/LoggerContainer) since this is the first Services.Core service to
                // need per-item partial-failure logging of its own.
                LoggerFactory.CreateLogger<RetentionPurgeService>().LogError(
                    ex,
                    "RetentionPurgeService.PurgeEligibleTickets: unexpected failure purging ticket {TicketId}; continuing with the rest of this tenant's sweep.",
                    ticket.Id);
            }
            finally
            {
                if (transaction != null)
                {
                    await transaction.DisposeAsync();
                }
            }
        }
    }

    public async Task PurgeRetiredClientContacts()
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        if (company?.RetentionPurgeEnabled != true) return;

        var policy = await TenantContext.RetentionPolicy.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RecordClass == RecordClassConstants.TicketApplicationRecord && x.ValidTo == null);
        if (policy == null) return;

        var cutoff = DateTime.UtcNow.AddDays(-policy.DurationDays);

        var eligibleIds = await TenantContext.ClientContact.AsNoTracking()
            .Where(x => !x.IsActive && (x.RetiredAt ?? x.ModifiedTimestamp) <= cutoff)
            .Select(x => x.Id)
            .ToListAsync();

        foreach (var contactId in eligibleIds)
        {
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;

            try
            {
                // Re-checked per contact, immediately before acting, like the ticket sweep.
                if (await LegalHoldChecks.IsClientContactHeld(TenantContext, contactId))
                {
                    await auditService.Log(AuditSubjectTypeConstants.ClientContact, contactId, AuditActionConstants.Delete,
                        DataClassConstants.Recruiting, PurposeCodeConstants.SystemAutomation, AuditResultConstants.Denied);
                    continue;
                }

                transaction = await TenantContext.Database.BeginTransactionAsync();

                // Reloaded as tracked, and re-checked: the contact may have been reactivated since the list above was read.
                var contact = await TenantContext.ClientContact.FirstOrDefaultAsync(x => x.Id == contactId && !x.IsActive);
                if (contact == null) continue;

                // Every FK is Restrict at runtime (see Defect 1 above), so the pointers are cleared explicitly.
                var submittals = await TenantContext.Submittal
                    .Where(x => x.ClientContactId == contactId)
                    .ToListAsync();
                foreach (var submittal in submittals)
                {
                    submittal.ClientContactId = null;
                    submittal.ClientContact = null;
                }

                var hotlistItems = await TenantContext.HotlistItem
                    .Where(x => x.ClientContactId == contactId)
                    .ToListAsync();
                var hotlistIds = hotlistItems.Select(x => x.HotlistId).Distinct().ToList();
                TenantContext.HotlistItem.RemoveRange(hotlistItems);

                TenantContext.ClientContact.Remove(contact);
                await TenantContext.SaveChangesAsync();

                // A hotlist's positions are gap-free (HotlistItem.Ordinal): close the holes the removal left.
                foreach (var hotlistId in hotlistIds)
                {
                    var remaining = await TenantContext.HotlistItem
                        .Where(x => x.HotlistId == hotlistId)
                        .OrderBy(x => x.Ordinal).ThenBy(x => x.Id)
                        .ToListAsync();
                    for (var i = 0; i < remaining.Count; i++)
                    {
                        if (remaining[i].Ordinal != i + 1) remaining[i].Ordinal = i + 1;
                    }
                }
                await TenantContext.SaveChangesAsync();
                await transaction.CommitAsync();

                await auditService.Log(AuditSubjectTypeConstants.ClientContact, contactId, AuditActionConstants.Delete,
                    DataClassConstants.Recruiting, PurposeCodeConstants.SystemAutomation);
            }
            catch (Exception ex)
            {
                if (transaction != null)
                {
                    try
                    {
                        await transaction.RollbackAsync();
                    }
                    catch
                    {
                        // Best-effort, as in the ticket sweep: ChangeTracker.Clear() below is what protects the next contact.
                    }
                }

                TenantContext.ChangeTracker.Clear();

                LoggerFactory.CreateLogger<RetentionPurgeService>().LogError(
                    ex,
                    "RetentionPurgeService.PurgeRetiredClientContacts: unexpected failure purging client contact {ClientContactId}; continuing with the rest of this tenant's sweep.",
                    contactId);
            }
            finally
            {
                if (transaction != null)
                {
                    await transaction.DisposeAsync();
                }
            }
        }
    }
}
