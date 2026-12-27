import { CdkDragDrop, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { DOCUMENT } from '@angular/common';
import { Component, ElementRef, HostListener, computed, inject, signal } from '@angular/core';
import { PipelineGridComponent, PipelineGridFilters } from './pipeline-grid/pipeline-grid';
import { chipFor } from './pipeline-grid/grid-columns';
import { GridOption } from '../../shared/components/data-grid/data-grid.model';
import { TicketGridRowModel } from '../../api/models/ticket-grid-row-model';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, forkJoin, Observable, of, switchMap } from 'rxjs';
import { CardMenuComponent } from '../../shared/components/kanban-card/card-menu';
import { CardMenuRequest, KanbanCardTicket } from '../../shared/components/kanban-card/kanban-card';
import { KanbanColumnComponent } from '../../shared/components/kanban-column/kanban-column';
import { OutcomeReasonPromptComponent } from '../../shared/components/outcome-reason-prompt/outcome-reason-prompt';
import { describeMissingCredentials } from '../../shared/components/kanban-card/card-pills';
import { ToastService } from '../../shared/notifications/toast.service';
import { ConfirmService } from '../../shared/services/confirm.service';
import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';
import {
  cardColour,
  ColourContext,
  COLOUR_MODE_LABELS,
  COLOUR_MODES,
  isColourMode,
  legendItems,
  PILL_ID_BY_CONSTANT,
} from '../../shared/components/kanban-card/card-colour';
import { BoardColourSettings } from '../../shared/models/board-colour';
import { SavedView } from '../../shared/models/saved-view';
import { BoardCardSignals } from '../../shared/models/board-signals';
import { BulkActionResult } from '../../shared/models/bulk-action';
import { EmailTemplate } from '../../shared/models/email-template';
import { Pipeline, PipelineStage, StageMilestone } from '../../shared/models/pipeline';
import { SubmitToClientDialogComponent } from '../submittals/submit-to-client-dialog';
import { SubmittalDetailsModel } from '../../api/models/submittal-details-model';
import { BulkMoveStagePayload, Ticket } from '../../shared/models/ticket';
import { EmailTemplateService } from '../../shared/services/email-template.service';
import { SavedViewService } from '../../shared/services/saved-view.service';
import { CandidateService } from '../candidates/candidate.service';
import { PipelineService } from '../../shared/services/pipeline.service';
import { TicketLookupService } from '../../shared/services/ticket-lookup.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { assignAvatarColors, UNASSIGNED_FILTER_ID, userInitials } from '../../shared/utils/user-avatar';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { WorkflowModel } from '../../api/models/workflow-model';
import { WorkflowDialogComponent } from './workflow-dialog/workflow-dialog';
import { BlockDialogComponent } from './block-dialog/block-dialog';
import { AssignDialogComponent } from './assign-dialog/assign-dialog';
import { NoteDialogComponent } from './note-dialog/note-dialog';
import { ShortcutsDialogComponent } from './shortcuts-dialog/shortcuts-dialog';
import {
  BoardGroupBy,
  BoardLane,
  buildLanes,
  GROUP_BY_OPTIONS,
  isGroupBy,
  readCollapsedLanes,
  readStoredGroupBy,
  splitByStage,
  writeCollapsedLanes,
  writeStoredGroupBy,
} from './board-lanes';
import {
  BUILT_IN_CHIPS,
  builtInFilter,
  matchesBuiltInChip,
  QuickFilter,
  quickFilterBuiltIn,
  quickFilterViewId,
  splitViewChips,
  viewFilter,
  BuiltInChipId,
} from './board-quick-filters';
import { isDialogOpen, isInteractiveTarget, isTypingTarget, NavCell, navigate, shortcutFor, ShortcutAction } from './board-shortcuts';
import { CardColourLegendComponent } from '../../shared/components/card-colour-legend/card-colour-legend';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { ButtonComponent } from '../../shared/components/button/button';
import { AddToHotlistDialogComponent } from '../hotlists/add-to-hotlist-dialog';
import { CompareDialogComponent } from './compare-dialog/compare-dialog';
import { compareCheck } from './compare-dialog/compare-view';
import { SetupCardComponent } from '../setup/setup-card/setup-card';
import { TicketDetailComponent } from './ticket-detail/ticket-detail';
import { TicketService } from './ticket.service';
import { HintComponent } from '../../shared/components/hint/hint';
import { ScopeBannerComponent } from '../../shared/components/scope-banner/scope-banner';
import { NO_CLIENT_SCOPE, describeClientScope, isClientScopeActive, readClientScope } from '../../shared/utils/client-scope';
import { ScheduleRequest, readScheduleRequest } from '../../shared/utils/schedule-request';
import { usePageTour } from '../../shared/tours';
import { BOARD_TOUR } from './board.tour';
import { LookupOption } from '../../shared/services/ticket-lookup.service';
import { AuthService } from '../../core/auth/auth.service';
import { Permission } from '../../core/auth/auth.models';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/** The id used for the "Unmapped" drop list. Not a real stage id, so nothing can be dropped
 * into it — see onTicketDropped. */
const UNMAPPED_COLUMN_ID = 'unmapped';

/** Inside a swimlane every stage has one column per lane, so a lane's drop-list ids are `<lane id>--<stage id>`. The stage is what follows the
 * separator; a plain (no lanes) id is the stage id itself. */
const LANE_LIST_SEPARATOR = '--';

/** A non-breaking space, spelled out so the source carries no invisible character. */
const NBSP = String.fromCharCode(160);

/** The stage a drop list stands for, whether or not it sits in a swimlane. */
export function stageIdFromListId(listId: string): string {
  const at = listId.indexOf(LANE_LIST_SEPARATOR);
  return at >= 0 ? listId.slice(at + LANE_LIST_SEPARATOR.length) : listId;
}

/** A swimlane as the template draws it (Chunk 52e). */
export interface LaneView extends BoardLane {
  /** DOM id prefix, unique per lane. */
  domId: string;
  collapsed: boolean;
  count: number;
  columns: { stage: PipelineStage; tickets: KanbanCardTicket[]; listId: string }[];
  /** Tickets on a stage this board has no column for, shown in an Unmapped column of the lane (never hidden). */
  unmapped: KanbanCardTicket[];
  unmappedListId: string;
}

/** Card density, stored per viewer (Chunk 52b). */
export type BoardDensity = 'compact' | 'detailed';
const DENSITY_STORAGE_KEY = 'hirehub.board.density';

function readStoredDensity(): BoardDensity {
  try {
    return localStorage.getItem(DENSITY_STORAGE_KEY) === 'compact' ? 'compact' : 'detailed';
  } catch {
    return 'detailed'; // storage blocked or unavailable (private window, cleared site data)
  }
}

/** The viewer's own choice of what the card colour means (Chunk 52d), stored per viewer like the density; absent = the company default. */
const COLOUR_MODE_STORAGE_KEY = 'hirehub.board.colour-mode';

function readStoredColourMode(): BoardCardColorModeConstants | null {
  try {
    const stored = localStorage.getItem(COLOUR_MODE_STORAGE_KEY);
    return isColourMode(stored) ? stored : null;
  } catch {
    return null; // storage blocked or unavailable
  }
}

/** Chunk 59a: Board or Grid on the same view, remembered per viewer. `?view=grid` (or `board`) in the address wins, so a link can open either. */
export type BoardViewMode = 'board' | 'grid';
const VIEW_MODE_STORAGE_KEY = 'hirehub.board.view-mode';

function readStoredViewMode(fromLink: string | null | undefined): BoardViewMode {
  if (fromLink === 'grid' || fromLink === 'board') return fromLink;
  try {
    return localStorage.getItem(VIEW_MODE_STORAGE_KEY) === 'grid' ? 'grid' : 'board';
  } catch {
    return 'board'; // storage blocked or unavailable
  }
}

/** What the board uses when the settings call fails (or has not returned): the Chunk 52b behaviour, exactly. */
const DEFAULT_COLOUR_SETTINGS: BoardColourSettings = {
  colorMode: BoardCardColorModeConstants.StageTime,
  pills: null,
  rules: [],
};

/** How many assignee avatars the board's filter row shows before collapsing the rest to "+N". */
const MAX_VISIBLE_ASSIGNEES = 8;

/** TicketService.BulkActionMaxItems (backend constant, confirmed directly against
 * TicketService.cs) — pre-empted client-side here the same way job-scorecard.ts pre-empts its
 * own category/attribute caps, rather than only ever letting the server's 400 surface
 * (TIER0-CHUNK14-SPEC.md §0 Decision 6, Chunk 14 Part B). */
const BULK_ACTION_MAX_ITEMS = 200;

/** A drag-and-drop move waiting on the outcome-reason prompt before it is actually performed
 * (see onTicketDropped / confirmPendingStageMove). */
interface PendingStageMove {
  ticket: KanbanCardTicket;
  targetStageId: string;
  stageKind: StageKindConstants.Rejected | StageKindConstants.Withdrawn;
}

/** The bulk-select equivalent of PendingStageMove above — held while the outcome-reason prompt
 * is open for a bulk move targeting a Rejected/Withdrawn stage (Chunk 14 Part B). Unlike the
 * single-card case, the bulk move's target stage/email template are already chosen (from the
 * bulk action bar's own pickers) before this is set — only the outcome reason is still pending. */
