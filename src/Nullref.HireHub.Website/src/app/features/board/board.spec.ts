import { CdkDragDrop } from '@angular/cdk/drag-drop';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { NEVER, Observable, Subject, of, throwError } from 'rxjs';
import { BoardStageTimeStateConstants } from '../../api/models/board-stage-time-state-constants';
import { WorkflowModel } from '../../api/models/workflow-model';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../api/models/board-card-pill-constants';
import { BoardColourSettings } from '../../shared/models/board-colour';
import { KanbanCardTicket } from '../../shared/components/kanban-card/kanban-card';
import { ToastService } from '../../shared/notifications/toast.service';
import { BoardCardSignals } from '../../shared/models/board-signals';
import { BulkActionResult } from '../../shared/models/bulk-action';
import { EmailTemplate } from '../../shared/models/email-template';
import { Pipeline, PipelineStage, StageMilestone } from '../../shared/models/pipeline';
import { BulkMoveStagePayload, Ticket } from '../../shared/models/ticket';
import { EmailTemplateService } from '../../shared/services/email-template.service';
import { PipelineService } from '../../shared/services/pipeline.service';
import { SavedViewService } from '../../shared/services/saved-view.service';
import { SavedView } from '../../shared/models/saved-view';
import { CandidateService } from '../candidates/candidate.service';
import { TicketLookupService } from '../../shared/services/ticket-lookup.service';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { CredentialReadinessReasonConstants } from '../../api/models/credential-readiness-reason-constants';
import { ConfirmService } from '../../shared/services/confirm.service';
import { CustomFieldService } from '../admin/custom-fields/custom-field.service';
import { TicketGridRowModel } from '../../api/models/ticket-grid-row-model';
import { TicketGridChipConstants } from '../../api/models/ticket-grid-chip-constants';
import { UNASSIGNED_FILTER_ID } from '../../shared/utils/user-avatar';
import { BoardComponent } from './board';
import { TicketService } from './ticket.service';
import { NO_CLIENT_SCOPE as NO_SCOPE } from '../../shared/utils/client-scope';

const stage = (id: string, kind: StageKindConstants, ordinal: number, limits: Partial<PipelineStage> = {}): PipelineStage => ({
  id,
  pipelineId: 'p1',
  name: 'Stage ' + id,
  ordinal,
  kind,
  milestone: StageMilestone.Applied,
  isSelectionProcedure: false,
  ...limits,
});

const stages = [
  stage('applied', StageKindConstants.Active, 0),
  stage('interview', StageKindConstants.Active, 1),
  stage('rejected', StageKindConstants.Rejected, 2),
  stage('withdrawn', StageKindConstants.Withdrawn, 3),
];

const otherStages = [stage('other-applied', StageKindConstants.Active, 0)];

const defaultPipeline: Pipeline = {
  id: 'p1',
  name: 'Default',
  isDefault: true,
  isActive: true,
  stages,
};

const otherPipeline: Pipeline = {
  id: 'p2',
  name: 'Engineering',
  isDefault: false,
  isActive: true,
  stages: otherStages,
};

const pipelines = [defaultPipeline, otherPipeline];

const ticket = (id: string, over: Partial<Ticket> = {}): Ticket => ({
  id,
  title: 't' + id,
  candidateId: 'c' + id,
  jobId: 'j' + id,
  currentStageId: 'applied',
  currentStageEnteredAt: '2026-09-01T00:00:00Z',
  integrityFlagged: false,
  ...over,
});

const candidateNames: Record<string, string> = { c1: 'Alice Smith', c2: 'Bob Jones', c3: 'Carol White' };
const jobTitles: Record<string, string> = { j1: 'Engineer', j2: 'Designer', j3: 'Engineer' };
// All fixture tickets' jobs sit on the default pipeline (p1) by default; individual tests may
// mutate this before calling create() to put a job on the other (p2) pipeline instead.
const baseJobPipelineIds: Record<string, string> = { j1: 'p1', j2: 'p1', j3: 'p1' };

const signalsFor = (ticketId: string, over: Partial<BoardCardSignals> = {}): BoardCardSignals => ({
  ticketId,
  daysInStage: 2,
  targetDays: 3,
  stageTimeState: BoardStageTimeStateConstants.Within,
  hasResume: false,
  isReferral: false,
  jobIsConfidential: false,
  tags: [],
  tagOverflowCount: 0,
  noteCount: 0,
  unreadMessageCount: 0,
  otherActiveApplicationCount: 0,
  doNotReturn: [],
  hasLegalHold: false,
  automationFailed: false,
  requiredFieldsMissingCount: 0,
  feedbackOverdue: false,
  feedbackRemindersSent: 0,
  isBlocked: false,
  ...over,
});