interface PendingBulkStageMove {
  stageKind: StageKindConstants.Rejected | StageKindConstants.Withdrawn;
}

@Component({
  selector: 'app-board',
  standalone: true,
  imports: [PageHelpComponent, ScopeBannerComponent, 
    HintComponent,
    SetupCardComponent,
    KanbanColumnComponent,
    TicketDetailComponent,
    OutcomeReasonPromptComponent,
    SubmitToClientDialogComponent,
    ButtonComponent,
    AddToHotlistDialogComponent,
    CompareDialogComponent,
    SkeletonComponent,
    WorkflowDialogComponent,
    CardColourLegendComponent,
    CardMenuComponent,
    BlockDialogComponent,
    AssignDialogComponent,
    NoteDialogComponent,
    ShortcutsDialogComponent,
    CdkDropListGroup,
    PipelineGridComponent,
  ],
  templateUrl: './board.html',
  styleUrl: './board.scss',
})
export class BoardComponent {
  private readonly rawTickets = signal<Ticket[]>([]);
  /** All of the tenant's pipelines (not just the default) — the source for both the pipeline
   * tabs and this.stages below. */
  readonly pipelines = signal<Pipeline[]>([]);
  /** Which pipeline's columns the board currently shows. Set once pipelines resolve (defaults
   * to the tenant's IsDefault pipeline, or the first one if somehow none is marked default —
   * same fallback the old PipelineService.defaultStages() used to apply, before it was removed). Undefined only before the
   * first load resolves. */
  readonly selectedPipelineId = signal<string | undefined>(undefined);
  /** Columns for the currently-selected pipeline (not always the default one anymore — see
   * selectedPipelineId). */
  readonly stages = computed<PipelineStage[]>(() => {
    const pipeline = this.pipelines().find((p) => p.id === this.selectedPipelineId());
    return [...(pipeline?.stages ?? [])].sort((a, b) => a.ordinal - b.ordinal);
  });
  /** Assignees currently toggled on in the avatar filter. Empty = no assignee filter (every
   * ticket shows, including unassigned ones); otherwise the board shows the union of the toggled
   * users' tickets. */
  readonly selectedAssigneeIds = signal<ReadonlySet<string>>(new Set());
  readonly searchTerm = signal('');
  /** Chunk 22: client-side filter narrowing the board to Ticket.integrityFlagged tickets only --
   * folded into filteredTickets alongside searchTerm below, the same existing in-memory-filter
   * pattern (see that computed's own comment for why this stays client-side rather than wiring
   * TicketListQueryModel.integrityFlagged into a second, parallel server-filtered fetch). */
  readonly showFlaggedOnly = signal(false);
  /** Chunk 52c: client-side filter narrowing the board to cards marked blocked. Like the flagged filter it is folded into
   * filteredTickets, and (like every filter) it never changes a column's limit count. */
  readonly showBlockedOnly = signal(false);
  /** Chunk 52c: the open card menu (button or right-click), rendered here at viewport coordinates. */
  readonly cardMenu = signal<CardMenuRequest | null>(null);
  /** Chunk 52c: the card the "Mark as blocked" dialog is open for. */
  readonly blockDialogTicket = signal<KanbanCardTicket | null>(null);
  readonly blockSaving = signal(false);

  // --- Chunk 52e: quick-filter chips, swimlanes, keyboard triage ---
  /** The viewer's own and the company-shared board views (GET /saved-views), for the chips. Empty when that call failed. */
  readonly savedViews = signal<SavedView[]>([]);
  /** The quick filter that is on: All, one saved view (the server narrows the board and its signals) or one built-in chip (in the browser). */
  readonly quickFilter = signal<QuickFilter>('all');
  /** The signed-in user's id, for My tickets, "I" and the own-views-first chip order. */
  readonly currentUserId = computed(() => this.auth.currentUser()?.userId ?? null);
  readonly activeViewId = computed(() => quickFilterViewId(this.quickFilter()));
  private readonly activeBuiltIn = computed(() => quickFilterBuiltIn(this.quickFilter()));
  readonly builtInChips = BUILT_IN_CHIPS;
  /** The saved views that are chips (the first six) and the rest, which sit under "More". */
  readonly viewChips = computed(() => splitViewChips(this.savedViews(), this.currentUserId()));
  readonly moreOpen = signal(false);
  /** The "More" view that is on, so the button can say so. */
  readonly activeMoreView = computed(() => this.viewChips().more.find((v) => v.id === this.activeViewId()) ?? null);
  /** True while a chip's saved view is being loaded. */
  readonly viewLoading = signal(false);
  private viewRequest = 0;
  /** Group by, remembered per viewer. */
  readonly groupBy = signal<BoardGroupBy>(readStoredGroupBy());
  readonly groupByOptions = GROUP_BY_OPTIONS;
  /** Keys of the collapsed lanes, remembered per viewer. */
  readonly collapsedLanes = signal<ReadonlySet<string>>(readCollapsedLanes());
  /** The card keyboard triage is on. Follows real focus too (see onBoardFocusIn), so J and K carry on from a card you clicked or tabbed to. */
  readonly focusedTicketId = signal<string | null>(null);
  /** What a screen reader hears after a shortcut (an aria-live region). */
  readonly announcement = signal('');
  private announceToggle = false;
  readonly assignDialogTicket = signal<KanbanCardTicket | null>(null);
  readonly assignSaving = signal(false);
  readonly noteDialogTicket = signal<KanbanCardTicket | null>(null);
  readonly noteSaving = signal(false);
  readonly shortcutsOpen = signal(false);
  readonly selectedTicket = signal<KanbanCardTicket | null>(null);
  /** "Explain workflow" dialog visibility (read-only graph of the selected pipeline). */
  readonly workflowOpen = signal(false);
  /** Loaded workflow per pipeline id (PipelineService caches the HTTP call too). Only used to
   * gate drop targets: a pipeline whose workflow has not loaded (or failed to) never blocks a
   * move, and the server stays the authority. */
  private readonly workflows = signal<ReadonlyMap<string, WorkflowModel>>(new Map());
  readonly loadFailed = signal(false);
  /** Chunk 52b: card signals by ticket id (GET /tickets/board/signals). Empty when that call
   * failed -- the board then renders without them, and only a console note says why. */
  private readonly signalsByTicketId = signal<ReadonlyMap<string, BoardCardSignals>>(new Map());
  /** Compact / Detailed cards, remembered per viewer in localStorage. */
  readonly density = signal<BoardDensity>(readStoredDensity());
  /** Chunk 52d: the company's colour mode, pill layout and colour rules (GET /board/color-settings). The defaults when that call failed. */
  readonly colourSettings = signal<BoardColourSettings>(DEFAULT_COLOUR_SETTINGS);
  /** The viewer's own colour mode, when they picked one other than the company default (localStorage). */
  readonly colourOverride = signal<BoardCardColorModeConstants | null>(readStoredColourMode());
  /** What the card colour means right now: the viewer's choice, else the company's. */
  readonly colourMode = computed(() => this.colourOverride() ?? this.colourSettings().colorMode);
  readonly colourModeLabels = COLOUR_MODE_LABELS;
  /** True until the first board load (lookups + pipelines + tickets) settles, success or failure. */
  readonly loading = signal(true);
  /** Placeholder column/card counts for the loading skeleton. */
  protected readonly skeletonColumns: number[][] = [[0, 1, 2], [0, 1], [0, 1, 2], [0]];

  // --- SLA digest deep link (TIER0-CHUNK18-SPEC.md) -- /tickets/:ticketId lands here (same
  // component as plain /board) and auto-opens that ticket once the board's own tickets have
  // loaded. openedViaDeepLink is true only for that one auto-opened panel, so
  // TicketDetailComponent knows to scroll itself to "Stage history" -- never for a normal
  // card-click open. ---
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router, { optional: true });
  /** Chunk 57b: "only this client / facility", from a link on the client page. */
  readonly scope = signal(readClientScope((name) => this.route.snapshot.queryParamMap?.get(name) ?? null));
  readonly scopeActive = computed(() => isClientScopeActive(this.scope()));
  readonly scopeLabel = computed(() => describeClientScope(this.scope()));
  private readonly deepLinkTicketId: string | null = this.route.snapshot.paramMap.get('ticketId');
  /** Chunk 59a: the same tickets as lanes of cards (Board) or as rows of a table (Grid). */
  readonly viewMode = signal<BoardViewMode>(readStoredViewMode(this.route.snapshot.queryParamMap?.get('view')));
  /** Bumped after anything that changes tickets, so the grid reloads its page. */
  readonly gridRefresh = signal(0);
  /** The search words the grid sends to the server: the box, a moment after the viewer stops typing. */
  readonly gridSearch = signal('');
  private gridSearchTimer: ReturnType<typeof setTimeout> | null = null;
  /** True until the first load() resolution has had a chance to act on deepLinkTicketId. Guards
   * against a later reload (e.g. performBulkMove's this.load() refresh) re-triggering the
   * auto-open and fighting a user who has since closed the panel or opened a different ticket. */
  private deepLinkPending = true;
  readonly openedViaDeepLink = signal(false);
  /** Chunk 61: `?schedule=panel|offer&date=YYYY-MM-DD` on a /tickets/:id link (a candidate dropped on a Calendar day) opens that ticket with its scheduling form open and the day filled in. Used once, for the deep-linked open. */
  readonly scheduleRequest = signal<ScheduleRequest | null>(readScheduleRequest((name) => this.route.snapshot.queryParamMap?.get(name) ?? null));

  /** Set when a drop targets a Rejected/Withdrawn stage: the move is held here, and the card
   * stays put, until the outcome-reason prompt is confirmed or cancelled. */
  readonly pendingStageMove = signal<PendingStageMove | null>(null);

  /** Chunk 58a: set when a drop targets a Submitted-to-client stage (after any credentials confirm): the card stays put until the "Submit to client" dialog says who it goes to. */
  readonly pendingSubmittal = signal<{ ticket: KanbanCardTicket; targetStageId: string } | null>(null);

  readonly unmappedColumnId = UNMAPPED_COLUMN_ID;
  readonly bulkActionMaxItems = BULK_ACTION_MAX_ITEMS;

  // --- Bulk select + "Move stage" (TIER0-CHUNK14-SPEC.md §0 Decisions 3-6, Chunk 14 Part B) ---
  // A "Select" mode toggle, independent of the board's own drag-and-drop: while active, every
  // card shows a checkbox and cdkDrag is disabled on all of them (kanban-card.ts), rather than
  // trying to make a click-to-check gesture and a drag gesture coexist on the same element.
  readonly selectionMode = signal(false);
  readonly selectedTicketIds = signal<Set<string>>(new Set());
  readonly selectedCount = computed(() => this.selectedTicketIds().size);
  readonly selectedTicketIdList = computed(() => [...this.selectedTicketIds()]);
  readonly overBulkCap = computed(() => this.selectedCount() > BULK_ACTION_MAX_ITEMS);

  readonly emailTemplates = signal<EmailTemplate[]>([]);
  readonly bulkTargetStageId = signal('');
  readonly bulkEmailTemplateId = signal('');
  readonly bulkMoving = signal(false);
  readonly bulkResults = signal<BulkActionResult[] | null>(null);
  /** Candidate names for whatever tickets were just in the batch, captured right before the
   * call (and before selection/board state is refreshed away) purely so the results panel can
   * show "Jane Doe" instead of a bare ticket guid. */
  private bulkResultNames: Record<string, string> = {};

  /** Set while the outcome-reason prompt is open for a bulk move targeting a Rejected/Withdrawn
   * stage — mirrors pendingStageMove's single-card shape above. */
  readonly pendingBulkOutcome = signal<PendingBulkStageMove | null>(null);

  private readonly ticketService = inject(TicketService);
  private readonly pipelineService = inject(PipelineService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);
  private readonly lookup = inject(TicketLookupService);
  private readonly emailTemplateService = inject(EmailTemplateService);
  private readonly auth = inject(AuthService);
  private readonly savedViewService = inject(SavedViewService);
  private readonly candidateService = inject(CandidateService);
  private readonly document = inject(DOCUMENT);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** MoveTicketStage gates drag-and-drop and the bulk "Select tickets" mode (single and bulk
   * move endpoints both check it per ticket). */
  canMoveStage(): boolean {
    return this.auth.hasPermission(Permission.MoveTicketStage);
  }

  /** EditCandidates gates blocking and unblocking a card (the same permission as editing a ticket); the server checks it too. */
  canBlock(): boolean {
    return this.auth.hasPermission(Permission.EditCandidates);
  }

  /** Chunk 59b: the bulk bar's Add to hotlist is for someone who may view candidates (the server checks it too, and adds only the candidates the caller may see). */
  canAddToHotlist(): boolean {
    return this.auth.hasPermission(Permission.ViewCandidates);
  }

  /** Chunk 63f: Compare candidates in the bulk bar. Needs 2 to 4 selected cards from one job; the jobs are read from the board's own tickets, and the server checks again (422 when they differ). */
  readonly compareCheck = computed(() => {
    const ids = this.selectedTicketIds();
    const jobIds = this.rawTickets().filter((t) => ids.has(t.id)).map((t) => t.jobId);
    return compareCheck(ids.size, jobIds);
  });

  /** The compare dialog is open for the selected tickets. */
  readonly compareOpen = signal(false);

  /** The hotlist dialog is open for the selected tickets. */
  readonly hotlistDialogOpen = signal(false);

  /** The dialog finished: the selection has been put on a list, so start the next one clean. */
  hotlistDone(): void {
    this.hotlistDialogOpen.set(false);
    this.selectedTicketIds.set(new Set());
  }

  /** EditCandidates gates the bulk move's optional email, same as the single-ticket send. */
  canEmailCandidates(): boolean {
    return this.auth.hasPermission(Permission.EditCandidates);
  }

  /** Joins CandidateId/JobId/AssignedToUserId against TicketLookupService's cached
   * candidate/job/user maps to produce the human-readable fields the kanban card needs. */
  /** One distinct colour per assignee, shared by the filter avatars and the cards. */
  private readonly assigneeColors = computed(() =>
    assignAvatarColors(
      this.rawTickets()
        .map((t) => t.assignedToUserId)
        .filter((id): id is string => !!id),
    ),
  );

  /** The company's pill layout in the card's own ids, or null for the default priority. */
  private readonly pillLayout = computed(() => {
    const pills = this.colourSettings().pills;
    return pills && pills.length > 0 ? pills.map((p) => PILL_ID_BY_CONSTANT[p]).filter((id) => !!id) : null;
  });

  /** What the colour modes need beyond the card: the mode, the rules, and every integration client on the board. */
  private readonly colourContext = computed<ColourContext>(() => ({
    mode: this.colourMode(),
    rules: this.colourSettings().rules,
    clientIds: [...new Set(this.rawTickets().map((t) => t.integrationClientId).filter((id): id is string => !!id))],
  }));

  readonly boardTickets = computed<KanbanCardTicket[]>(() => {
    const ctx = this.colourContext();
    const pillLayout = this.pillLayout();
    return this.rawTickets().map((ticket) => {
      const card: KanbanCardTicket = {
        ...ticket,
        assigneeColor: ticket.assignedToUserId ? this.assigneeColors().get(ticket.assignedToUserId) : undefined,
        candidateName: this.lookup.candidateName(ticket.candidateId),
        roleTitle: this.lookup.jobTitle(ticket.jobId),
        signals: this.withBlocked(ticket, this.signalsByTicketId().get(ticket.id)),
        assigneeName: ticket.assignedToUserId
          ? (this.lookup.userName(ticket.assignedToUserId) ?? 'Unknown user')
          : undefined,
        pillLayout,
      };
      card.colour = cardColour(card, ctx);
      return card;
    });
  });

  /** The legend above the board for the colour mode in effect (no items in None mode: the legend is hidden). */
  readonly legend = computed(() => ({
    title: COLOUR_MODE_LABELS[this.colourMode()],
    items: legendItems(this.colourContext(), this.boardTickets().map((t) => t.colour ?? null)),
  }));

  /** The Rules choice is offered only when the company has rules (or it is already the mode in effect). */
  readonly visibleColourModes = computed(() =>
    COLOUR_MODES.filter(
      (m) =>
        m !== BoardCardColorModeConstants.Rules ||
        this.colourSettings().rules.length > 0 ||
        this.colourMode() === BoardCardColorModeConstants.Rules,
    ),
  );

  /** True when the viewer's own choice differs from the company default (shows "Use company default"). */
  readonly hasColourOverride = computed(() => this.colourOverride() !== null);

  /** The ticket is the source of truth for "blocked": it is what a block or clear updates the moment the request returns, while the
   * signals only catch up on their next refresh. So the signals a card gets always agree with its ticket. */
  private withBlocked(ticket: Ticket, signals: BoardCardSignals | undefined): BoardCardSignals | undefined {
    if (!signals) return undefined;
    const blockedReason = ticket.blockedReason || null;
    return signals.isBlocked === !!blockedReason && (signals.blockedReason ?? null) === blockedReason
      ? signals
      : { ...signals, isBlocked: !!blockedReason, blockedReason };
  }

  /** How many tickets the board holds per stage, counted from ALL the tickets it loaded, before the search, assignee, flagged and
   * blocked-only filters (Chunk 52c: like Jira, quick filters never change a column's limit count). */
  private readonly stageCounts = computed(() => {
    const counts = new Map<string, number>();
    for (const ticket of this.rawTickets()) {
      counts.set(ticket.currentStageId, (counts.get(ticket.currentStageId) ?? 0) + 1);
    }
    return counts;
  });

  stageTotal(stageId: string): number {
    return this.stageCounts().get(stageId) ?? 0;
  }

  /** Distinct assignees across the board's tickets, sorted by name so the avatar stack keeps a
   * stable order as tickets move/reload. Each carries its initials and its own colour. */
  readonly assignees = computed<{ id: string; displayName: string; initials: string; color: string }[]>(() => {
    const map = new Map<string, string>();
    for (const ticket of this.boardTickets()) {
      if (ticket.assignedToUserId && ticket.assigneeName) {
        map.set(ticket.assignedToUserId, ticket.assigneeName);
      }
    }
    return [...map.entries()]
      .map(([id, displayName]) => ({
        id,
        displayName,
        initials: userInitials(displayName),
        color: this.assigneeColors().get(id) ?? '',
      }))
      .sort((a, b) => a.displayName.localeCompare(b.displayName) || a.id.localeCompare(b.id));
  });

  /** Id of the "Unassigned" pseudo-user in selectedAssigneeIds (template + toggleAssignee). */
  readonly unassignedFilterId = UNASSIGNED_FILTER_ID;
  /** True when at least one ticket has no assignee -- gates whether the Unassigned circle shows
   * (it also stays visible while toggled on, so the filter can always be switched off). */
  readonly hasUnassigned = computed(() => this.rawTickets().some((t) => !t.assignedToUserId));

  /** Avatars shown before the rest collapse into a "+N" bubble (JIRA-style). */
  readonly maxVisibleAssignees = MAX_VISIBLE_ASSIGNEES;
  readonly assigneesExpanded = signal(false);
  /** The avatars actually rendered: everyone when expanded, otherwise the first N -- plus any
   * toggled-on user beyond N, so an active filter is never hidden behind "+N". */
  readonly visibleAssignees = computed(() => {
    const all = this.assignees();
    if (this.assigneesExpanded() || all.length <= MAX_VISIBLE_ASSIGNEES) return all;
    const selected = this.selectedAssigneeIds();
    return all.filter((a, i) => i < MAX_VISIBLE_ASSIGNEES || selected.has(a.id));
  });
  readonly hiddenAssigneeCount = computed(() => this.assignees().length - this.visibleAssignees().length);

  toggleAssigneesExpanded(): void {
    this.assigneesExpanded.update((v) => !v);
  }

  // Client-side filtering only: /tickets has documented assignedTo/stageId/stageKind query
  // params, but no free-text search param, so the board filters the fetched list in memory.
  readonly filteredTickets = computed(() => {
    const selectedAssignees = this.selectedAssigneeIds();
    const term = this.searchTerm().trim().toLowerCase();
    const flaggedOnly = this.showFlaggedOnly();
    const blockedOnly = this.showBlockedOnly();
    const builtIn = this.activeBuiltIn();
    const me = this.currentUserId();
    const pipelineId = this.selectedPipelineId();
    return this.boardTickets().filter((ticket) => {
      const matchesAssignee =
        selectedAssignees.size === 0 ||
        selectedAssignees.has(ticket.assignedToUserId || UNASSIGNED_FILTER_ID);
      const matchesSearch =
        term.length === 0 ||
        ticket.candidateName.toLowerCase().includes(term) ||
        ticket.roleTitle.toLowerCase().includes(term);
      const matchesFlagged = !flaggedOnly || ticket.integrityFlagged;
      const matchesBlocked = !blockedOnly || !!ticket.blockedReason;
      const matchesBuiltIn = !builtIn || matchesBuiltInChip(builtIn, ticket, me);
      const matchesPipeline =
        pipelineId !== undefined && this.lookup.jobPipelineId(ticket.jobId) === pipelineId;
      return matchesAssignee && matchesSearch && matchesFlagged && matchesBlocked && matchesBuiltIn && matchesPipeline;
    });
  });

  /**
   * Tickets sitting on a stage that is not one of this board's columns — e.g. a job on a
   * different pipeline, or a stage removed from the pipeline since.
   *
   * JIRA hides cards whose status maps to no column. That is the wrong default here: in an ATS
   * a hidden card is a person nobody is following up with, which is a legal and reputational
   * problem rather than a UI annoyance. So they get their own visible column instead.
   */
  readonly unmappedTickets = computed(() => {
    const known = new Set(this.stages().map((s) => s.id));
    return this.filteredTickets().filter((t) => !known.has(t.currentStageId));
  });

  readonly stageIds = computed(() => [...this.stages().map((s) => s.id), UNMAPPED_COLUMN_ID]);

  constructor() {
    usePageTour(BOARD_TOUR);
    this.load();

    // ManageOutcomeReasons-gated (EmailTemplateController) — a recruiter without that admin
    // permission degrades to an empty picker rather than an error, same pattern
    // ticket-detail.ts's own single-ticket template picker already uses.
    this.emailTemplateService
      .list()
      .pipe(catchError(() => of<EmailTemplate[]>([])))
      .subscribe((templates) => this.emailTemplates.set(templates));

    // Chunk 52e: the chips' saved views. Like the templates, a failure just means no view chips (All and the built-in chips still work).
    this.savedViewService
      .listBoardViews()
      .pipe(catchError(() => of<SavedView[]>([])))
      .subscribe((views) => this.savedViews.set(views));
  }

  clearScope(): void {
    this.scope.set(NO_CLIENT_SCOPE);
    void this.router?.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
    this.load();
  }

  private load(): void {
    this.lookup
      .ensureLoaded()
      .pipe(
        switchMap(() =>
          forkJoin({
            pipelines: this.pipelineService.list(),
            tickets: this.fetchTickets(),
            signals: this.fetchSignals(),
            settings: this.fetchColourSettings(),
          }),
        ),
        catchError(() => {
          this.loadFailed.set(true);
          return of({
            pipelines: [] as Pipeline[],
            tickets: [] as Ticket[],
            signals: [] as BoardCardSignals[],
            settings: DEFAULT_COLOUR_SETTINGS,
          });
        }),
      )
      .subscribe(({ pipelines, tickets, signals, settings }) => {
        this.setSignals(signals);
        this.colourSettings.set(settings);
        this.pipelines.set(pipelines);
        // Don't clobber a tab the user already picked on a later reload (e.g.
        // performBulkMove's own this.load() refresh call).
        if (this.selectedPipelineId() === undefined) {
          this.selectedPipelineId.set(pipelines.find((p) => p.isDefault)?.id ?? pipelines[0]?.id);
        }
        this.ensureWorkflow(this.selectedPipelineId());
        this.rawTickets.set(tickets);
        this.loading.set(false);
        this.handleDeepLinkOnce();
      });
  }

  /** The signals call, made failure-tolerant: an error is logged and yields null (the board
   * renders without signals) instead of failing the whole board load. */
  private fetchSignals(): Observable<BoardCardSignals[]> {
    return this.signalsRequest().pipe(
      catchError((err) => {
        console.error('Board card signals failed to load; showing the board without them.', err);
        return of([] as BoardCardSignals[]);
      }),
    );
  }

  /** The board's tickets, narrowed to the quick-filter chip's saved view when one is on (Chunk 52e). */
  private fetchTickets(): Observable<Ticket[]> {
    const viewId = this.activeViewId();
    return this.ticketService.getBoard(viewId, this.scope());
  }

  /** The signals call with the same saved view as the board, so the two describe the same tickets. */
  private signalsRequest(): Observable<BoardCardSignals[]> {
    const viewId = this.activeViewId();
    return this.ticketService.getBoardSignals(this.colourOverride(), viewId, this.scope());
  }

  /** The colour settings call, failure-tolerant like the signals: an error is logged and the board colours by time in stage. */
  private fetchColourSettings(): Observable<BoardColourSettings> {
    return this.ticketService.getBoardColourSettings().pipe(
      catchError((err) => {
        console.error('Board colour settings failed to load; colouring cards by time in stage.', err);
        return of(DEFAULT_COLOUR_SETTINGS);
      }),
    );
  }

  private setSignals(signals: BoardCardSignals[]): void {
    this.signalsByTicketId.set(new Map(signals.map((s) => [s.ticketId, s])));
  }

  /** Re-fetches every card's signals (never patches them): stage time, interview and the rest
   * all change when a card moves. A failure keeps whatever was showing. */
  private refreshSignals(): void {
    this.signalsRequest()
      .pipe(
        catchError((err) => {
          console.error('Board card signals failed to refresh.', err);
          return of(null);
        }),
      )
      .subscribe((signals) => {
        if (signals) this.setSignals(signals);
      });
  }

  setDensity(density: BoardDensity): void {
    this.density.set(density);
    try {
      localStorage.setItem(DENSITY_STORAGE_KEY, density);
    } catch {
      // Storage unavailable: the choice still applies for this page view.
    }
  }

  /** The viewer picks what the card colour means, for themselves only. Choosing the company's own mode is the same as having no choice.
   * Rules needs each card's rule from the server, so switching to it re-reads the signals with the mode. */
  setColourMode(mode: BoardCardColorModeConstants): void {
    const override = mode === this.colourSettings().colorMode ? null : mode;
    this.colourOverride.set(override);
    try {
      if (override) localStorage.setItem(COLOUR_MODE_STORAGE_KEY, override);
      else localStorage.removeItem(COLOUR_MODE_STORAGE_KEY);
    } catch {
      // Storage unavailable: the choice still applies for this page view.
    }
    if (mode === BoardCardColorModeConstants.Rules) this.refreshSignals();
  }

  /** Drops the viewer's own choice: the card colour follows the company default again. */
  resetColourMode(): void {
    this.setColourMode(this.colourSettings().colorMode);
  }

  selectPipeline(id: string): void {
    this.selectedPipelineId.set(id);
    this.ensureWorkflow(id);
  }

  openWorkflow(): void {
    this.workflowOpen.set(true);
  }

  closeWorkflow(): void {
    this.workflowOpen.set(false);
  }

  /** Name of the selected pipeline (for the workflow dialog header). */
  readonly selectedPipelineName = computed(
    () => this.pipelines().find((p) => p.id === this.selectedPipelineId())?.name ?? '',
  );

  /** Lazily loads (once per pipeline) the workflow used to grey out disallowed drop targets. A
   * failure is silent: moves simply stay unrestricted client-side. */
  private ensureWorkflow(pipelineId: string | undefined): void {
    if (!pipelineId || this.workflows().has(pipelineId)) return;
    this.pipelineService.workflow(pipelineId).subscribe({
      next: (w) => this.workflows.update((m) => new Map(m).set(pipelineId, w)),
      error: () => undefined,
    });
  }

  /**
   * Whether the selected pipeline's workflow allows moving a card from one stage to another:
   * a transition with fromStageId === from, or with fromStageId === null when the from-stage is
   * Active-kind ("any Active stage"), that targets `to`. True (never blocks) when the workflow
   * has not loaded, when the from-stage is not one of this board's stages (Unmapped), or when
   * from === to.
   */
  isMoveAllowed(fromStageId: string, toStageId: string): boolean {
    if (fromStageId === toStageId) return true;
    const pipelineId = this.selectedPipelineId();
    const workflow = pipelineId ? this.workflows().get(pipelineId) : undefined;
    if (!workflow) return true;
    const fromKind = this.stages().find((s) => s.id === fromStageId)?.kind;
    if (fromKind === undefined) return true;
    return (workflow.transitions ?? []).some(
      (t) =>
        t.toStageId === toStageId &&
        (t.fromStageId === fromStageId || (!t.fromStageId && fromKind === StageKindConstants.Active)),
    );
  }

  /** Passed to each column's cdkDropListEnterPredicate (via enterPredicate). */
  readonly canDropTicket = (ticket: KanbanCardTicket, targetStageId: string): boolean =>
    targetStageId === UNMAPPED_COLUMN_ID || this.isMoveAllowed(ticket.currentStageId, targetStageId);

  /** Auto-opens the deep-linked ticket the first time (and only the first time) tickets resolve
   * after this component was created via /tickets/:ticketId. boardTickets() is already scoped by
   * GetBoard()'s own ApplyVisibility rules -- this looks the ticket up there and nowhere else, so
   * a caller who isn't authorized to see it never learns more than "not found". */
  private handleDeepLinkOnce(): void {
    if (!this.deepLinkPending) return;
    this.deepLinkPending = false;

    const ticketId = this.deepLinkTicketId;
    if (!ticketId) return;

    const found = this.boardTickets().find((t) => t.id === ticketId);
    if (found) {
      this.openedViaDeepLink.set(true);
      this.selectedTicket.set(found);
    } else {
      this.toastService.error(
        "Couldn't find that ticket — you may not have access to it, or it may have been removed.",
      );
    }
  }

  ticketsFor(stageId: string): KanbanCardTicket[] {
    return this.filteredTickets().filter((ticket) => ticket.currentStageId === stageId);
  }

  /** Days the ticket has sat in its current stage — drives the card's ageing colour. */
  daysInStage(ticket: KanbanCardTicket): number {
    const entered = new Date(ticket.currentStageEnteredAt).getTime();
    if (Number.isNaN(entered)) return 0;
    return Math.max(0, Math.floor((Date.now() - entered) / 86_400_000));
  }

  /** Toggles one user (or the Unassigned pseudo-user, unassignedFilterId) in the avatar filter.
   * Any number can be on at once (their tickets are combined); none on means no assignee
   * filtering. */
  toggleAssignee(id: string): void {
    this.selectedAssigneeIds.update((ids) => {
      const next = new Set(ids);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }

  isAssigneeSelected(id: string): boolean {
    return this.selectedAssigneeIds().has(id);
  }

  onSearch(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.searchTerm.set(value);
    if (this.gridSearchTimer) clearTimeout(this.gridSearchTimer);
    this.gridSearchTimer = setTimeout(() => this.gridSearch.set(value), 300);
  }

  toggleFlaggedOnly(): void {
    this.showFlaggedOnly.update((active) => !active);
  }

  toggleBlockedOnly(): void {
    this.showBlockedOnly.update((active) => !active);
  }

  // --- Quick-filter chips (Chunk 52e) ---

  isQuickActive(filter: QuickFilter): boolean {
    return this.quickFilter() === filter;
  }

  viewChipFilter(view: SavedView): QuickFilter {
    return viewFilter(view.id);
  }

  builtInChipFilter(id: BuiltInChipId): QuickFilter {
    return builtInFilter(id);
  }

  toggleMore(): void {
    this.moreOpen.update((open) => !open);
  }

  /** Picks a chip; picking the one that is on goes back to All. A saved view reloads the board and its signals (the server applies it); the
   * built-in chips and All only filter what is loaded. */
  selectQuickFilter(next: QuickFilter): void {
    this.moreOpen.set(false);
    const previous = this.quickFilter();
    const target: QuickFilter = next === previous ? 'all' : next;
    this.quickFilter.set(target);
    if (quickFilterViewId(previous) !== this.activeViewId()) {
      this.reloadTickets();
    } else {
      this.announce(this.quickFilterAnnouncement());
    }
  }

  /** Re-reads the tickets and their signals for the saved view now chosen (or for none). The latest request wins. A view that cannot be
   * loaded (deleted or unshared since the chips were read: a 404) falls back to All. */
  private reloadTickets(): void {
    const request = ++this.viewRequest;
    const viewId = this.activeViewId();
    this.viewLoading.set(true);
    forkJoin({ tickets: this.fetchTickets(), signals: this.fetchSignals() }).subscribe({
      next: ({ tickets, signals }) => {
        if (request !== this.viewRequest) return;
        this.setSignals(signals);
        this.rawTickets.set(tickets);
        this.viewLoading.set(false);
        this.announce(this.quickFilterAnnouncement());
      },
      error: (err) => {
        if (request !== this.viewRequest) return;
        this.viewLoading.set(false);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't load that view. Showing all cards instead."));
        if (!viewId) return;
        this.savedViews.update((views) => views.filter((v) => v.id !== viewId));
        this.quickFilter.set('all');
        this.reloadTickets();
      },
    });
  }

  private quickFilterAnnouncement(): string {
    const view = this.savedViews().find((v) => v.id === this.activeViewId());
    const builtIn = BUILT_IN_CHIPS.find((c) => c.id === this.activeBuiltIn());
    const name = view?.name ?? builtIn?.label ?? 'All';
    const count = this.filteredTickets().length;
    return `Quick filter ${name}: ${count} ${count === 1 ? 'card' : 'cards'}.`;
  }

  // --- Swimlanes (Chunk 52e) ---

  onGroupByChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    if (isGroupBy(value)) this.setGroupBy(value);
  }

  setGroupBy(groupBy: BoardGroupBy): void {
    this.groupBy.set(groupBy);
    writeStoredGroupBy(groupBy);
  }

  /** The lanes the template draws (none when not grouping): every stage column in every lane, so cards line up from lane to lane. A ticket is
   * in exactly one lane, and the "Needs attention" lane is always first. */
  readonly boardLanes = computed<LaneView[]>(() => {
    const groupBy = this.groupBy();
    if (groupBy === 'none') return [];
    const stages = this.stages();
    const collapsed = this.collapsedLanes();
    return buildLanes(this.filteredTickets(), groupBy).map((lane, index) => {
      const domId = `board-lane-${index}`;
      const { byStage, unmapped } = splitByStage(
        lane.tickets,
        stages.map((s) => s.id),
      );
      return {
        ...lane,
        domId,
        collapsed: collapsed.has(lane.key),
        count: lane.tickets.length,
        columns: stages.map((stage) => ({ stage, tickets: byStage.get(stage.id) ?? [], listId: `${domId}${LANE_LIST_SEPARATOR}${stage.id}` })),
        unmapped,
        unmappedListId: `${domId}${LANE_LIST_SEPARATOR}${UNMAPPED_COLUMN_ID}`,
      };
    });
  });

  toggleLane(key: string): void {
    this.collapsedLanes.update((keys) => {
      const next = new Set(keys);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      writeCollapsedLanes(next);
      return next;
    });
  }

  // --- Keyboard triage (Chunk 52e) ---

  /** Every column of cards in the order they appear on screen (collapsed lanes have none), for J, K, N and P. */
  private readonly navCells = computed<NavCell[]>(() => {
    const stages = this.stages();
    if (this.groupBy() === 'none') {
      const cells: NavCell[] = stages.map((s) => ({ laneKey: '', stageId: s.id, ticketIds: this.ticketsFor(s.id).map((t) => t.id) }));
      const unmapped = this.unmappedTickets();
      if (unmapped.length > 0) cells.push({ laneKey: '', stageId: UNMAPPED_COLUMN_ID, ticketIds: unmapped.map((t) => t.id) });
      return cells;
    }
    return this.boardLanes()
      .filter((lane) => !lane.collapsed)
      .flatMap((lane) => {
        const cells: NavCell[] = lane.columns.map((c) => ({ laneKey: lane.key, stageId: c.stage.id, ticketIds: c.tickets.map((t) => t.id) }));
        if (lane.unmapped.length > 0) cells.push({ laneKey: lane.key, stageId: UNMAPPED_COLUMN_ID, ticketIds: lane.unmapped.map((t) => t.id) });
        return cells;
      });
  });

  /** Keeps the triage position in step with real focus: a card you click or Tab to becomes the one J, K, A, I, M and B act on. */
  onBoardFocusIn(event: FocusEvent): void {
    const card = (event.target as HTMLElement | null)?.closest?.('[data-ticket-id]');
    const id = card?.getAttribute('data-ticket-id');
    if (id) this.focusedTicketId.set(id);
  }

  @HostListener('document:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && this.moreOpen()) {
      this.moreOpen.set(false);
      return;
    }
    if (event.defaultPrevented || event.isComposing) return;
    // The card shortcuts (J, K, Enter and the rest) work on the lanes; the grid has its own keys.
    if (this.viewMode() === 'grid') return;
    const action = shortcutFor(event);
    if (!action) return;
    // Never steal a key from typing or from an open dialog, and leave Enter on a button, link or card to that control's own handler.
    if (isTypingTarget(event.target) || this.anyDialogOpen() || this.loading()) return;
    if (action === 'open' && isInteractiveTarget(event.target)) return;
    event.preventDefault();
    this.runShortcut(action);
  }

  private anyDialogOpen(): boolean {
    return (
      isDialogOpen(this.document) ||
      !!this.selectedTicket() ||
      this.workflowOpen() ||
      !!this.cardMenu() ||
      !!this.blockDialogTicket() ||
      !!this.assignDialogTicket() ||
      !!this.noteDialogTicket() ||
      this.shortcutsOpen() ||
      !!this.pendingStageMove() ||
      !!this.pendingSubmittal() ||
      !!this.pendingBulkOutcome()
    );
  }

  private runShortcut(action: ShortcutAction): void {
    switch (action) {
      case 'next-card':
      case 'prev-card':
      case 'next-column':
      case 'prev-column':
        this.moveCardFocus(action);
        return;
      case 'help':
        this.openShortcuts();
        return;
      case 'open': {
        const ticket = this.focusedTicket();
        if (ticket) this.openTicket(ticket);
        else this.announce('No card is focused. Press J to focus the first card.');
        return;
      }
      default:
        this.runEditShortcut(action);
    }
  }

  /** A, I, M and B: they change the candidate's data, so they need EditCandidates (the server checks it as well) and a focused card. */
  private runEditShortcut(action: 'assign' | 'assign-me' | 'note' | 'block'): void {
    const ticket = this.focusedTicket();
    if (!ticket) {
      this.announce('No card is focused. Press J to focus the first card.');
      return;
    }
    if (!this.canBlock()) {
      this.announce("You don't have permission to edit candidates.");
      return;
    }
    switch (action) {
      case 'assign':
        this.assignDialogTicket.set(ticket);
        return;
      case 'assign-me':
        this.assignToMe(ticket);
        return;
      case 'note':
        this.noteDialogTicket.set(ticket);
        return;
      case 'block':
        if (ticket.blockedReason) this.clearBlockedFor(ticket);
        else this.blockDialogTicket.set(ticket);
        return;
    }
  }

  private focusedTicket(): KanbanCardTicket | null {
    const id = this.focusedTicketId();
    return (id && this.filteredTickets().find((t) => t.id === id)) || null;
  }

  private moveCardFocus(action: 'next-card' | 'prev-card' | 'next-column' | 'prev-column'): void {
    const cells = this.navCells();
    const position = navigate(cells, this.focusedTicketId(), action);
    if (!position) {
      this.announce(cells.every((c) => c.ticketIds.length === 0) ? 'There are no cards on the board.' : this.edgeMessage(action));
      return;
    }
    const ticket = this.filteredTickets().find((t) => t.id === position.ticketId);
    const cell = cells[position.cellIndex];
    const lane = this.boardLanes().find((l) => l.key === cell.laneKey);
    const column = cell.stageId === UNMAPPED_COLUMN_ID ? 'Unmapped' : this.stageName(cell.stageId);
    this.focusCard(position.ticketId);
    this.announce(
      `${ticket?.candidateName ?? 'Card'}, ${column}${lane ? `, lane ${lane.label}` : ''}, card ${position.cardIndex + 1} of ${position.cardCount}.`,
    );
  }

  private edgeMessage(action: 'next-card' | 'prev-card' | 'next-column' | 'prev-column'): string {
    return {
      'next-card': 'Last card in this column.',
      'prev-card': 'First card in this column.',
      'next-column': 'No further column with cards.',
      'prev-column': 'No earlier column with cards.',
    }[action];
  }

  /** Puts real focus on a card (which draws its focus ring) and scrolls it into view. */
  private focusCard(ticketId: string): void {
    this.focusedTicketId.set(ticketId);
    const el = [...this.host.nativeElement.querySelectorAll<HTMLElement>('[data-ticket-id]')].find((c) => c.dataset['ticketId'] === ticketId);
    el?.focus();
    el?.scrollIntoView?.({ block: 'nearest', inline: 'nearest' });
  }

  private announce(message: string): void {
    // A trailing non-breaking space on alternate messages makes a screen reader say a repeated message again.
    this.announceToggle = !this.announceToggle;
    this.announcement.set(this.announceToggle ? message : `${message}${NBSP}`);
  }

  openShortcuts(): void {
    this.shortcutsOpen.set(true);
  }

  closeShortcuts(): void {
    this.shortcutsOpen.set(false);
  }

  /** The people the assign dialog offers (empty when the viewer may not list users). */
  assigneeOptions(): LookupOption[] {
    return this.lookup.userOptions();
  }

  cancelAssign(): void {
    this.assignDialogTicket.set(null);
  }

  confirmAssign(userId: string | null): void {
    const ticket = this.assignDialogTicket();
    if (ticket) this.saveAssignee(ticket, userId);
  }

  /** "I": assigns the focused card to the viewer straight away, with no dialog. */
  private assignToMe(ticket: KanbanCardTicket): void {
    const me = this.currentUserId();
    if (!me) {
      this.announce("Couldn't tell who you are, so the card was not assigned.");
      return;
    }
    if (ticket.assignedToUserId === me) {
      this.announce(`${ticket.candidateName} is already assigned to you.`);
      return;
    }
    this.saveAssignee(ticket, me);
  }

  /** PUT /tickets/{id}: the same call the ticket panel's Details tab makes. It sends no custom fields, and the server leaves those it is not
   * sent alone. */
  private saveAssignee(ticket: KanbanCardTicket, userId: string | null): void {
    if (this.assignSaving()) return;
    this.assignSaving.set(true);
    this.ticketService.update(ticket.id, { title: ticket.title, assignedToUserId: userId }).subscribe({
      next: (saved) => {
        this.assignSaving.set(false);
        this.assignDialogTicket.set(null);
        this.onTicketSaved(saved);
        const message = userId
          ? `${ticket.candidateName} assigned to ${userId === this.currentUserId() ? 'you' : (this.lookup.userName(userId) ?? 'the selected user')}.`
          : `${ticket.candidateName} is now unassigned.`;
        this.toastService.success(message);
        this.announce(message);
      },
      error: (err) => {
        this.assignSaving.set(false);
        this.toastService.error(extractServerErrorMessage(err, `Couldn't assign ${ticket.candidateName}. Please try again.`));
      },
    });
  }

  cancelNote(): void {
    this.noteDialogTicket.set(null);
  }

  /** POST /candidates/{id}/notes. The note belongs to the candidate, so the card's note count (a signal) is re-read afterwards. */
  confirmNote(body: string): void {
    const ticket = this.noteDialogTicket();
    if (!ticket || this.noteSaving()) return;
    this.noteSaving.set(true);
    this.candidateService.addNote(ticket.candidateId, body).subscribe({
      next: () => {
        this.noteSaving.set(false);
        this.noteDialogTicket.set(null);
        this.refreshSignals();
        this.toastService.success(`Note added for ${ticket.candidateName}.`);
        this.announce(`Note added for ${ticket.candidateName}.`);
      },
      error: (err) => {
        this.noteSaving.set(false);
        this.toastService.error(extractServerErrorMessage(err, `Couldn't add the note for ${ticket.candidateName}. Please try again.`));
      },
    });
  }

  // --- Block / unblock (Chunk 52c) ---

  onCardMenu(request: CardMenuRequest): void {
    if (!this.canBlock()) return;
    this.cardMenu.set(request);
  }

  closeCardMenu(): void {
    this.cardMenu.set(null);
  }

  /** "Mark as blocked..." (or "Change blocked reason..."): closes the menu and opens the reason dialog. */
  startBlock(): void {
    const menu = this.cardMenu();
    this.cardMenu.set(null);
    if (menu) this.blockDialogTicket.set(menu.ticket);
  }

  cancelBlock(): void {
    this.blockDialogTicket.set(null);
  }

  confirmBlock(reason: string): void {
    const ticket = this.blockDialogTicket();
    if (!ticket || this.blockSaving()) return;
    this.blockSaving.set(true);
    this.ticketService.block(ticket.id, reason).subscribe({
      next: (saved) => {
        this.blockSaving.set(false);
        this.blockDialogTicket.set(null);
        this.onTicketSaved(saved);
        this.refreshSignals();
        this.toastService.success(`${ticket.candidateName} marked as blocked.`);
        this.announce(`${ticket.candidateName} marked as blocked.`);
      },
      error: (err) => {
        this.blockSaving.set(false);
        this.toastService.error(extractServerErrorMessage(err, `Couldn't mark ${ticket.candidateName} as blocked. Please try again.`));
      },
    });
  }

  /** "Clear blocked": no dialog, one call. */
  clearBlocked(): void {
    const menu = this.cardMenu();
    this.cardMenu.set(null);
    if (menu) this.clearBlockedFor(menu.ticket);
  }

  private clearBlockedFor(ticket: KanbanCardTicket): void {
    this.ticketService.unblock(ticket.id).subscribe({
      next: (saved) => {
        this.onTicketSaved(saved);
        this.refreshSignals();
        this.toastService.success(`${ticket.candidateName} is no longer blocked.`);
        this.announce(`${ticket.candidateName} is no longer blocked.`);
      },
      error: (err) =>
        this.toastService.error(extractServerErrorMessage(err, `Couldn't clear the blocked flag on ${ticket.candidateName}. Please try again.`)),
    });
  }

  openTicket(ticket: KanbanCardTicket): void {
    // Always a normal, non-deep-link open -- the deep-link path sets selectedTicket directly
    // (handleDeepLinkOnce) so it can set openedViaDeepLink true first without this immediately
    // clobbering it back to false.
    this.openedViaDeepLink.set(false);
    this.scheduleRequest.set(null);
    this.selectedTicket.set(ticket);
  }

  closeTicketDetail(): void {
    this.selectedTicket.set(null);
    this.openedViaDeepLink.set(false);
    this.scheduleRequest.set(null);
  }

  onTicketSaved(updated: Ticket): void {
    this.mergeTicket(updated);
    this.gridRefresh.update((n) => n + 1);
  }

  /** Folds a saved ticket into the board's copy (and the open panel). */
  private mergeTicket(updated: Ticket): void {
    this.rawTickets.update((tickets) =>
      tickets.map((ticket) => (ticket.id === updated.id ? { ...ticket, ...updated } : ticket)),
    );
    // Keep the slide-out open on the refreshed ticket; it closes only via X / Cancel / click-off.
    // (boardTickets() recomputes synchronously from rawTickets, so this is the merged card.)
    const open = this.selectedTicket();
    if (open?.id === updated.id) {
      this.selectedTicket.set(this.boardTickets().find((t) => t.id === updated.id) ?? null);
    }
  }

  stageName(stageId: string): string {
    return this.stages().find((s) => s.id === stageId)?.name ?? 'Unmapped';
  }

  // --- Board / Grid (Chunk 59a) ---

  /** The saved view that is on, as the grid needs it (its remembered columns and sort, and whose it is). */
  readonly activeView = computed(() => this.savedViews().find((v) => v.id === this.activeViewId()) ?? null);

  /** What narrows the grid: the same filters that narrow the board, sent to the server (the board does them in the browser). */
  readonly gridFilters = computed<PipelineGridFilters>(() => {
    const selected = this.selectedAssigneeIds();
    const scope = this.scope();
    return {
      savedViewId: this.activeViewId(),
      clientId: scope.clientId,
      facilityId: scope.facilityId,
      pipelineId: this.selectedPipelineId() ?? null,
      assigneeIds: [...selected].filter((id) => id !== UNASSIGNED_FILTER_ID),
      unassigned: selected.has(UNASSIGNED_FILTER_ID),
      blockedOnly: this.showBlockedOnly(),
      flaggedOnly: this.showFlaggedOnly(),
      chip: chipFor(this.activeBuiltIn()),
      colorMode: this.colourOverride(),
      search: this.gridSearch(),
    };
  });

  /** The colour rules and mode the grid's row accents follow, the same as the cards'. */
  readonly gridColour = computed<ColourContext>(() => this.colourContext());

  /** The stages a grid row can move to: where it is, and what the pipeline's workflow allows next. */
  readonly gridStageOptions = (row: TicketGridRowModel): GridOption[] =>
    this.stages()
      .filter((s) => s.id === row.stageId || this.isMoveAllowed(row.stageId, s.id))
      .map((s) => ({ value: s.id, label: s.name }));

  setViewMode(mode: BoardViewMode): void {
    if (mode === this.viewMode()) return;
    this.viewMode.set(mode);
    try {
      localStorage.setItem(VIEW_MODE_STORAGE_KEY, mode);
    } catch {
      // storage blocked: the choice just is not remembered
    }
    // A selection made on lanes or on rows does not carry over; the grid always has its checkboxes, the board only in Select mode.
    this.selectedTicketIds.set(new Set());
    this.selectionMode.set(false);
    this.bulkResults.set(null);
    this.announce(mode === 'grid' ? 'Showing the grid.' : 'Showing the board.');
  }

  /** The grid asked to move a ticket to another stage: the same checks as a card drop. */
  onGridStageMove(request: { ticketId: string; stageId: string }): void {
    const ticket = this.boardTickets().find((t) => t.id === request.ticketId);
    if (!ticket) {
      this.toastService.error("Couldn't find that ticket on the board. Reload and try again.");
      return;
    }
    this.requestStageMove(ticket, request.stageId);
  }

  onGridTicketOpened(ticketId: string): void {
    const ticket = this.boardTickets().find((t) => t.id === ticketId);
    if (ticket) this.openTicket(ticket);
  }

  /** The header checkbox: tick or untick every row on the page. */
  onGridPageSelected(change: { ids: string[]; checked: boolean }): void {
    this.selectedTicketIds.update((current) => {
      const next = new Set(current);
      for (const id of change.ids) {
        if (change.checked) next.add(id);
        else next.delete(id);
      }
      return next;
    });
  }

  /** An inline edit saved in the grid: the board's copy follows (no reload, the grid already shows it). */
  onGridTicketChanged(ticket: Ticket): void {
    this.mergeTicket(ticket);
    this.refreshSignals();
  }

  /** The viewer's own saved view got new grid columns or sort: the chip list keeps the fresh copy. */
  onGridViewSaved(view: SavedView): void {
    this.savedViews.update((views) => views.map((v) => (v.id === view.id ? { ...v, ...view } : v)));
  }

  onTicketDropped(event: CdkDragDrop<KanbanCardTicket[]>): void {
    const ticket = event.item.data as KanbanCardTicket;
    // Inside a swimlane the list id carries the lane; the stage is what follows it. Lists in different lanes are not connected, so a card
    // never arrives from another lane.
    const targetStageId = stageIdFromListId(event.container.id);

    // The Unmapped lane is a display bucket, not a stage — there is nothing to move a ticket to.
    if (!this.canMoveStage() || !ticket || targetStageId === UNMAPPED_COLUMN_ID || ticket.currentStageId === targetStageId) {
      return;
    }

    this.requestStageMove(ticket, targetStageId);
  }

  /** Everything a stage move asks before it happens (outcome reason, credentials, submittal details), shared by a card drop on the board
   * and a stage pick in the grid. The ticket stays where it is until the checks are answered. */
  requestStageMove(ticket: KanbanCardTicket, targetStageId: string): void {
    if (!this.canMoveStage() || targetStageId === UNMAPPED_COLUMN_ID || ticket.currentStageId === targetStageId) return;

    const targetKind = this.stages().find((s) => s.id === targetStageId)?.kind;

    // Rejected/Withdrawn moves need an outcome reason (required for Rejected, optional for
    // Withdrawn) — hold the move until the prompt is confirmed, rather than moving the card
    // optimistically and reverting it, so a cancel leaves the card exactly where it was.
    if (targetKind === StageKindConstants.Rejected || targetKind === StageKindConstants.Withdrawn) {
      this.pendingStageMove.set({ ticket, targetStageId, stageKind: targetKind });
      return;
    }

    // Chunk 53a: moving into the offer stage with required credentials still outstanding asks first. The card stays put until the
    // answer, like the outcome-reason prompt. (When the company blocks such moves, the server refuses it and the move reverts with its message.)
    const warning = this.credentialWarning(targetStageId, [ticket]);
    if (warning) {
      void this.confirmService
        .confirm({ title: 'Credentials not ready', message: warning, confirmLabel: 'Move anyway' })
        .then((ok) => {
          if (ok) this.moveAfterChecks(ticket, targetStageId);
        });
      return;
    }

    this.moveAfterChecks(ticket, targetStageId);
  }

  /** Chunk 58a: a move into a Submitted-to-client stage asks who the candidate goes to first (the server writes the submittal with the move); every other move goes straight through. */
  private moveAfterChecks(ticket: KanbanCardTicket, targetStageId: string): void {
    if (this.stages().find((s) => s.id === targetStageId)?.milestone === StageMilestone.ClientSubmitted) {
      this.pendingSubmittal.set({ ticket, targetStageId });
      return;
    }

    this.performStageMove(ticket, targetStageId);
  }

  /** The submit dialog's (confirmed) handler: performs the move that onTicketDropped deferred, carrying the details. */
  confirmPendingSubmittal(details: SubmittalDetailsModel): void {
    const pending = this.pendingSubmittal();
    if (!pending) return;
    this.pendingSubmittal.set(null);
    this.performStageMove(pending.ticket, pending.targetStageId, undefined, details);
  }

  /** The submit dialog was cancelled: the card never moved, so there is nothing to revert. */
  cancelPendingSubmittal(): void {
    this.pendingSubmittal.set(null);
  }

  /** Chunk 53a: the confirm text for moving these cards into `targetStageId`, or null when the stage is not the offer stage or every
   * card's required credentials are ready (or the job requires none). */
  private credentialWarning(targetStageId: string, tickets: readonly { id: string; candidateName: string }[]): string | null {
    const target = this.stages().find((s) => s.id === targetStageId);
    // Chunk 58a: the Submitted-to-client stage is guarded like the offer stage (the company switch refuses both on the server).
    if (target?.milestone !== StageMilestone.Offer && target?.milestone !== StageMilestone.ClientSubmitted) return null;
    const lines: string[] = [];
    for (const t of tickets) {
      const readiness = this.signalsByTicketId().get(t.id)?.readiness;
      if (readiness && readiness.satisfied < readiness.required) {
        lines.push(`${t.candidateName}: ${readiness.satisfied} of ${readiness.required} ready. ${describeMissingCredentials(readiness)}`);
      }
    }
    if (lines.length === 0) return null;
    const shown = lines.slice(0, 5).join('\n');
    const more = lines.length > 5 ? `\n and ${lines.length - 5} more` : '';
    return `Required credentials are not ready for ${this.stageName(targetStageId)}.\n${shown}${more}\nMove anyway?`;
  }

  /** Performs the immediate optimistic move + moveStage() call — the drag-and-drop's real
   * behaviour, shared by the direct (non-Rejected/Withdrawn) path and by the outcome-reason
   * prompt's confirm handler. */
  private performStageMove(ticket: KanbanCardTicket, targetStageId: string, outcomeReasonId?: string, submittal?: SubmittalDetailsModel): void {
    const previousStageId = ticket.currentStageId;
    const previousEnteredAt = ticket.currentStageEnteredAt;

    // Optimistic: move the card now, revert if the server rejects it.
    this.rawTickets.update((tickets) =>
      tickets.map((t) =>
        t.id === ticket.id
          ? { ...t, currentStageId: targetStageId, currentStageEnteredAt: new Date().toISOString() }
          : t,
      ),
    );

    // The fifth argument is passed only when there is one, so every other move calls moveStage exactly as before.
    const move$ = submittal
      ? this.ticketService.moveStage(ticket.id, targetStageId, undefined, outcomeReasonId, submittal)
      : this.ticketService.moveStage(ticket.id, targetStageId, undefined, outcomeReasonId);
    move$.subscribe({
      next: (saved) => {
        // Take the server's timestamp rather than keeping the optimistic one, so the ageing
        // colour matches the transition that was actually recorded.
        this.rawTickets.update((tickets) =>
          tickets.map((t) => (t.id === saved.id ? { ...t, ...saved } : t)),
        );
        this.refreshSignals();
        this.gridRefresh.update((n) => n + 1);
      },
      error: (err) => {
        this.rawTickets.update((tickets) =>
          tickets.map((t) =>
            t.id === ticket.id
              ? { ...t, currentStageId: previousStageId, currentStageEnteredAt: previousEnteredAt }
              : t,
          ),
        );
        this.gridRefresh.update((n) => n + 1);
        this.toastService.error(
          extractServerErrorMessage(
            err,
            `Couldn't move ${ticket.candidateName} to ${this.stageName(targetStageId)}. Change reverted.`,
          ),
        );
      },
    });
  }

  /** The outcome-reason prompt's (confirmed) handler — actually performs the move that
   * onTicketDropped deferred. outcomeReasonId is undefined for a Withdrawn move with no reason
   * picked. */
  confirmPendingStageMove(outcomeReasonId: string | undefined): void {
    const pending = this.pendingStageMove();
    if (!pending) return;
    this.pendingStageMove.set(null);
    this.performStageMove(pending.ticket, pending.targetStageId, outcomeReasonId);
  }

  /** The outcome-reason prompt's (cancelled) handler — the card never moved (the optimistic
   * update is deferred until confirm), so there is nothing to revert. */
  cancelPendingStageMove(): void {
    this.pendingStageMove.set(null);
  }

  // --- Bulk select + "Move stage" ---

  toggleSelectionMode(): void {
    this.selectionMode.update((active) => !active);
    this.selectedTicketIds.set(new Set());
    this.bulkResults.set(null);
    this.bulkTargetStageId.set('');
    this.bulkEmailTemplateId.set('');
  }

  toggleTicketSelection(ticketId: string): void {
    this.selectedTicketIds.update((ids) => {
      const next = new Set(ids);
      if (next.has(ticketId)) {
        next.delete(ticketId);
      } else {
        next.add(ticketId);
      }
      return next;
    });
  }

  clearSelection(): void {
    this.selectedTicketIds.set(new Set());
  }

  onBulkTargetStageChange(event: Event): void {
    this.bulkTargetStageId.set((event.target as HTMLSelectElement).value);
  }

  onBulkEmailTemplateChange(event: Event): void {
    this.bulkEmailTemplateId.set((event.target as HTMLSelectElement).value);
  }

  /** "Move N ticket(s)" click — if the chosen target stage is Rejected/Withdrawn, the outcome-
   * reason prompt is shown first (reusing OutcomeReasonPromptComponent, same as the single-card
   * drag path) and the actual call happens from confirmBulkOutcome() once it resolves. */
  onBulkMoveClick(): void {
    const stageId = this.bulkTargetStageId();
    if (!this.canMoveStage() || !stageId || this.selectedCount() === 0 || this.overBulkCap() || this.bulkMoving()) {
      return;
    }

    const kind = this.stages().find((s) => s.id === stageId)?.kind;
    if (kind === StageKindConstants.Rejected || kind === StageKindConstants.Withdrawn) {
      this.pendingBulkOutcome.set({ stageKind: kind });
      return;
    }

    const warning = this.credentialWarning(
      stageId,
      this.boardTickets().filter((t) => this.selectedTicketIds().has(t.id)),
    );
    if (warning) {
      void this.confirmService
        .confirm({ title: 'Credentials not ready', message: warning, confirmLabel: 'Move anyway' })
        .then((ok) => {
          if (ok) this.performBulkMove(undefined);
        });
      return;
    }

    this.performBulkMove(undefined);
  }

  confirmBulkOutcome(outcomeReasonId: string | undefined): void {
    this.pendingBulkOutcome.set(null);
    this.performBulkMove(outcomeReasonId);
  }

  cancelBulkOutcome(): void {
    this.pendingBulkOutcome.set(null);
  }

  private performBulkMove(outcomeReasonId: string | undefined): void {
    const ticketIds = [...this.selectedTicketIds()];
    if (ticketIds.length === 0) return;

    // Snapshot display names before the call — selection/board state both get reset/refreshed
    // once the call comes back, and the results panel still needs a human name per row.
    const names: Record<string, string> = {};
    for (const t of this.boardTickets()) {
      if (this.selectedTicketIds().has(t.id)) {
        names[t.id] = t.candidateName;
      }
    }
    this.bulkResultNames = names;

    const payload: BulkMoveStagePayload = {
      ticketIds,
      toStageId: this.bulkTargetStageId(),
      outcomeReasonId,
      emailTemplateId: (this.canEmailCandidates() && this.bulkEmailTemplateId()) || undefined,
    };

    this.bulkMoving.set(true);
    this.bulkResults.set(null);

    this.ticketService.bulkMoveStage(payload).subscribe({
      next: (results) => {
        this.bulkMoving.set(false);
        // Decision 5: partial success is never collapsed into a single toast — the results
        // panel below lists every item's own outcome. results.set(...) is the only feedback
        // here; no toastService call for the aggregate.
        this.bulkResults.set(results);
        this.selectedTicketIds.set(new Set());
        this.bulkTargetStageId.set('');
        this.bulkEmailTemplateId.set('');
        // Simplest correct refresh: re-fetch the board so every succeeded move's card actually
        // shows in its new column (a bulk call can touch tickets scattered across many
        // columns — patching rawTickets item-by-item from the result list would need to also
        // know the target stage's currentStageEnteredAt, which the bulk response doesn't
        // return per item).
        this.load();
        this.gridRefresh.update((n) => n + 1);
      },
      error: (err) => {
        this.bulkMoving.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't move the selected tickets. Please try again."),
        );
      },
    });
  }

  bulkResultName(itemId: string): string {
    return this.bulkResultNames[itemId] ?? itemId;
  }

  dismissBulkResults(): void {
    this.bulkResults.set(null);
  }

  succeededCount(results: { succeeded: boolean }[]): number {
    return results.filter((r) => r.succeeded).length;
  }

  failedCount(results: { succeeded: boolean }[]): number {
    return results.filter((r) => !r.succeeded).length;
  }
}