describe('BoardComponent', () => {
  const getBoard = vi.fn<() => Observable<Ticket[]>>();
  const getBoardSignals = vi.fn<(mode?: BoardCardColorModeConstants | null) => Observable<BoardCardSignals[]>>();
  const getBoardColourSettings = vi.fn<() => Observable<BoardColourSettings>>();
  const moveStage =
    vi.fn<(id: string, stageId: string, note?: string, reason?: string) => Observable<Ticket>>();
  const bulkMoveStage = vi.fn<(p: BulkMoveStagePayload) => Observable<BulkActionResult[]>>();
  const pipelineList = vi.fn<() => Observable<Pipeline[]>>();
  const workflowFn = vi.fn<(id: string) => Observable<WorkflowModel>>();
  const templatesList = vi.fn<() => Observable<EmailTemplate[]>>();
  const toastError = vi.fn<(m: string) => void>();
  const toastSuccess = vi.fn<(m: string) => void>();
  const block = vi.fn<(id: string, reason: string) => Observable<Ticket>>();
  const unblock = vi.fn<(id: string) => Observable<Ticket>>();
  const hasPermission = vi.fn<(p: Permission) => boolean>();
  const listBoardViews = vi.fn<() => Observable<SavedView[]>>();
  const compare = vi.fn<(ids: readonly string[]) => Observable<unknown>>(() => NEVER);
  const getGrid = vi.fn<(q: unknown) => Observable<unknown>>();
  const updateTicket = vi.fn<(id: string, p: { title: string; assignedToUserId?: string | null }) => Observable<Ticket>>();
  const addNote = vi.fn<(candidateId: string, body: string) => Observable<unknown>>();
  let currentUserId: string | null;
  let deepLinkTicketId: string | null;
  let queryView: string | null;
  let queryExtra: Record<string, string>;
  let jobPipelineIds: Record<string, string>;

  let lastFixture: ComponentFixture<BoardComponent>;

  function create(): BoardComponent {
    TestBed.configureTestingModule({
      imports: [BoardComponent],
      providers: [
        {
          provide: ActivatedRoute,
          useValue: {
            get snapshot() {
              return {
                paramMap: convertToParamMap(deepLinkTicketId ? { ticketId: deepLinkTicketId } : {}),
                queryParamMap: convertToParamMap({ ...(queryView ? { view: queryView } : {}), ...queryExtra }),
              };
            },
          },
        },
        { provide: TicketService, useValue: { getBoard, getBoardSignals, getBoardColourSettings, moveStage, bulkMoveStage, block, unblock, update: updateTicket, getGrid, compare } },
        { provide: CustomFieldService, useValue: { list: () => of([]) } },
        { provide: SavedViewService, useValue: { listBoardViews } },
        { provide: CandidateService, useValue: { addNote } },
        { provide: PipelineService, useValue: { list: pipelineList, workflow: workflowFn } },
        { provide: EmailTemplateService, useValue: { list: templatesList } },
        { provide: ToastService, useValue: { error: toastError, success: toastSuccess } },
        { provide: AuthService, useValue: { hasPermission, currentUser: () => (currentUserId ? { userId: currentUserId } : null) } },
        {
          provide: TicketLookupService,
          useValue: {
            ensureLoaded: () => of(undefined),
            candidateName: (id: string) => candidateNames[id] ?? 'Unknown candidate',
            jobTitle: (id: string) => jobTitles[id] ?? 'Unknown job',
            userName: (id: string) => ({ u1: 'Uma User', u2: 'Ben Two' })[id],
            jobPipelineId: (jobId: string) => jobPipelineIds[jobId],
            userOptions: () => [{ id: 'u1', name: 'Uma User' }, { id: 'u2', name: 'Ben Two' }],
          },
        },
      ],
    });
    // Mostly not rendered: these tests target the component class state, not the template.
    lastFixture = TestBed.createComponent(BoardComponent);
    return lastFixture.componentInstance;
  }

  const drop = (t: KanbanCardTicket, containerId: string) =>
    ({ item: { data: t }, container: { id: containerId } }) as unknown as CdkDragDrop<KanbanCardTicket[]>;

  const stageOf = (c: BoardComponent, id: string) =>
    c.boardTickets().find((t) => t.id === id)?.currentStageId;

  beforeEach(() => {
    deepLinkTicketId = null;
    queryView = null;
    queryExtra = {};
    try {
      localStorage.removeItem('hirehub.board.view-mode');
    } catch {
      // ignore
    }
    getGrid.mockReset().mockReturnValue(of({ items: [], totalItems: 0, pageNumber: 1, pageSize: 20, totalPages: 0 }));
    currentUserId = 'u1';
    listBoardViews.mockReset().mockReturnValue(of([]));
    updateTicket.mockReset();
    addNote.mockReset();
    jobPipelineIds = { ...baseJobPipelineIds };
    getBoard
      .mockReset()
      .mockReturnValue(
        of([
          ticket('1', { assignedToUserId: 'u1', integrityFlagged: true }),
          ticket('2'),
          ticket('3', { currentStageId: 'gone' }),
        ]),
      );
    getBoardSignals
      .mockReset()
      .mockReturnValue(of([signalsFor('1', { noteCount: 2 }), signalsFor('2', { stageTimeState: BoardStageTimeStateConstants.Over })]));
    getBoardColourSettings
      .mockReset()
      .mockReturnValue(of({ colorMode: BoardCardColorModeConstants.StageTime, pills: null, rules: [] }));
    try {
      localStorage.removeItem('hirehub.board.colour-mode');
    } catch {
      // ignore
    }
    moveStage.mockReset().mockImplementation((id, stageId) =>
      of(ticket(id, { currentStageId: stageId, currentStageEnteredAt: '2026-09-20T00:00:00Z' })),
    );
    bulkMoveStage.mockReset();
    pipelineList.mockReset().mockReturnValue(of(pipelines));
    // Default: workflow unavailable, so moves are never restricted client-side.
    workflowFn.mockReset().mockReturnValue(throwError(() => new Error('404')));
    templatesList.mockReset().mockReturnValue(of([]));
    toastError.mockReset();
    toastSuccess.mockReset();
    block.mockReset();
    unblock.mockReset();
    hasPermission.mockReset().mockReturnValue(true);
  });

  describe('loading and derived state', () => {
    it('loads stages and tickets and joins display names', () => {
      const c = create();
      expect(c.stages()).toEqual(stages);
      expect(c.loadFailed()).toBe(false);
      const first = c.boardTickets()[0];
      expect(first.candidateName).toBe('Alice Smith');
      expect(first.roleTitle).toBe('Engineer');
      expect(first.assigneeName).toBe('Uma User');
      expect(c.boardTickets()[1].assigneeName).toBeUndefined();
      expect(c.assignees().map((a) => [a.id, a.displayName, a.initials])).toEqual([['u1', 'Uma User', 'UU']]);
      expect(c.stageIds()).toEqual(['applied', 'interview', 'rejected', 'withdrawn', 'unmapped']);
    });

    it('joins card signals to tickets by id; a ticket with no signals gets none', () => {
      const c = create();
      const byId = (id: string) => c.boardTickets().find((t) => t.id === id);
      expect(byId('1')?.signals?.noteCount).toBe(2);
      expect(byId('2')?.signals?.stageTimeState).toBe(BoardStageTimeStateConstants.Over);
      expect(byId('3')?.signals).toBeUndefined();
    });

    it('still renders the board, without signals, when the signals call fails (and logs it)', () => {
      const logged = vi.spyOn(console, 'error').mockImplementation(() => undefined);
      getBoardSignals.mockReturnValue(throwError(() => new Error('500')));
      const c = create();
      lastFixture.detectChanges();
      expect(c.loadFailed()).toBe(false);
      expect(c.boardTickets().length).toBe(3);
      expect(c.boardTickets().every((t) => t.signals === undefined)).toBe(true);
      expect((lastFixture.nativeElement as HTMLElement).querySelectorAll('app-kanban-card').length).toBeGreaterThan(0);
      expect(logged).toHaveBeenCalled();
      logged.mockRestore();
    });

    it('flags loadFailed and leaves the board empty when loading fails', () => {
      getBoard.mockReturnValue(throwError(() => new Error('boom')));
      const c = create();
      expect(c.loadFailed()).toBe(true);
      expect(c.stages()).toEqual([]);
      expect(c.boardTickets()).toEqual([]);
    });

    it('is loading (showing a board skeleton) until the first load settles, then clears', () => {
      const board = new Subject<Ticket[]>();
      getBoard.mockReturnValue(board);
      const c = create();
      lastFixture.detectChanges();
      expect(c.loading()).toBe(true);
      const el = lastFixture.nativeElement as HTMLElement;
      expect(el.querySelector('[aria-busy="true"][aria-label="Loading board"] app-skeleton')).not.toBeNull();
      expect(el.querySelector('app-kanban-column')).toBeNull();
      board.next([]);
      board.complete();
      lastFixture.detectChanges();
      expect(c.loading()).toBe(false);
      expect(el.querySelector('[aria-busy="true"]')).toBeNull();
    });

    it('clears loading when the load fails', () => {
      getBoard.mockReturnValue(throwError(() => new Error('boom')));
      expect(create().loading()).toBe(false);
    });

    it('falls back to an empty template list when templates fail', () => {
      templatesList.mockReturnValue(throwError(() => new Error('403')));
      expect(create().emailTemplates()).toEqual([]);
    });

    it('loads email templates', () => {
      const templates = [{ id: 'e1' }] as unknown as EmailTemplate[];
      templatesList.mockReturnValue(of(templates));
      expect(create().emailTemplates()).toBe(templates);
    });

    it('ticketsFor returns the tickets in a stage, and unmapped narrowly collects only a '
      + 'stage removed from the SELECTED pipeline (not a job on another pipeline entirely)', () => {
      const c = create();
      expect(c.ticketsFor('applied').map((t) => t.id)).toEqual(['1', '2']);
      expect(c.ticketsFor('interview')).toEqual([]);
      // Ticket '3' sits on stage 'gone', which isn't a stage of the selected (default, p1)
      // pipeline at all — that's the narrower, still-correct meaning of Unmapped.
      expect(c.unmappedTickets().map((t) => t.id)).toEqual(['3']);
    });

    it('stageName resolves names and falls back to Unmapped', () => {
      const c = create();
      expect(c.stageName('interview')).toBe('Stage interview');
      expect(c.stageName('nope')).toBe('Unmapped');
    });

    it('daysInStage counts whole days and tolerates invalid dates', () => {
      vi.useFakeTimers({ toFake: ['Date'] });
      try {
        vi.setSystemTime(new Date('2026-09-11T12:00:00Z'));
        const c = create();
        const base = c.boardTickets()[0];
        expect(c.daysInStage(base)).toBe(10);
        expect(c.daysInStage({ ...base, currentStageEnteredAt: 'garbage' })).toBe(0);
        expect(c.daysInStage({ ...base, currentStageEnteredAt: '2027-01-01T00:00:00Z' })).toBe(0);
      } finally {
        vi.useRealTimers();
      }
    });
  });

  describe('filtering', () => {
    it('shows every ticket when no assignee is toggled', () => {
      const c = create();
      expect(c.selectedAssigneeIds().size).toBe(0);
      expect(c.filteredTickets()).toHaveLength(3);
    });

    it('toggling an assignee filters to their tickets, toggling again clears it', () => {
      const c = create();
      c.toggleAssignee('u1');
      expect(c.isAssigneeSelected('u1')).toBe(true);
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1']);
      c.toggleAssignee('u1');
      expect(c.isAssigneeSelected('u1')).toBe(false);
      expect(c.filteredTickets()).toHaveLength(3);
    });

    it('combines several toggled assignees (union), still excluding unassigned tickets', () => {
      getBoard.mockReturnValue(
        of([
          ticket('1', { assignedToUserId: 'u1' }),
          ticket('2', { assignedToUserId: 'u2' }),
          ticket('3'),
        ]),
      );
      const c = create();
      c.toggleAssignee('u1');
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1']);
      c.toggleAssignee('u2');
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1', '2']);
      c.toggleAssignee('u1');
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['2']);
    });

    it('the Unassigned pseudo-user filters to tickets with no assignee and combines with users', () => {
      const c = create();
      expect(c.hasUnassigned()).toBe(true);
      c.toggleAssignee(c.unassignedFilterId);
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['2', '3']);
      c.toggleAssignee('u1');
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1', '2', '3']);
      c.toggleAssignee(c.unassignedFilterId);
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1']);
    });

    it('hasUnassigned is false when every ticket has an assignee', () => {
      getBoard.mockReturnValue(of([ticket('1', { assignedToUserId: 'u1' })]));
      expect(create().hasUnassigned()).toBe(false);
    });

    it('collapses avatars beyond the cap into +N, keeping toggled-on users visible', () => {
      const many = Array.from({ length: 10 }, (_, i) => ticket(String(i + 1), { assignedToUserId: 'x' + i }));
      getBoard.mockReturnValue(of(many));
      const c = create();
      expect(c.assignees()).toHaveLength(10);
      expect(c.visibleAssignees()).toHaveLength(8);
      expect(c.hiddenAssigneeCount()).toBe(2);
      c.toggleAssigneesExpanded();
      expect(c.visibleAssignees()).toHaveLength(10);
      expect(c.hiddenAssigneeCount()).toBe(0);
      c.toggleAssigneesExpanded();
      const hidden = c.assignees().find((a) => !c.visibleAssignees().includes(a))!;
      c.toggleAssignee(hidden.id);
      expect(c.visibleAssignees().map((a) => a.id)).toContain(hidden.id);
    });

    it('gives each assignee a different colour, matching the one on their cards', () => {
      const many = Array.from({ length: 6 }, (_, i) => ticket(String(i + 1), { assignedToUserId: 'x' + i }));
      getBoard.mockReturnValue(of(many));
      const c = create();
      expect(new Set(c.assignees().map((a) => a.color)).size).toBe(6);
      for (const a of c.assignees()) {
        const card = c.boardTickets().find((t) => t.assignedToUserId === a.id)!;
        expect(card.assigneeColor).toBe(a.color);
      }
    });

    it('lists assignees sorted by name with initials and a stable colour', () => {
      getBoard.mockReturnValue(
        of([ticket('1', { assignedToUserId: 'u1' }), ticket('2', { assignedToUserId: 'u2' })]),
      );
      const c = create();
      const list = c.assignees();
      expect(list.map((a) => a.initials)).toEqual(['BT', 'UU']);
      expect(list.every((a) => /^#[0-9a-f]{6}$/.test(a.color))).toBe(true);
    });

    it('searches candidate name and role title case-insensitively, ignoring surrounding space', () => {
      const c = create();
      c.searchTerm.set('  ALICE ');
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1']);
      c.searchTerm.set('engineer');
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1', '3']);
      c.searchTerm.set('zzz');
      expect(c.filteredTickets()).toEqual([]);
    });

    it('onSearch reads the input value', () => {
      const c = create();
      c.onSearch({ target: { value: 'bob' } } as unknown as Event);
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['2']);
    });

    it('toggleFlaggedOnly narrows to integrity-flagged tickets', () => {
      const c = create();
      c.toggleFlaggedOnly();
      expect(c.showFlaggedOnly()).toBe(true);
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1']);
      c.toggleFlaggedOnly();
      expect(c.filteredTickets()).toHaveLength(3);
    });

    it('combines filters with AND', () => {
      const c = create();
      c.toggleAssignee('u1');
      c.searchTerm.set('bob');
      expect(c.filteredTickets()).toEqual([]);
    });
  });

  describe('pipeline tabs', () => {
    it('defaults to the isDefault pipeline\'s columns on load', () => {
      const c = create();
      expect(c.selectedPipelineId()).toBe('p1');
      expect(c.stages()).toEqual(stages);
      expect(c.pipelines()).toEqual(pipelines);
    });

    it('falls back to the first pipeline when none is marked default', () => {
      pipelineList.mockReturnValue(
        of([{ ...defaultPipeline, isDefault: false }, { ...otherPipeline, isDefault: false }]),
      );
      const c = create();
      expect(c.selectedPipelineId()).toBe('p1');
    });

    it('selecting another pipeline swaps stages() and excludes tickets whose job sits on a '
      + 'different pipeline entirely from filteredTickets() (they are not shown as Unmapped)', () => {
      // Put ticket 2's job on the other (p2) pipeline, and give it a stage that pipeline
      // actually has, so it would show as a normal (non-Unmapped) card once p2 is selected.
      jobPipelineIds['j2'] = 'p2';
      getBoard.mockReturnValue(
        of([
          ticket('1', { assignedToUserId: 'u1', integrityFlagged: true }),
          ticket('2', { currentStageId: 'other-applied' }),
          ticket('3', { currentStageId: 'gone' }),
        ]),
      );
      const c = create();

      // Still on the default pipeline: ticket 1 and ticket 3 (job on p1) both match the
      // pipeline filter; ticket 2 (job on p2) doesn't match and isn't Unmapped either -- it's
      // simply not on this pipeline at all. Ticket 3 additionally falls into unmappedTickets()
      // since its stage ('gone') isn't one of p1's own stages.
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['1', '3']);
      expect(c.unmappedTickets().map((t) => t.id)).toEqual(['3']);

      c.selectPipeline('p2');
      expect(c.stages()).toEqual(otherStages);
      // Now only ticket 2 (job on p2) matches; tickets 1 and 3 (job on p1) are excluded
      // entirely, not shown in an Unmapped column under this tab.
      expect(c.filteredTickets().map((t) => t.id)).toEqual(['2']);
      expect(c.unmappedTickets()).toEqual([]);
    });

    it('a ticket on the SELECTED pipeline whose stage the pipeline no longer has still falls '
      + 'into unmappedTickets() (the narrower, still-correct Unmapped meaning)', () => {
      const c = create();
      expect(c.selectedPipelineId()).toBe('p1');
      // Ticket 3 (job j3 -> p1, the selected pipeline) sits on stage 'gone', which p1 doesn't
      // have — a stage removed from the pipeline since, not a job on another pipeline.
      expect(c.unmappedTickets().map((t) => t.id)).toEqual(['3']);
    });
  });

  describe('deep link and detail panel', () => {
    it('auto-opens the deep-linked ticket once loaded', () => {
      deepLinkTicketId = '2';
      const c = create();
      expect(c.selectedTicket()?.id).toBe('2');
      expect(c.openedViaDeepLink()).toBe(true);
      c.closeTicketDetail();
      expect(c.selectedTicket()).toBeNull();
      expect(c.openedViaDeepLink()).toBe(false);
    });

    it('toasts when the deep-linked ticket is not visible', () => {
      deepLinkTicketId = 'missing';
      const c = create();
      expect(c.selectedTicket()).toBeNull();
      expect(toastError).toHaveBeenCalledTimes(1);
    });

    it('reads a scheduling request from the Calendar and clears it on close and open', () => {
      deepLinkTicketId = '2';
      queryExtra = { schedule: 'panel', date: '2026-10-20' };
      const c = create();
      expect(c.scheduleRequest()).toEqual({ mode: 'panel', date: '2026-10-20' });
      c.closeTicketDetail();
      expect(c.scheduleRequest()).toBeNull();
    });

    it('ignores a malformed scheduling request', () => {
      queryExtra = { schedule: 'panel', date: 'soon' };
      const c = create();
      expect(c.scheduleRequest()).toBeNull();
    });

    it('openTicket is a normal (non-deep-link) open', () => {
      const c = create();
      c.openTicket(c.boardTickets()[1]);
      expect(c.selectedTicket()?.id).toBe('2');
      expect(c.openedViaDeepLink()).toBe(false);
    });

    it('onTicketSaved merges the update and keeps the panel open on the refreshed ticket', () => {
      const c = create();
      c.openTicket(c.boardTickets()[0]);
      c.onTicketSaved(ticket('1', { title: 'renamed', assignedToUserId: 'u1' }));
      expect(c.boardTickets()[0].title).toBe('renamed');
      expect(c.selectedTicket()?.id).toBe('1');
      expect(c.selectedTicket()?.title).toBe('renamed');
      c.closeTicketDetail();
      expect(c.selectedTicket()).toBeNull();
    });
  });

  describe('credential readiness on the way to the offer stage (Chunk 53a)', () => {
    const withOfferStage = () =>
      pipelineList.mockReturnValue(
        of([{ ...defaultPipeline, stages: [...stages, stage('offer', StageKindConstants.Active, 4, { milestone: StageMilestone.Offer })] }, otherPipeline]),
      );
    const notReady = {
      required: 3,
      satisfied: 1,
      missing: [
        { typeId: 'a', name: 'BLS', reason: CredentialReadinessReasonConstants.Missing },
        { typeId: 'b', name: 'TB test', reason: CredentialReadinessReasonConstants.Expired },
      ],
    };

    it('asks first, names what is missing, and moves only after "Move anyway"', async () => {
      withOfferStage();
      getBoardSignals.mockReturnValue(of([signalsFor('1', { readiness: notReady })]));
      const c = create();
      const confirm = TestBed.inject(ConfirmService);

      c.onTicketDropped(drop(c.boardTickets()[0], 'offer'));

      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe('applied');
      const pending = confirm.pending()!;
      expect(pending.options.message).toContain('Alice Smith: 1 of 3 ready. BLS (missing), TB test (expired)');
      expect(pending.options.confirmLabel).toBe('Move anyway');
      confirm.resolve(true);
      await Promise.resolve();
      expect(moveStage).toHaveBeenCalledWith('1', 'offer', undefined, undefined);
    });

    it('cancelling leaves the card where it was', async () => {
      withOfferStage();
      getBoardSignals.mockReturnValue(of([signalsFor('1', { readiness: notReady })]));
      const c = create();
      const confirm = TestBed.inject(ConfirmService);
      c.onTicketDropped(drop(c.boardTickets()[0], 'offer'));
      confirm.resolve(false);
      await Promise.resolve();
      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe('applied');
    });

    it('moves straight away when everything is ready, there are no requirements, or the target is not the offer stage', () => {
      withOfferStage();
      getBoardSignals.mockReturnValue(of([signalsFor('1', { readiness: { required: 2, satisfied: 2, missing: [] } }), signalsFor('2', { readiness: null })]));
      const c = create();
      const confirm = TestBed.inject(ConfirmService);
      c.onTicketDropped(drop(c.boardTickets()[0], 'offer'));
      c.onTicketDropped(drop(c.boardTickets()[1], 'offer'));
      expect(moveStage).toHaveBeenCalledTimes(2);
      expect(confirm.pending()).toBeNull();
    });

    it('does not ask for a not-ready card going to a stage that is not the offer stage', () => {
      withOfferStage();
      getBoardSignals.mockReturnValue(of([signalsFor('1', { readiness: notReady })]));
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(moveStage).toHaveBeenCalledWith('1', 'interview', undefined, undefined);
    });
  });

  describe('the Submitted-to-client stage (Chunk 58a)', () => {
    const withSubmittedStage = () =>
      pipelineList.mockReturnValue(
        of([{ ...defaultPipeline, stages: [...stages, stage('submitted', StageKindConstants.Active, 4, { milestone: StageMilestone.ClientSubmitted })] }, otherPipeline]),
      );
    const details = { clientContactId: 'cc1', note: 'Strong ICU background' };

    it('holds the card until the dialog says who it goes to, then moves carrying the details', () => {
      withSubmittedStage();
      const c = create();

      c.onTicketDropped(drop(c.boardTickets()[0], 'submitted'));

      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe('applied');
      expect(c.pendingSubmittal()?.targetStageId).toBe('submitted');
      c.confirmPendingSubmittal(details);
      expect(c.pendingSubmittal()).toBeNull();
      expect(moveStage).toHaveBeenCalledWith('1', 'submitted', undefined, undefined, details);
      expect(stageOf(c, '1')).toBe('submitted');
    });

    it('cancelling the dialog leaves the card where it was', () => {
      withSubmittedStage();
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'submitted'));
      c.cancelPendingSubmittal();
      expect(c.pendingSubmittal()).toBeNull();
      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe('applied');
    });

    it('asks about missing credentials first, and only after "Move anyway" opens the dialog', async () => {
      withSubmittedStage();
      getBoardSignals.mockReturnValue(of([signalsFor('1', { readiness: { required: 2, satisfied: 1, missing: [{ typeId: 'a', name: 'BLS', reason: CredentialReadinessReasonConstants.Missing }] } })]));
      const c = create();
      const confirm = TestBed.inject(ConfirmService);

      c.onTicketDropped(drop(c.boardTickets()[0], 'submitted'));
      expect(confirm.pending()!.options.message).toContain('BLS (missing)');
      expect(c.pendingSubmittal()).toBeNull();
      confirm.resolve(true);
      await Promise.resolve();

      expect(c.pendingSubmittal()?.targetStageId).toBe('submitted');
      expect(moveStage).not.toHaveBeenCalled();
    });

    it('a move to any other stage does not open the dialog', () => {
      withSubmittedStage();
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(c.pendingSubmittal()).toBeNull();
      expect(moveStage).toHaveBeenCalledWith('1', 'interview', undefined, undefined);
    });
  });

  describe('drag and drop', () => {
    it('ignores drops on the same stage, on Unmapped, or with no ticket', () => {
      const c = create();
      const t = c.boardTickets()[0];
      c.onTicketDropped(drop(t, 'applied'));
      c.onTicketDropped(drop(t, 'unmapped'));
      c.onTicketDropped({ item: { data: undefined }, container: { id: 'interview' } } as never);
      expect(moveStage).not.toHaveBeenCalled();
      expect(c.pendingStageMove()).toBeNull();
    });

    it('moves optimistically to an Active stage and takes the server timestamp', () => {
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(moveStage).toHaveBeenCalledWith('1', 'interview', undefined, undefined);
      expect(stageOf(c, '1')).toBe('interview');
      expect(c.boardTickets()[0].currentStageEnteredAt).toBe('2026-09-20T00:00:00Z');
    });

    it('re-fetches the signals after a successful move (and not after a failed one)', () => {
      const c = create();
      expect(getBoardSignals).toHaveBeenCalledTimes(1);
      getBoardSignals.mockReturnValue(of([signalsFor('1', { daysInStage: 0, noteCount: 7 })]));
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(getBoardSignals).toHaveBeenCalledTimes(2);
      expect(c.boardTickets().find((t) => t.id === '1')?.signals?.noteCount).toBe(7);

      moveStage.mockReturnValue(throwError(() => ({ status: 400 })));
      c.onTicketDropped(drop(c.boardTickets()[1], 'interview'));
      expect(getBoardSignals).toHaveBeenCalledTimes(2);
    });

    it('keeps the earlier signals when the post-move refresh fails', () => {
      const logged = vi.spyOn(console, 'error').mockImplementation(() => undefined);
      const c = create();
      getBoardSignals.mockReturnValue(throwError(() => new Error('500')));
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(c.boardTickets().find((t) => t.id === '1')?.signals?.noteCount).toBe(2);
      logged.mockRestore();
    });

    it('reverts the card and toasts the server message when the move fails', () => {
      moveStage.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Blocked by rule' } })));
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(stageOf(c, '1')).toBe('applied');
      expect(c.boardTickets()[0].currentStageEnteredAt).toBe('2026-09-01T00:00:00Z');
      expect(toastError).toHaveBeenCalledWith('Blocked by rule');
    });

    it('reverts the card and toasts the Do Not Return message when a move or submit is refused (422 do_not_return)', () => {
      const message = "Do Not Return at St. Mary's (facility), set 2026-09-12.";
      moveStage.mockReturnValue(throwError(() => ({ status: 422, error: { code: 'do_not_return', message } })));
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(stageOf(c, '1')).toBe('applied');
      expect(toastError).toHaveBeenCalledWith(message);
    });

    it('uses a fallback toast naming the candidate and stage when the error has no message', () => {
      moveStage.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(toastError).toHaveBeenCalledWith(
        "Couldn't move Alice Smith to Stage interview. Change reverted.",
      );
    });

    it.each([
      ['rejected', StageKindConstants.Rejected],
      ['withdrawn', StageKindConstants.Withdrawn],
    ])('holds a move to %s until confirmed', (stageId, kind) => {
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], stageId));
      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe('applied');
      expect(c.pendingStageMove()).toMatchObject({ targetStageId: stageId, stageKind: kind });

      c.confirmPendingStageMove('reason-1');
      expect(c.pendingStageMove()).toBeNull();
      expect(moveStage).toHaveBeenCalledWith('1', stageId, undefined, 'reason-1');
      expect(stageOf(c, '1')).toBe(stageId);
    });

    it('a Withdrawn move can be confirmed without a reason', () => {
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'withdrawn'));
      c.confirmPendingStageMove(undefined);
      expect(moveStage).toHaveBeenCalledWith('1', 'withdrawn', undefined, undefined);
    });

    it('cancelling a held move leaves the card untouched', () => {
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'rejected'));
      c.cancelPendingStageMove();
      expect(c.pendingStageMove()).toBeNull();
      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe('applied');
    });

    it('confirming with nothing pending does nothing', () => {
      const c = create();
      c.confirmPendingStageMove('r');
      expect(moveStage).not.toHaveBeenCalled();
    });
  });

  describe('selection mode and bulk move', () => {
    it('toggles selection mode and resets bulk state', () => {
      const c = create();
      c.toggleSelectionMode();
      expect(c.selectionMode()).toBe(true);
      c.toggleTicketSelection('1');
      c.bulkTargetStageId.set('interview');
      c.bulkEmailTemplateId.set('e1');
      c.bulkResults.set([]);
      c.toggleSelectionMode();
      expect(c.selectionMode()).toBe(false);
      expect(c.selectedCount()).toBe(0);
      expect(c.bulkResults()).toBeNull();
      expect(c.bulkTargetStageId()).toBe('');
      expect(c.bulkEmailTemplateId()).toBe('');
    });

    it('toggles and clears ticket selection', () => {
      const c = create();
      c.toggleTicketSelection('1');
      c.toggleTicketSelection('2');
      expect(c.selectedCount()).toBe(2);
      c.toggleTicketSelection('1');
      expect([...c.selectedTicketIds()]).toEqual(['2']);
      c.clearSelection();
      expect(c.selectedCount()).toBe(0);
    });

    it('overBulkCap flips above the 200-item cap', () => {
      const c = create();
      c.selectedTicketIds.set(new Set(Array.from({ length: 200 }, (_, i) => 'x' + i)));
      expect(c.overBulkCap()).toBe(false);
      c.toggleTicketSelection('extra');
      expect(c.overBulkCap()).toBe(true);
    });

    describe('Compare candidates (Chunk 63f)', () => {
      function withJobs() {
        getBoard.mockReturnValue(of([ticket('1', { jobId: 'jx' }), ticket('2', { jobId: 'jx' }), ticket('3', { jobId: 'jx' }), ticket('4', { jobId: 'jx' }), ticket('5', { jobId: 'jy' })]));
        return create();
      }

      it('is allowed for two to four cards of the same job', () => {
        const c = withJobs();
        c.selectedTicketIds.set(new Set(['1', '2']));
        expect(c.compareCheck().ok).toBe(true);
        c.selectedTicketIds.set(new Set(['1', '2', '3']));
        expect(c.compareCheck().ok).toBe(true);
        c.selectedTicketIds.set(new Set(['1', '2', '3', '4']));
        expect(c.compareCheck().ok).toBe(true);
      });

      it('says in words why it is not allowed: too few, too many, other jobs', () => {
        const c = withJobs();
        c.selectedTicketIds.set(new Set(['1']));
        expect(c.compareCheck()).toEqual({ ok: false, hint: 'Compare needs 2 to 4 cards.' });
        c.selectedTicketIds.set(new Set(['1', '2', '3', '4', '6']));
        expect(c.compareCheck()).toEqual({ ok: false, hint: 'Compare needs 2 to 4 cards.' });
        c.selectedTicketIds.set(new Set(['1', '5']));
        expect(c.compareCheck()).toEqual({ ok: false, hint: 'Compare needs cards from the same job.' });
      });

      it('opens the dialog for the selected cards', () => {
        const c = withJobs();
        c.selectedTicketIds.set(new Set(['1', '2']));
        c.compareOpen.set(true);
        lastFixture.detectChanges();
        expect(compare).toHaveBeenCalledWith(['1', '2']);
      });
    });

    it('reads bulk pickers from change events', () => {
      const c = create();
      c.onBulkTargetStageChange({ target: { value: 'interview' } } as unknown as Event);
      c.onBulkEmailTemplateChange({ target: { value: 'e1' } } as unknown as Event);
      expect(c.bulkTargetStageId()).toBe('interview');
      expect(c.bulkEmailTemplateId()).toBe('e1');
    });

    it.each([
      ['no target stage', '', ['1']],
      ['no selection', 'interview', []],
    ])('onBulkMoveClick does nothing with %s', (_label, target, selected) => {
      const c = create();
      c.bulkTargetStageId.set(target);
      c.selectedTicketIds.set(new Set(selected));
      c.onBulkMoveClick();
      expect(bulkMoveStage).not.toHaveBeenCalled();
      expect(c.pendingBulkOutcome()).toBeNull();
    });

    it('onBulkMoveClick does nothing over the cap or while already moving', () => {
      const c = create();
      c.bulkTargetStageId.set('interview');
      c.selectedTicketIds.set(new Set(Array.from({ length: 201 }, (_, i) => 'x' + i)));
      c.onBulkMoveClick();
      c.selectedTicketIds.set(new Set(['1']));
      c.bulkMoving.set(true);
      c.onBulkMoveClick();
      expect(bulkMoveStage).not.toHaveBeenCalled();
    });

    it('moves to an Active stage immediately, reports counts, resets selection and reloads', () => {
      const results: BulkActionResult[] = [
        { itemId: '1', succeeded: true },
        { itemId: '2', succeeded: false, error: 'Denied' },
      ];
      bulkMoveStage.mockReturnValue(of(results));
      const c = create();
      getBoard.mockClear();
      getBoardSignals.mockClear();
      c.toggleSelectionMode();
      c.toggleTicketSelection('1');
      c.toggleTicketSelection('2');
      c.bulkTargetStageId.set('interview');
      c.bulkEmailTemplateId.set('e1');
      c.onBulkMoveClick();

      expect(bulkMoveStage).toHaveBeenCalledWith({
        ticketIds: ['1', '2'],
        toStageId: 'interview',
        outcomeReasonId: undefined,
        emailTemplateId: 'e1',
      });
      expect(c.bulkResults()).toBe(results);
      expect(c.succeededCount(results)).toBe(1);
      expect(c.failedCount(results)).toBe(1);
      expect(c.bulkMoving()).toBe(false);
      expect(c.selectedCount()).toBe(0);
      expect(c.bulkTargetStageId()).toBe('');
      expect(getBoard).toHaveBeenCalledTimes(1);
      expect(getBoardSignals).toHaveBeenCalledTimes(1); // signals re-fetched with the board
      expect(c.bulkResultName('1')).toBe('Alice Smith');
      expect(c.bulkResultName('unknown-id')).toBe('unknown-id');
      c.dismissBulkResults();
      expect(c.bulkResults()).toBeNull();
    });

    it('omits emailTemplateId when none is chosen', () => {
      bulkMoveStage.mockReturnValue(of([]));
      const c = create();
      c.toggleTicketSelection('1');
      c.bulkTargetStageId.set('interview');
      c.onBulkMoveClick();
      expect(bulkMoveStage.mock.calls[0][0].emailTemplateId).toBeUndefined();
    });

    it('holds a bulk move to a Rejected stage until the outcome prompt is confirmed', () => {
      bulkMoveStage.mockReturnValue(of([]));
      const c = create();
      c.toggleTicketSelection('1');
      c.bulkTargetStageId.set('rejected');
      c.onBulkMoveClick();
      expect(c.pendingBulkOutcome()).toEqual({ stageKind: StageKindConstants.Rejected });
      expect(bulkMoveStage).not.toHaveBeenCalled();

      c.confirmBulkOutcome('reason-9');
      expect(c.pendingBulkOutcome()).toBeNull();
      expect(bulkMoveStage.mock.calls[0][0]).toMatchObject({
        ticketIds: ['1'],
        toStageId: 'rejected',
        outcomeReasonId: 'reason-9',
      });
    });

    it('cancelling the bulk outcome prompt makes no call and keeps the selection', () => {
      const c = create();
      c.toggleTicketSelection('1');
      c.bulkTargetStageId.set('withdrawn');
      c.onBulkMoveClick();
      expect(c.pendingBulkOutcome()).toEqual({ stageKind: StageKindConstants.Withdrawn });
      c.cancelBulkOutcome();
      expect(c.pendingBulkOutcome()).toBeNull();
      expect(bulkMoveStage).not.toHaveBeenCalled();
      expect(c.selectedCount()).toBe(1);
    });

    it('toasts and keeps the selection when the bulk call fails', () => {
      bulkMoveStage.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.toggleTicketSelection('1');
      c.bulkTargetStageId.set('interview');
      c.onBulkMoveClick();
      expect(toastError).toHaveBeenCalledWith("Couldn't move the selected tickets. Please try again.");
      expect(c.bulkMoving()).toBe(false);
      expect(c.selectedCount()).toBe(1);
      expect(c.bulkResults()).toBeNull();
    });
  });

  describe('card density', () => {
    afterEach(() => localStorage.removeItem('hirehub.board.density'));

    it('defaults to detailed and remembers the choice per viewer', () => {
      localStorage.removeItem('hirehub.board.density');
      const c = create();
      expect(c.density()).toBe('detailed');
      c.setDensity('compact');
      expect(c.density()).toBe('compact');
      expect(localStorage.getItem('hirehub.board.density')).toBe('compact');
    });

    it('restores a stored compact choice on load', () => {
      localStorage.setItem('hirehub.board.density', 'compact');
      expect(create().density()).toBe('compact');
    });

    it('survives storage that throws (still switches, never errors)', () => {
      const get = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
        throw new Error('blocked');
      });
      const set = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new Error('blocked');
      });
      const c = create();
      expect(c.density()).toBe('detailed');
      expect(() => c.setDensity('compact')).not.toThrow();
      expect(c.density()).toBe('compact');
      get.mockRestore();
      set.mockRestore();
    });

    it('the toolbar toggle switches the cards to compact', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(el.querySelector('.kanban-card--compact')).toBeNull();
      const compactButton = [...el.querySelectorAll('.board-page__density button')].find(
        (b) => b.textContent?.trim() === 'Compact',
      ) as HTMLButtonElement;
      compactButton.click();
      lastFixture.detectChanges();
      expect(c.density()).toBe('compact');
      expect(compactButton.getAttribute('aria-pressed')).toBe('true');
      expect(el.querySelector('.kanban-card--compact')).not.toBeNull();
    });

    it('shows a legend that spells out every stage-time colour', () => {
      create();
      lastFixture.detectChanges();
      const text = (lastFixture.nativeElement as HTMLElement).querySelector('app-card-colour-legend')?.textContent ?? '';
      for (const word of ['Within target', 'At target', 'Over target', 'No target']) expect(text).toContain(word);
    });
  });

  describe('card colour modes (Chunk 52d)', () => {
    const settings = (over: Partial<BoardColourSettings> = {}): BoardColourSettings => ({
      colorMode: BoardCardColorModeConstants.StageTime,
      pills: null,
      rules: [],
      ...over,
    });
    const rule = { id: 'r1', savedViewId: 'v1', savedViewName: 'Night shift', colorKey: 'rose', ordinal: 0 };
    const byId = (c: BoardComponent, id: string) => c.boardTickets().find((t) => t.id === id)!;

    it('colours by time in stage by default: cards carry no colour and the legend spells out the stage colours', () => {
      const c = create();
      lastFixture.detectChanges();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.StageTime);
      expect(c.boardTickets().every((t) => !t.colour)).toBe(true);
      expect(c.legend().title).toBe('Time in stage');
    });

    it("uses the company's mode and hands every card its colour", () => {
      getBoardColourSettings.mockReturnValue(of(settings({ colorMode: BoardCardColorModeConstants.Recruiter })));
      const c = create();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.Recruiter);
      expect(byId(c, '1').colour?.label).toBe('Uma User');
      expect(byId(c, '2').colour?.label).toBe('Unassigned');
      expect(c.legend().items.map((i) => i.label)).toEqual(['Uma User', 'Unassigned']);
    });

    it("passes the company's pill layout to every card in the card's own ids", () => {
      getBoardColourSettings.mockReturnValue(
        of(settings({ pills: [BoardCardPillConstants.Tags, BoardCardPillConstants.StartDate] })),
      );
      const c = create();
      expect(byId(c, '1').pillLayout).toEqual(['tags', 'start-date']);
    });

    it('the viewer can pick their own mode: it applies at once, is remembered, and can be reset to the company default', () => {
      const c = create();
      c.setColourMode(BoardCardColorModeConstants.Source);
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.Source);
      expect(byId(c, '1').colour?.label).toBe('Direct');
      expect(localStorage.getItem('hirehub.board.colour-mode')).toBe('Source');
      expect(c.hasColourOverride()).toBe(true);
      c.resetColourMode();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.StageTime);
      expect(localStorage.getItem('hirehub.board.colour-mode')).toBeNull();
      expect(c.hasColourOverride()).toBe(false);
    });

    it("picking the company's own mode is the same as having no choice", () => {
      const c = create();
      c.setColourMode(BoardCardColorModeConstants.StageTime);
      expect(c.hasColourOverride()).toBe(false);
    });

    it('starts from a remembered choice and sends it with the signals call', () => {
      localStorage.setItem('hirehub.board.colour-mode', 'Specialty');
      const c = create();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.Specialty);
      expect(getBoardSignals).toHaveBeenCalledWith(BoardCardColorModeConstants.Specialty, null, NO_SCOPE);
    });

    it('ignores a remembered value that is not a mode', () => {
      localStorage.setItem('hirehub.board.colour-mode', 'Sparkles');
      const c = create();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.StageTime);
    });

    it('still works when storage throws: the choice applies for the page view', () => {
      const set = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new Error('blocked');
      });
      const get = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
        throw new Error('blocked');
      });
      const c = create();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.StageTime);
      expect(() => c.setColourMode(BoardCardColorModeConstants.None)).not.toThrow();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.None);
      set.mockRestore();
      get.mockRestore();
    });

    it('switching to Rules re-reads the signals with the mode; other modes do not', () => {
      getBoardColourSettings.mockReturnValue(of(settings({ rules: [rule] })));
      const c = create();
      getBoardSignals.mockClear();
      c.setColourMode(BoardCardColorModeConstants.Source);
      expect(getBoardSignals).not.toHaveBeenCalled();
      c.setColourMode(BoardCardColorModeConstants.Rules);
      expect(getBoardSignals).toHaveBeenCalledWith(BoardCardColorModeConstants.Rules, null, NO_SCOPE);
    });

    it('colours a card by the rule the server matched, and the legend lists every rule then "No rule matches"', () => {
      getBoardColourSettings.mockReturnValue(of(settings({ colorMode: BoardCardColorModeConstants.Rules, rules: [rule] })));
      getBoardSignals.mockReturnValue(of([signalsFor('1', { colorRuleId: 'r1' }), signalsFor('2')]));
      const c = create();
      expect(byId(c, '1').colour?.label).toBe('Night shift');
      expect(byId(c, '2').colour?.label).toBe('No rule matches');
      expect(c.legend().items.map((i) => i.label)).toEqual(['Night shift', 'No rule matches']);
    });

    it('offers the Rules choice only when there are rules', () => {
      const c = create();
      expect(c.visibleColourModes()).not.toContain(BoardCardColorModeConstants.Rules);
      TestBed.resetTestingModule();
      getBoardColourSettings.mockReturnValue(of(settings({ rules: [rule] })));
      const withRules = create();
      expect(withRules.visibleColourModes()).toContain(BoardCardColorModeConstants.Rules);
    });

    it('falls back to time in stage, and logs it, when the settings call fails', () => {
      const logged = vi.spyOn(console, 'error').mockImplementation(() => undefined);
      getBoardColourSettings.mockReturnValue(throwError(() => new Error('500')));
      const c = create();
      expect(c.loadFailed()).toBe(false);
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.StageTime);
      expect(c.boardTickets().length).toBe(3);
      expect(logged).toHaveBeenCalled();
      logged.mockRestore();
    });

    it('hides the legend in None mode and renders the Colour by chips with aria-pressed', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      const chips = [...el.querySelectorAll('.board-page__colour-by button')] as HTMLButtonElement[];
      const none = chips.find((b) => b.textContent?.trim() === 'None')!;
      none.click();
      lastFixture.detectChanges();
      expect(c.colourMode()).toBe(BoardCardColorModeConstants.None);
      expect(none.getAttribute('aria-pressed')).toBe('true');
      expect(el.querySelector('app-card-colour-legend .legend')).toBeNull();
      expect(el.querySelector('.kanban-card--no-bar')).not.toBeNull();
    });
  });

  describe('permission gating', () => {
    const managerPermissions = [Permission.ViewCandidates, Permission.ViewKanbanBoard, Permission.MoveTicketStage];
    const buttonLabels = () =>
      Array.from((lastFixture.nativeElement as HTMLElement).querySelectorAll('button')).map((b) =>
        (b.textContent ?? '').trim(),
      );

    it('without MoveTicketStage: drops and bulk moves never call the API', () => {
      hasPermission.mockImplementation((p) => p === Permission.ViewKanbanBoard);
      const c = create();
      lastFixture.detectChanges();

      const t = c.boardTickets().find((x) => x.id === '1')!;
      c.onTicketDropped(drop(t, 'interview'));
      expect(moveStage).not.toHaveBeenCalled();
      expect(stageOf(c, '1')).toBe(t.currentStageId);

      c.selectedTicketIds.set(new Set(['1']));
      c.bulkTargetStageId.set('interview');
      c.onBulkMoveClick();
      expect(bulkMoveStage).not.toHaveBeenCalled();
    });

    it('without MoveTicketStage: Select tickets and Compare are there, the move controls and the email picker are not', () => {
      hasPermission.mockImplementation((p) => p === Permission.ViewKanbanBoard);
      getBoard.mockReturnValue(of([ticket('1', { jobId: 'jx' }), ticket('2', { jobId: 'jx' })]));
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(buttonLabels()).toContain('Select tickets');

      c.toggleSelectionMode();
      c.toggleTicketSelection('1');
      c.toggleTicketSelection('2');
      lastFixture.detectChanges();

      expect(el.querySelector('.board-page__bulk-bar')?.textContent).toContain('2 selected');
      expect(el.querySelector('.board-page__bulk-bar .board-page__bulk-select')).toBeNull();
      expect(el.querySelector('.board-page__bulk-bar')?.textContent).not.toContain('Move 2 ticket');
      expect(el.querySelector('[data-testid="board-add-hotlist"]')).toBeNull();
      const compare = el.querySelector('[data-testid="board-compare"]');
      expect(compare).not.toBeNull();
      expect(el.querySelector('[data-testid="board-compare-hint"]')).toBeNull();
    });

    it('without MoveTicketStage the grid still shows its checkboxes and the compare-only bar', () => {
      hasPermission.mockImplementation((p) => p === Permission.ViewKanbanBoard);
      const c = create();
      c.setViewMode('grid');
      c.onGridPageSelected({ ids: ['1', '2'], checked: true });
      lastFixture.detectChanges();
      const bar = (lastFixture.nativeElement as HTMLElement).querySelector('.board-page__bulk-bar');
      expect(bar?.textContent).toContain('2 selected');
      expect(bar?.querySelector('[data-testid="board-compare"]')).not.toBeNull();
      expect(bar?.querySelector('.board-page__bulk-select')).toBeNull();
    });

    it('with MoveTicketStage: the Select tickets button renders', () => {
      create();
      lastFixture.detectChanges();
      expect(buttonLabels()).toContain('Select tickets');
    });

    it('without EditCandidates: bulk move hides the email picker and never sends a template', () => {
      hasPermission.mockImplementation((p) => managerPermissions.includes(p));
      templatesList.mockReturnValue(of([{ id: 'e1', name: 'Intro', subject: 's', body: 'b' } as EmailTemplate]));
      bulkMoveStage.mockReturnValue(of([]));
      const c = create();
      c.toggleSelectionMode();
      c.toggleTicketSelection('1');
      lastFixture.detectChanges();
      expect((lastFixture.nativeElement as HTMLElement).textContent).not.toContain('Also email a template');

      c.bulkTargetStageId.set('interview');
      c.bulkEmailTemplateId.set('e1');
      c.onBulkMoveClick();
      expect(bulkMoveStage).toHaveBeenCalledWith(expect.objectContaining({ emailTemplateId: undefined }));
    });
  });

  describe('explain workflow', () => {
    const workflowModel = (transitions: WorkflowModel['transitions']): WorkflowModel => ({
      pipelineId: 'p1',
      pipelineName: 'Default',
      stages: stages as unknown as WorkflowModel['stages'],
      transitions,
    });
    const buttons = () =>
      Array.from((lastFixture.nativeElement as HTMLElement).querySelectorAll('.board-page__pipeline-tabs button:not(.hint__btn)'));

    it('shows the button after the pipeline chips when there are several pipelines', () => {
      create();
      lastFixture.detectChanges();
      const all = buttons();
      expect(all.map((b) => b.textContent?.trim())).toEqual(['Default', 'Engineering', 'Explain workflow']);
    });

    it('still shows the button when the tenant has a single pipeline (no chips)', () => {
      pipelineList.mockReturnValue(of([defaultPipeline]));
      create();
      lastFixture.detectChanges();
      expect(buttons().map((b) => b.textContent?.trim())).toEqual(['Explain workflow']);
    });

    it('does not show the button before a pipeline is selected (load failed)', () => {
      getBoard.mockReturnValue(throwError(() => new Error('boom')));
      create();
      lastFixture.detectChanges();
      expect(buttons()).toHaveLength(0);
    });

    it('opens and closes the workflow dialog for the selected pipeline', () => {
      workflowFn.mockReturnValue(of(workflowModel([])));
      const c = create();
      lastFixture.detectChanges();
      (buttons().find((b) => b.textContent?.includes('Explain workflow')) as HTMLButtonElement).click();
      lastFixture.detectChanges();
      expect(c.workflowOpen()).toBe(true);
      expect((lastFixture.nativeElement as HTMLElement).querySelector('app-workflow-dialog')).not.toBeNull();
      c.closeWorkflow();
      lastFixture.detectChanges();
      expect((lastFixture.nativeElement as HTMLElement).querySelector('app-workflow-dialog')).toBeNull();
    });

    it('isMoveAllowed never blocks while the workflow has not loaded', () => {
      const c = create();
      expect(c.isMoveAllowed('applied', 'interview')).toBe(true);
    });

    it('isMoveAllowed follows explicit transitions and null-from ("any Active stage") transitions', () => {
      workflowFn.mockReturnValue(
        of(
          workflowModel([
            { id: 't1', name: 'Advance', fromStageId: 'applied', toStageId: 'interview' },
            { id: 't2', name: 'Reject', fromStageId: null, toStageId: 'rejected' },
            { id: 't3', name: 'Reopen', fromStageId: 'rejected', toStageId: 'applied' },
          ]),
        ),
      );
      const c = create();
      expect(c.isMoveAllowed('applied', 'interview')).toBe(true);
      expect(c.isMoveAllowed('interview', 'applied')).toBe(false);
      expect(c.isMoveAllowed('applied', 'withdrawn')).toBe(false);
      // any-Active transition applies to every Active stage...
      expect(c.isMoveAllowed('applied', 'rejected')).toBe(true);
      expect(c.isMoveAllowed('interview', 'rejected')).toBe(true);
      // ...but not to a non-Active from-stage (withdrawn -> rejected)
      expect(c.isMoveAllowed('withdrawn', 'rejected')).toBe(false);
      expect(c.isMoveAllowed('rejected', 'applied')).toBe(true);
      // staying put and unmapped from-stages never block
      expect(c.isMoveAllowed('applied', 'applied')).toBe(true);
      expect(c.isMoveAllowed('gone', 'interview')).toBe(true);
    });

    it('canDropTicket gates the drop predicate but always allows the Unmapped lane id through', () => {
      workflowFn.mockReturnValue(of(workflowModel([])));
      const c = create();
      const t = c.boardTickets()[0];
      expect(c.canDropTicket(t, 'interview')).toBe(false);
      expect(c.canDropTicket(t, c.unmappedColumnId)).toBe(true);
    });

    it('fetches the workflow once per pipeline and again when switching pipeline', () => {
      workflowFn.mockReturnValue(of(workflowModel([])));
      const c = create();
      expect(workflowFn).toHaveBeenCalledTimes(1);
      expect(workflowFn).toHaveBeenLastCalledWith('p1');
      c.selectPipeline('p2');
      expect(workflowFn).toHaveBeenLastCalledWith('p2');
      c.selectPipeline('p1');
      expect(workflowFn).toHaveBeenCalledTimes(2);
    });

    it('still reverts the card and shows the server message when the API rejects a move', () => {
      moveStage.mockReturnValue(throwError(() => ({ status: 422, error: { message: 'Not allowed by workflow' } })));
      const c = create();
      c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
      expect(stageOf(c, '1')).toBe('applied');
      expect(toastError).toHaveBeenCalledWith('Not allowed by workflow');
    });
  });

  describe('blocking (Chunk 52c)', () => {
    const blockedSaved = (id: string, reason: string | null) =>
      ticket(id, { blockedReason: reason, blockedAt: reason ? '2026-09-30T10:00:00Z' : null });
    const request = (c: BoardComponent, id: string) => ({ ticket: c.boardTickets().find((t) => t.id === id)!, x: 10, y: 20 });
    const el = () => lastFixture.nativeElement as HTMLElement;

    it('canBlock follows EditCandidates only', () => {
      hasPermission.mockImplementation((p) => p === Permission.EditCandidates);
      expect(create().canBlock()).toBe(true);
      TestBed.resetTestingModule();
      hasPermission.mockImplementation((p) => p === Permission.MoveTicketStage);
      expect(create().canBlock()).toBe(false);
    });

    it('without EditCandidates there are no menu buttons and a menu request is ignored', () => {
      hasPermission.mockImplementation((p) => p !== Permission.EditCandidates);
      const c = create();
      lastFixture.detectChanges();
      expect(el().querySelector('.kanban-card__menu-btn')).toBeNull();
      c.onCardMenu(request(c, '1'));
      expect(c.cardMenu()).toBeNull();
    });

    it('with EditCandidates every card has a menu button', () => {
      create();
      lastFixture.detectChanges();
      expect(el().querySelectorAll('.kanban-card__menu-btn').length).toBeGreaterThan(0);
    });

    describe('the blocked-only toggle', () => {
      beforeEach(() => {
        getBoard.mockReturnValue(of([ticket('1', { blockedReason: 'Waiting on references' }), ticket('2'), ticket('3', { blockedReason: 'Visa' })]));
      });

      it('narrows the board to blocked cards and back', () => {
        const c = create();
        expect(c.filteredTickets()).toHaveLength(3);
        c.toggleBlockedOnly();
        expect(c.showBlockedOnly()).toBe(true);
        expect(c.filteredTickets().map((t) => t.id)).toEqual(['1', '3']);
        c.toggleBlockedOnly();
        expect(c.filteredTickets()).toHaveLength(3);
      });

      it('combines with the other filters (intersection)', () => {
        getBoard.mockReturnValue(
          of([ticket('1', { blockedReason: 'x', assignedToUserId: 'u1' }), ticket('2', { blockedReason: 'y' }), ticket('3', { assignedToUserId: 'u1' })]),
        );
        const c = create();
        c.toggleBlockedOnly();
        c.toggleAssignee('u1');
        expect(c.filteredTickets().map((t) => t.id)).toEqual(['1']);
      });

      it('is driven by the toolbar checkbox', () => {
        const c = create();
        lastFixture.detectChanges();
        const box = [...el().querySelectorAll('label')].find((l) => l.textContent?.includes('Blocked only'))!.querySelector('input')!;
        box.click();
        lastFixture.detectChanges();
        expect(c.showBlockedOnly()).toBe(true);
        expect(box.checked).toBe(true);
      });
    });

    describe('limit counts', () => {
      beforeEach(() => {
        pipelineList.mockReturnValue(
          of([
            {
              ...defaultPipeline,
              stages: [stage('applied', StageKindConstants.Active, 0, { maxTickets: 2, minTickets: 1 }), ...stages.slice(1)],
            },
            otherPipeline,
          ]),
        );
        getBoard.mockReturnValue(
          of([
            ticket('1', { assignedToUserId: 'u1', blockedReason: 'x' }),
            ticket('2'),
            ticket('3'),
            ticket('4', { currentStageId: 'interview' }),
          ]),
        );
      });

      it('counts the board own tickets per stage before any filter', () => {
        const c = create();
        expect(c.stageTotal('applied')).toBe(3);
        expect(c.stageTotal('interview')).toBe(1);
        expect(c.stageTotal('rejected')).toBe(0);
        c.toggleAssignee('u1');
        c.toggleBlockedOnly();
        c.searchTerm.set('zzz');
        expect(c.filteredTickets().length).toBeLessThan(4);
        expect(c.stageTotal('applied')).toBe(3);
      });

      it('shows the over-max state from the unfiltered count even while a filter hides the extra cards', () => {
        const c = create();
        c.toggleBlockedOnly();
        lastFixture.detectChanges();
        const header = el().querySelector('.kanban-column__header') as HTMLElement;
        expect(header.classList.contains('is-over')).toBe(true);
        expect(header.querySelector('.kanban-column__count')?.textContent?.trim()).toBe('3 / 2');
        expect(header.querySelector('.kanban-column__count')?.getAttribute('title')).toContain('3 in Stage applied, limit 2');
      });
    });

    describe('marking a card blocked', () => {
      it('opens the menu, then the reason dialog, and the menu closes', () => {
        const c = create();
        c.onCardMenu(request(c, '1'));
        lastFixture.detectChanges();
        expect(el().querySelector('app-card-menu')).not.toBeNull();
        c.startBlock();
        lastFixture.detectChanges();
        expect(c.cardMenu()).toBeNull();
        expect(el().querySelector('app-card-menu')).toBeNull();
        expect(el().querySelector('app-block-dialog')).not.toBeNull();
        expect(c.blockDialogTicket()?.id).toBe('1');
      });

      it('saves the reason, updates the card at once, refreshes signals and toasts', () => {
        block.mockReturnValue(of(blockedSaved('1', 'Waiting on references')));
        const c = create();
        c.onCardMenu(request(c, '1'));
        c.startBlock();
        const before = getBoardSignals.mock.calls.length;
        c.confirmBlock('Waiting on references');
        expect(block).toHaveBeenCalledWith('1', 'Waiting on references');
        const card = c.boardTickets().find((t) => t.id === '1')!;
        expect(card.blockedReason).toBe('Waiting on references');
        expect(card.signals?.isBlocked).toBe(true);
        expect(card.signals?.blockedReason).toBe('Waiting on references');
        expect(c.blockDialogTicket()).toBeNull();
        expect(c.blockSaving()).toBe(false);
        expect(getBoardSignals.mock.calls.length).toBe(before + 1);
        expect(toastSuccess).toHaveBeenCalledWith('Alice Smith marked as blocked.');
      });

      it('does not move the card: blocking keeps its stage', () => {
        block.mockReturnValue(of(blockedSaved('1', 'Waiting')));
        const c = create();
        c.onCardMenu(request(c, '1'));
        c.startBlock();
        c.confirmBlock('Waiting');
        expect(stageOf(c, '1')).toBe('applied');
        expect(moveStage).not.toHaveBeenCalled();
      });

      it('keeps the dialog open and toasts the server message when saving fails', () => {
        block.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Reason too short' } })));
        const c = create();
        c.onCardMenu(request(c, '1'));
        c.startBlock();
        c.confirmBlock('Waiting');
        expect(c.blockDialogTicket()).not.toBeNull();
        expect(c.blockSaving()).toBe(false);
        expect(toastError).toHaveBeenCalledWith('Reason too short');
        expect(c.boardTickets().find((t) => t.id === '1')?.blockedReason).toBeFalsy();
      });

      it('ignores a second confirm while one is in flight, and a confirm with no dialog open', () => {
        block.mockReturnValue(new Subject<Ticket>());
        const c = create();
        c.confirmBlock('nothing open');
        expect(block).not.toHaveBeenCalled();
        c.onCardMenu(request(c, '1'));
        c.startBlock();
        c.confirmBlock('Waiting');
        c.confirmBlock('Waiting');
        expect(block).toHaveBeenCalledTimes(1);
        expect(c.blockSaving()).toBe(true);
      });

      it('cancel closes the dialog without a request', () => {
        const c = create();
        c.onCardMenu(request(c, '1'));
        c.startBlock();
        c.cancelBlock();
        expect(c.blockDialogTicket()).toBeNull();
        expect(block).not.toHaveBeenCalled();
      });

      it('the dialog starts from the current reason when changing a block', () => {
        getBoard.mockReturnValue(of([ticket('1', { blockedReason: 'Old reason' })]));
        const c = create();
        c.onCardMenu(request(c, '1'));
        c.startBlock();
        lastFixture.detectChanges();
        expect((el().querySelector('app-block-dialog textarea') as HTMLTextAreaElement).value).toBe('Old reason');
      });
    });

    describe('clearing a block', () => {
      beforeEach(() => {
        getBoard.mockReturnValue(of([ticket('1', { blockedReason: 'Waiting on references' }), ticket('2')]));
        getBoardSignals.mockReturnValue(of([signalsFor('1', { isBlocked: true, blockedReason: 'Waiting on references' }), signalsFor('2')]));
      });

      it('the menu on a blocked card offers Clear blocked; choosing it unblocks in one call', () => {
        unblock.mockReturnValue(of(blockedSaved('1', null)));
        const c = create();
        c.onCardMenu(request(c, '1'));
        lastFixture.detectChanges();
        expect(el().querySelector('app-card-menu')?.textContent).toContain('Clear blocked');
        c.clearBlocked();
        expect(unblock).toHaveBeenCalledWith('1');
        const card = c.boardTickets().find((t) => t.id === '1')!;
        expect(card.blockedReason).toBeFalsy();
        expect(card.signals?.isBlocked).toBe(false);
        expect(c.cardMenu()).toBeNull();
        expect(toastSuccess).toHaveBeenCalledWith('Alice Smith is no longer blocked.');
      });

      it('toasts and keeps the card blocked when clearing fails', () => {
        unblock.mockReturnValue(throwError(() => ({ status: 500 })));
        const c = create();
        c.onCardMenu(request(c, '1'));
        c.clearBlocked();
        expect(toastError).toHaveBeenCalledWith("Couldn't clear the blocked flag on Alice Smith. Please try again.");
        expect(c.boardTickets().find((t) => t.id === '1')?.blockedReason).toBe('Waiting on references');
      });

      it('does nothing without an open menu', () => {
        const c = create();
        c.clearBlocked();
        expect(unblock).not.toHaveBeenCalled();
      });

      it('a blocked card stays blocked after a stage move (blocking does not clear on move)', () => {
        const c = create();
        c.onTicketDropped(drop(c.boardTickets().find((t) => t.id === '1')!, 'interview'));
        const card = c.boardTickets().find((t) => t.id === '1')!;
        expect(card.currentStageId).toBe('interview');
        expect(card.blockedReason).toBe('Waiting on references');
        expect(card.signals?.isBlocked).toBe(true);
      });
    });

    it('the ticket is the source of truth: stale signals cannot contradict a fresh block or clear', () => {
      getBoard.mockReturnValue(of([ticket('1', { blockedReason: 'From ticket' }), ticket('2')]));
      getBoardSignals.mockReturnValue(of([signalsFor('1', { isBlocked: false }), signalsFor('2', { isBlocked: true, blockedReason: 'stale' })]));
      const c = create();
      const byId = (id: string) => c.boardTickets().find((t) => t.id === id)!;
      expect(byId('1').signals?.isBlocked).toBe(true);
      expect(byId('1').signals?.blockedReason).toBe('From ticket');
      expect(byId('2').signals?.isBlocked).toBe(false);
      expect(byId('2').signals?.blockedReason).toBeNull();
    });
  });
  describe('quick filters, swimlanes and keyboard triage (Chunk 52e)', () => {
    const view = (id: string, name: string, over: Partial<SavedView> = {}): SavedView => ({
      id,
      name,
      ownerUserId: 'u1',
      shareScope: 'Private',
      subject: 'TicketBoard',
      ...over,
    });
    const press = (key: string, target: EventTarget = document, init: KeyboardEventInit = {}): void => {
      target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init }));
    };
    const pressAndRender = (key: string): void => {
      press(key);
      lastFixture.detectChanges();
    };
    const ids = (c: BoardComponent, lane: number) => c.boardLanes()[lane].tickets.map((t) => t.id);
    const clearStorage = () => {
      try {
        localStorage.removeItem('hirehub.board.group-by');
        localStorage.removeItem('hirehub.board.collapsed-lanes');
      } catch {
        // ignore
      }
    };
    beforeEach(clearStorage);
    afterAll(clearStorage);

    describe('chips', () => {
      it('shows All plus at most six saved views as chips, and the rest under More', () => {
        listBoardViews.mockReturnValue(of(Array.from({ length: 9 }, (_, i) => view('v' + i, 'View ' + i))));
        const c = create();
        expect(c.viewChips().chips.length).toBe(6);
        expect(c.viewChips().more.map((v) => v.id)).toEqual(['v6', 'v7', 'v8']);
        lastFixture.detectChanges();
        const el = lastFixture.nativeElement as HTMLElement;
        const labels = [...el.querySelectorAll('.board-page__quick .chip')].map((b) => b.textContent?.replace(/[✓\s]+/g, ' ').trim());
        expect(labels[0]).toBe('All');
        expect(labels.filter((l) => l?.startsWith('View')).length).toBe(6);
        expect(labels[labels.length - 1]).toContain('More');
      });

      it('has no More button with six views or fewer, and lists the overflow views when More is opened', () => {
        listBoardViews.mockReturnValue(of([view('v1', 'One')]));
        let c = create();
        lastFixture.detectChanges();
        expect((lastFixture.nativeElement as HTMLElement).textContent).not.toContain('More');
        expect(c.viewChips().more).toEqual([]);
        TestBed.resetTestingModule();
        listBoardViews.mockReturnValue(of(Array.from({ length: 8 }, (_, i) => view('v' + i, 'View ' + i))));
        c = create();
        lastFixture.detectChanges();
        c.toggleMore();
        lastFixture.detectChanges();
        expect((lastFixture.nativeElement as HTMLElement).querySelectorAll('.board-page__more-item').length).toBe(2);
      });

      it('lists your own views first, then shared ones, and ignores views of another subject', () => {
        listBoardViews.mockReturnValue(
          of([view('s', 'Alpha shared', { ownerUserId: 'u9', shareScope: 'Tenant' }), view('m', 'Zed mine'), view('x', 'Other', { subject: 'Other' })]),
        );
        const c = create();
        expect(c.viewChips().chips.map((v) => v.id)).toEqual(['m', 's']);
      });

      it('a failing views call still leaves the board and the other chips', () => {
        listBoardViews.mockReturnValue(throwError(() => new Error('500')));
        const c = create();
        expect(c.savedViews()).toEqual([]);
        expect(c.boardTickets().length).toBe(3);
      });

      it('choosing a saved view reloads the board and the signals with that view; All goes back to none', () => {
        listBoardViews.mockReturnValue(of([view('v1', 'Mine')]));
        const c = create();
        getBoard.mockClear();
        getBoardSignals.mockClear();
        getBoard.mockReturnValue(of([ticket('1')]));
        c.selectQuickFilter('view:v1');
        expect(getBoard).toHaveBeenCalledWith('v1', NO_SCOPE);
        expect(getBoardSignals).toHaveBeenCalledWith(null, 'v1', NO_SCOPE);
        expect(c.boardTickets().map((t) => t.id)).toEqual(['1']);
        expect(c.activeViewId()).toBe('v1');

        getBoard.mockReturnValue(of([ticket('1'), ticket('2')]));
        c.selectQuickFilter('all');
        expect(getBoard).toHaveBeenLastCalledWith(null, NO_SCOPE);
        expect(c.boardTickets().length).toBe(2);
      });

      it('keeps the saved view for the signals refresh after a move', () => {
        listBoardViews.mockReturnValue(of([view('v1', 'Mine')]));
        const c = create();
        getBoard.mockReturnValue(of([ticket('1')]));
        c.selectQuickFilter('view:v1');
        getBoardSignals.mockClear();
        c.onTicketDropped(drop(c.boardTickets()[0], 'interview'));
        expect(getBoardSignals).toHaveBeenCalledWith(null, 'v1', NO_SCOPE);
      });

      it('clicking the chip that is on turns it off', () => {
        const c = create();
        c.selectQuickFilter('builtin:my-tickets');
        expect(c.quickFilter()).toBe('builtin:my-tickets');
        c.selectQuickFilter('builtin:my-tickets');
        expect(c.quickFilter()).toBe('all');
      });

      it('a view that cannot be loaded (404) falls back to All, drops the chip and says so', () => {
        listBoardViews.mockReturnValue(of([view('v1', 'Gone')]));
        const c = create();
        getBoard.mockClear();
        getBoard.mockReturnValueOnce(throwError(() => new Error('404'))).mockReturnValue(of([ticket('1'), ticket('2')]));
        c.selectQuickFilter('view:v1');
        expect(toastError).toHaveBeenCalled();
        expect(c.quickFilter()).toBe('all');
        expect(c.savedViews()).toEqual([]);
        expect(c.boardTickets().length).toBe(2);
      });

      it('built-in chips filter in the browser and make no request', () => {
        getBoard.mockReturnValue(
          of([
            ticket('1', { assignedToUserId: 'u1' }),
            ticket('2', { assignedToUserId: 'u2' }),
            ticket('3'),
            ticket('4'),
          ]),
        );
        getBoardSignals.mockReturnValue(
          of([
            signalsFor('1'),
            signalsFor('2', { stageTimeState: BoardStageTimeStateConstants.Over }),
            signalsFor('3', { unreadMessageCount: 2 }),
            signalsFor('4', { feedbackOverdue: true }),
          ]),
        );
        jobPipelineIds = { j1: 'p1', j2: 'p1', j3: 'p1', j4: 'p1' };
        const c = create();
        getBoard.mockClear();
        const shown = () => c.filteredTickets().map((t) => t.id);
        c.selectQuickFilter('builtin:my-tickets');
        expect(shown()).toEqual(['1']);
        c.selectQuickFilter('builtin:past-target');
        expect(shown()).toEqual(['2']);
        c.selectQuickFilter('builtin:waiting-on-me');
        expect(shown()).toEqual(['3']);
        c.selectQuickFilter('builtin:feedback-due');
        expect(shown()).toEqual(['4']);
        c.selectQuickFilter('all');
        expect(shown().length).toBe(4);
        expect(getBoard).not.toHaveBeenCalled();
      });

      it('an active chip is marked with a tick as well as aria-pressed (not colour alone)', () => {
        const c = create();
        c.selectQuickFilter('builtin:my-tickets');
        lastFixture.detectChanges();
        const active = (lastFixture.nativeElement as HTMLElement).querySelector('.board-page__quick .chip.is-active') as HTMLElement;
        expect(active.getAttribute('aria-pressed')).toBe('true');
        expect(active.textContent).toContain('✓');
        expect(active.textContent).toContain('My tickets');
      });
    });

    describe('swimlanes', () => {
      it('has no lanes when not grouping', () => {
        const c = create();
        expect(c.groupBy()).toBe('none');
        expect(c.boardLanes()).toEqual([]);
      });

      it('puts tickets needing attention in a first lane, and every ticket in exactly one lane', () => {
        getBoard.mockReturnValue(of([ticket('1'), ticket('2'), ticket('3'), ticket('4'), ticket('5', { blockedReason: 'x' })]));
        getBoardSignals.mockReturnValue(
          of([
            signalsFor('1'),
            signalsFor('2', { stageTimeState: BoardStageTimeStateConstants.Over, feedbackOverdue: true }),
            signalsFor('3', { automationFailed: true }),
            signalsFor('4'),
            signalsFor('5', { isBlocked: true, blockedReason: 'x' }),
          ]),
        );
        jobPipelineIds = { j1: 'p1', j2: 'p1', j3: 'p1', j4: 'p1', j5: 'p1' };
        const c = create();
        for (const groupBy of ['job', 'assignee', 'source', 'attention'] as const) {
          c.setGroupBy(groupBy);
          const lanes = c.boardLanes();
          expect(lanes[0].key).toBe('attention');
          expect(lanes[0].label).toBe('Needs attention');
          expect(ids(c, 0).sort()).toEqual(['2', '3', '5']);
          const all = lanes.flatMap((l) => l.tickets.map((t) => t.id));
          expect(all.sort()).toEqual(['1', '2', '3', '4', '5']);
          expect(new Set(all).size).toBe(all.length);
        }
      });

      it('summarises why tickets are in the attention lane, in words', () => {
        getBoardSignals.mockReturnValue(of([signalsFor('1', { automationFailed: true }), signalsFor('2', { stageTimeState: BoardStageTimeStateConstants.Over })]));
        const c = create();
        c.setGroupBy('attention');
        expect(c.boardLanes()[0].summary).toBe('1 over target, 1 automation failed');
        expect(c.boardLanes()[1].label).toBe('Everything else');
      });

      it('groups by job, assignee and source, with the "no value" lane last', () => {
        getBoard.mockReturnValue(
          of([
            ticket('1', { assignedToUserId: 'u1', source: 'Career Site', jobId: 'j1' }),
            ticket('2', { jobId: 'j2' }),
            ticket('3', { assignedToUserId: 'u2', source: 'Indeed', jobId: 'j1' }),
          ]),
        );
        getBoardSignals.mockReturnValue(of([]));
        jobPipelineIds = { j1: 'p1', j2: 'p1' };
        const c = create();
        c.setGroupBy('job');
        expect(c.boardLanes().map((l) => [l.label, l.count])).toEqual([['Designer', 1], ['Engineer', 2]]);
        c.setGroupBy('assignee');
        expect(c.boardLanes().map((l) => l.label)).toEqual(['Ben Two', 'Uma User', 'Unassigned']);
        c.setGroupBy('source');
        expect(c.boardLanes().map((l) => l.label)).toEqual(['Career Site', 'Indeed', 'No source']);
      });

      it('every lane has every stage column, and tickets on an unknown stage go to the lane\'s Unmapped column', () => {
        const c = create();
        c.setGroupBy('attention');
        const rest = c.boardLanes().find((l) => l.key === 'rest')!;
        expect(rest.columns.map((col) => col.stage.id)).toEqual(['applied', 'interview', 'rejected', 'withdrawn']);
        expect(rest.unmapped.map((t) => t.id)).toEqual(['3']);
        expect(new Set(c.boardLanes().flatMap((l) => l.columns.map((col) => col.listId))).size).toBe(c.boardLanes().length * 4);
      });

      it('remembers the grouping and each lane\'s collapsed state in localStorage', () => {
        const c = create();
        c.setGroupBy('attention');
        expect(localStorage.getItem('hirehub.board.group-by')).toBe('attention');
        c.toggleLane('attention');
        expect(c.boardLanes()[0].collapsed).toBe(true);
        expect(JSON.parse(localStorage.getItem('hirehub.board.collapsed-lanes') ?? '[]')).toEqual(['attention']);
        TestBed.resetTestingModule();
        const again = create();
        expect(again.groupBy()).toBe('attention');
        expect(again.boardLanes()[0].collapsed).toBe(true);
        again.toggleLane('attention');
        expect(JSON.parse(localStorage.getItem('hirehub.board.collapsed-lanes') ?? '[]')).toEqual([]);
      });

      it('still works when localStorage throws', () => {
        const get = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
          throw new Error('blocked');
        });
        const set = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
          throw new Error('blocked');
        });
        const c = create();
        expect(c.groupBy()).toBe('none');
        c.setGroupBy('job');
        c.toggleLane('attention');
        expect(c.groupBy()).toBe('job');
        expect(c.collapsedLanes().has('attention')).toBe(true);
        get.mockRestore();
        set.mockRestore();
      });

      it('renders a header button with the name, the count and aria-expanded; collapsing removes the lane\'s columns', () => {
        const c = create();
        c.setGroupBy('attention');
        lastFixture.detectChanges();
        const el = lastFixture.nativeElement as HTMLElement;
        const toggle = el.querySelector('.lane__toggle') as HTMLButtonElement;
        expect(toggle.textContent).toContain('Needs attention');
        expect(toggle.textContent).toContain('1 card');
        expect(toggle.getAttribute('aria-expanded')).toBe('true');
        expect(el.querySelectorAll('.lane').length).toBe(2);
        const before = el.querySelectorAll('app-kanban-column').length;
        toggle.click();
        lastFixture.detectChanges();
        expect(toggle.getAttribute('aria-expanded')).toBe('false');
        expect(toggle.textContent).toContain('Collapsed');
        expect(el.querySelectorAll('app-kanban-column').length).toBeLessThan(before);
      });

      it('a drop inside a lane moves the card to the stage in the lane\'s list id', () => {
        const c = create();
        c.setGroupBy('attention');
        c.onTicketDropped(drop(c.boardTickets().find((t) => t.id === '1')!, 'board-lane-1--interview'));
        expect(moveStage).toHaveBeenCalledWith('1', 'interview', undefined, undefined);
      });

      it('lanes do not connect to each other (no cross-lane drag)', () => {
        const c = create();
        c.setGroupBy('attention');
        lastFixture.detectChanges();
        const el = lastFixture.nativeElement as HTMLElement;
        const groups = el.querySelectorAll('.lane__body');
        expect(groups.length).toBe(2);
        const ids = [...el.querySelectorAll('.kanban-column__body')].map((b) => b.id);
        expect(new Set(ids).size).toBe(ids.length);
      });
    });

    describe('keyboard triage', () => {
      it('J and K move within the column and stop at its ends', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        expect(c.focusedTicketId()).toBe('1');
        pressAndRender('j');
        expect(c.focusedTicketId()).toBe('2');
        pressAndRender('j');
        expect(c.focusedTicketId()).toBe('2');
        expect(c.announcement()).toContain('Last card');
        pressAndRender('k');
        expect(c.focusedTicketId()).toBe('1');
        pressAndRender('k');
        expect(c.announcement()).toContain('First card');
      });

      it('N and P jump to the next and previous column that has cards', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('n');
        expect(c.focusedTicketId()).toBe('3');
        expect(c.announcement()).toContain('Unmapped');
        pressAndRender('n');
        expect(c.announcement()).toContain('No further column');
        pressAndRender('p');
        expect(c.focusedTicketId()).toBe('1');
      });

      it('puts real focus on the card and announces it', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        const focused = document.activeElement as HTMLElement | null;
        expect(focused?.getAttribute('data-ticket-id')).toBe('1');
        expect(c.announcement()).toContain('Alice Smith');
        expect(c.announcement()).toContain('card 1 of 2');
      });

      it('follows focus you moved yourself (a click or Tab)', () => {
        const c = create();
        lastFixture.detectChanges();
        const second = lastFixture.nativeElement.querySelector('[data-ticket-id="2"]') as HTMLElement;
        second.focus();
        expect(c.focusedTicketId()).toBe('2');
        pressAndRender('k');
        expect(c.focusedTicketId()).toBe('1');
      });

      it('navigates across lanes in visual order and skips collapsed lanes', () => {
        const c = create();
        c.setGroupBy('attention');
        lastFixture.detectChanges();
        pressAndRender('j');
        expect(c.focusedTicketId()).toBe('2'); // the attention lane is first
        pressAndRender('n');
        expect(c.focusedTicketId()).toBe('1'); // next column with cards: the "Everything else" lane
        c.toggleLane('rest');
        lastFixture.detectChanges();
        pressAndRender('j');
        expect(c.focusedTicketId()).toBe('2');
      });

      it('Enter opens the focused card when nothing else has the key', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        (document.activeElement as HTMLElement).blur();
        press('Enter');
        expect(c.selectedTicket()?.id).toBe('1');
      });

      it('Enter on a button or the card itself is left to that control (no double open)', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        const card = document.activeElement as HTMLElement;
        const open = vi.spyOn(c, 'openTicket');
        press('Enter', card);
        // The card's own Enter handler opens it; the board's shortcut must not open it a second time.
        expect(open).toHaveBeenCalledTimes(1);
      });

      it('A opens the assign dialog, and confirming saves through the ticket update', () => {
        updateTicket.mockReturnValue(of(ticket('1', { assignedToUserId: 'u2' })));
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('a');
        expect(c.assignDialogTicket()?.id).toBe('1');
        c.confirmAssign('u2');
        expect(updateTicket).toHaveBeenCalledWith('1', { title: 't1', assignedToUserId: 'u2' });
        expect(c.assignDialogTicket()).toBeNull();
        expect(c.boardTickets().find((t) => t.id === '1')?.assignedToUserId).toBe('u2');
      });

      it('I assigns to me at once, and says so when already mine', () => {
        updateTicket.mockReturnValue(of(ticket('2', { assignedToUserId: 'u1' })));
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('j');
        pressAndRender('i');
        expect(updateTicket).toHaveBeenCalledWith('2', { title: 't2', assignedToUserId: 'u1' });
        expect(c.boardTickets().find((t) => t.id === '2')?.assignedToUserId).toBe('u1');
        updateTicket.mockClear();
        pressAndRender('i');
        expect(updateTicket).not.toHaveBeenCalled();
        expect(c.announcement()).toContain('already assigned to you');
      });

      it('I does nothing (and says why) when the viewer cannot be identified', () => {
        currentUserId = null;
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('i');
        expect(updateTicket).not.toHaveBeenCalled();
        expect(c.announcement()).toContain("Couldn't tell who you are");
      });

      it('M opens the note box, and confirming adds the note to the candidate and refreshes the signals', () => {
        addNote.mockReturnValue(of({}));
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('m');
        expect(c.noteDialogTicket()?.id).toBe('1');
        getBoardSignals.mockClear();
        c.confirmNote('Called back');
        expect(addNote).toHaveBeenCalledWith('c1', 'Called back');
        expect(c.noteDialogTicket()).toBeNull();
        expect(getBoardSignals).toHaveBeenCalled();
      });

      it('B opens the block dialog on an unblocked card and clears a blocked one', () => {
        getBoard.mockReturnValue(of([ticket('1'), ticket('2', { blockedReason: 'Waiting on references' })]));
        unblock.mockReturnValue(of(ticket('2')));
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('b');
        expect(c.blockDialogTicket()?.id).toBe('1');
        c.cancelBlock();
        lastFixture.detectChanges();
        pressAndRender('j');
        pressAndRender('b');
        expect(unblock).toHaveBeenCalledWith('2');
      });

      it('? opens the shortcuts dialog', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('?');
        expect(c.shortcutsOpen()).toBe(true);
        lastFixture.detectChanges();
        expect(document.body.textContent).toContain('Keyboard shortcuts');
        c.closeShortcuts();
      });

      it('the editing shortcuts need EditCandidates and say so instead of acting', () => {
        hasPermission.mockImplementation((p) => p !== Permission.EditCandidates);
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('j');
        for (const key of ['a', 'i', 'm', 'b']) pressAndRender(key);
        expect(c.assignDialogTicket()).toBeNull();
        expect(c.noteDialogTicket()).toBeNull();
        expect(c.blockDialogTicket()).toBeNull();
        expect(updateTicket).not.toHaveBeenCalled();
        expect(c.announcement()).toContain('permission');
      });

      it('A, I, M and B with no card focused only explain how to start', () => {
        const c = create();
        lastFixture.detectChanges();
        pressAndRender('a');
        expect(c.assignDialogTicket()).toBeNull();
        expect(c.announcement()).toContain('No card is focused');
      });

      it('ignores every key while typing in an input, textarea, select or editable element', () => {
        const c = create();
        lastFixture.detectChanges();
        const made = ['input', 'textarea', 'select', 'div'].map((tag) => {
          const el = document.createElement(tag);
          if (tag === 'div') el.setAttribute('contenteditable', 'true');
          document.body.appendChild(el);
          return el;
        });
        for (const el of made) {
          for (const key of ['j', 'n', 'a', 'i', 'm', 'b', '?']) press(key, el);
        }
        made.forEach((el) => el.remove());
        expect(c.focusedTicketId()).toBeNull();
        expect(c.shortcutsOpen()).toBe(false);
        expect(c.assignDialogTicket()).toBeNull();
      });

      it('ignores keys while a dialog is open, and with Ctrl, Cmd or Alt held', () => {
        const c = create();
        lastFixture.detectChanges();
        c.shortcutsOpen.set(true);
        press('j');
        expect(c.focusedTicketId()).toBeNull();
        c.shortcutsOpen.set(false);
        for (const mod of [{ ctrlKey: true }, { metaKey: true }, { altKey: true }]) press('j', document, mod);
        expect(c.focusedTicketId()).toBeNull();
        c.selectedTicket.set(c.boardTickets()[0]);
        press('j');
        expect(c.focusedTicketId()).toBeNull();
      });

      it('has a live region and a visible button for the shortcuts', () => {
        create();
        lastFixture.detectChanges();
        const el = lastFixture.nativeElement as HTMLElement;
        expect(el.querySelector('[role="status"][aria-live="polite"]')).not.toBeNull();
        expect(el.textContent).toContain('Keyboard shortcuts');
      });
    });
  });
  describe('Board and Grid (Chunk 59a)', () => {
    const gridRow = (ticketId: string, over: Partial<TicketGridRowModel> = {}): TicketGridRowModel => ({
      ticketId,
      title: 't' + ticketId,
      candidateId: 'c' + ticketId,
      candidateName: candidateNames['c' + ticketId] ?? 'Someone',
      jobId: 'j' + ticketId,
      jobTitle: 'Engineer',
      pipelineId: 'p1',
      stageId: 'applied',
      stageName: 'Stage applied',
      stageKind: StageKindConstants.Active,
      currentStageEnteredAt: '2026-09-01T00:00:00Z',
      lastActivityAt: '2026-09-02T00:00:00Z',
      integrityFlagged: false,
      customFieldValues: {},
      licenceStates: [],
      ...over,
    });

    it('opens on the board, and remembers the viewer\'s choice of the grid', () => {
      const c = create();
      lastFixture.detectChanges();
      expect(c.viewMode()).toBe('board');
      c.setViewMode('grid');
      expect(c.viewMode()).toBe('grid');
      expect(localStorage.getItem('hirehub.board.view-mode')).toBe('grid');
      c.setViewMode('board');
      expect(localStorage.getItem('hirehub.board.view-mode')).toBe('board');
    });

    it('starts on the grid when the viewer chose it before, or when the link says view=grid', () => {
      localStorage.setItem('hirehub.board.view-mode', 'grid');
      expect(create().viewMode()).toBe('grid');
      TestBed.resetTestingModule();
      localStorage.setItem('hirehub.board.view-mode', 'grid');
      queryView = 'board';
      expect(create().viewMode()).toBe('board');
    });

    it('swaps the lanes for the grid, and back, with pressed buttons for both', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      const buttons = () => Array.from(el.querySelectorAll<HTMLButtonElement>('.board-page__view-mode button'));
      expect(buttons().map((b) => [b.textContent?.trim(), b.getAttribute('aria-pressed')])).toEqual([['Board', 'true'], ['Grid', 'false']]);
      expect(el.querySelector('app-pipeline-grid')).toBeNull();
      buttons()[1].click();
      lastFixture.detectChanges();
      expect(el.querySelector('app-pipeline-grid')).not.toBeNull();
      expect(el.querySelector('app-kanban-column')).toBeNull();
      expect(buttons()[1].getAttribute('aria-pressed')).toBe('true');
      expect(getGrid).toHaveBeenCalled();
      buttons()[0].click();
      lastFixture.detectChanges();
      expect(el.querySelector('app-pipeline-grid')).toBeNull();
      expect(el.querySelector('app-kanban-column')).not.toBeNull();
      expect(c.viewMode()).toBe('board');
    });

    it('sends the board\'s own filters to the grid', () => {
      const c = create();
      c.toggleAssignee('u1');
      c.toggleAssignee(UNASSIGNED_FILTER_ID);
      c.toggleBlockedOnly();
      c.toggleFlaggedOnly();
      c.selectQuickFilter(c.builtInChipFilter('past-target'));
      expect(c.gridFilters()).toMatchObject({
        pipelineId: 'p1',
        assigneeIds: ['u1'],
        unassigned: true,
        blockedOnly: true,
        flaggedOnly: true,
        chip: TicketGridChipConstants.PastTarget,
        savedViewId: null,
        search: '',
      });
    });

    it('sends the saved view and the client scope too', () => {
      listBoardViews.mockReturnValue(of([{ id: 'v1', name: 'Mine', ownerUserId: 'u1', shareScope: 'Private', subject: 'TicketBoard' }]));
      const c = create();
      c.scope.set({ clientId: 'cl1', facilityId: 'f1', name: 'Mercy' });
      c.selectQuickFilter('view:v1');
      expect(c.gridFilters()).toMatchObject({ savedViewId: 'v1', clientId: 'cl1', facilityId: 'f1', chip: null });
      expect(c.activeView()?.id).toBe('v1');
    });

    it('waits a moment after typing before the grid searches', () => {
      vi.useFakeTimers();
      try {
        const c = create();
        c.onSearch({ target: { value: 'ali' } } as unknown as Event);
        expect(c.searchTerm()).toBe('ali');
        expect(c.gridFilters().search).toBe('');
        vi.advanceTimersByTime(350);
        expect(c.gridFilters().search).toBe('ali');
      } finally {
        vi.useRealTimers();
      }
    });

    it('a stage pick in the grid goes through the same move as a card drop, then the grid reloads', () => {
      const c = create();
      const before = c.gridRefresh();
      c.onGridStageMove({ ticketId: '1', stageId: 'interview' });
      expect(moveStage).toHaveBeenCalledWith('1', 'interview', undefined, undefined);
      expect(c.gridRefresh()).toBeGreaterThan(before);
    });

    it('a stage pick into Rejected asks for the outcome reason first and moves nothing yet', () => {
      const c = create();
      c.onGridStageMove({ ticketId: '1', stageId: 'rejected' });
      expect(c.pendingStageMove()?.targetStageId).toBe('rejected');
      expect(moveStage).not.toHaveBeenCalled();
    });

    it('tells the viewer when the grid asks to move a ticket the board does not have', () => {
      const c = create();
      c.onGridStageMove({ ticketId: 'nope', stageId: 'interview' });
      expect(toastError).toHaveBeenCalled();
      expect(moveStage).not.toHaveBeenCalled();
    });

    it('offers a row only its own stage and the stages the workflow allows next', () => {
      workflowFn.mockReturnValue(
        of({ transitions: [{ fromStageId: 'applied', toStageId: 'interview' }] } as unknown as WorkflowModel),
      );
      const c = create();
      expect(c.gridStageOptions(gridRow('1')).map((o) => o.value)).toEqual(['applied', 'interview']);
    });

    it('shares its selection and bulk bar with the grid, without Select mode', () => {
      const c = create();
      c.setViewMode('grid');
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(el.querySelector('.board-page__bulk-bar')).toBeNull();
      expect(Array.from(el.querySelectorAll('app-button')).some((b) => b.textContent?.includes('Select tickets'))).toBe(false);
      c.onGridPageSelected({ ids: ['1', '2'], checked: true });
      lastFixture.detectChanges();
      expect(el.querySelector('.board-page__bulk-bar')?.textContent).toContain('2 selected');
      c.onGridPageSelected({ ids: ['1'], checked: false });
      expect([...c.selectedTicketIds()]).toEqual(['2']);
    });

    it('clears the selection when the mode changes', () => {
      const c = create();
      c.setViewMode('grid');
      c.onGridPageSelected({ ids: ['1'], checked: true });
      c.setViewMode('board');
      expect(c.selectedCount()).toBe(0);
    });

    it('reloads the grid after a bulk move', () => {
      const c = create();
      c.setViewMode('grid');
      c.onGridPageSelected({ ids: ['1'], checked: true });
      c.bulkTargetStageId.set('interview');
      bulkMoveStage.mockReturnValue(of([{ itemId: '1', succeeded: true }] as BulkActionResult[]));
      const before = c.gridRefresh();
      c.onBulkMoveClick();
      expect(c.gridRefresh()).toBeGreaterThan(before);
    });

    it('merges an inline edit into the board\'s copy and opens a row\'s ticket panel', () => {
      const c = create();
      c.onGridTicketChanged(ticket('2', { blockedReason: 'Waiting on a licence' }));
      expect(c.boardTickets().find((t) => t.id === '2')?.blockedReason).toBe('Waiting on a licence');
      c.onGridTicketOpened('2');
      expect(c.selectedTicket()?.id).toBe('2');
    });

    it('keeps a saved view\'s new columns on the chip list', () => {
      listBoardViews.mockReturnValue(of([{ id: 'v1', name: 'Mine', ownerUserId: 'u1', shareScope: 'Private', subject: 'TicketBoard' }]));
      const c = create();
      c.onGridViewSaved({ id: 'v1', name: 'Mine', ownerUserId: 'u1', shareScope: 'Private', subject: 'TicketBoard', gridColumns: ['candidate', 'job'], gridSort: 'job:asc' });
      expect(c.savedViews()[0].gridColumns).toEqual(['candidate', 'job']);
    });

    it('leaves the card shortcuts alone in the grid', () => {
      const c = create();
      c.setViewMode('grid');
      lastFixture.detectChanges();
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'j', bubbles: true }));
      expect(c.focusedTicketId()).toBeNull();
    });
  });
});
