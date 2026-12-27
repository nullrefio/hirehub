import { By } from '@angular/platform-browser';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { BoardCardColorModeConstants } from '../../../api/models/board-card-color-mode-constants';
import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { TicketGridRowModel } from '../../../api/models/ticket-grid-row-model';
import { SavedView } from '../../../shared/models/saved-view';
import { Ticket } from '../../../shared/models/ticket';
import { PatchTicketFieldsPayload, TicketGridQuery } from '../../../shared/models/ticket-grid';
import { ToastService } from '../../../shared/notifications/toast.service';
import { SavedViewService } from '../../../shared/services/saved-view.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { CustomFieldService } from '../../admin/custom-fields/custom-field.service';
import { TicketService } from '../ticket.service';
import { prefsKey } from './grid-columns';
import { PipelineGridComponent, PipelineGridFilters } from './pipeline-grid';

const row = (id: string, over: Partial<TicketGridRowModel> = {}): TicketGridRowModel => ({
  ticketId: id,
  title: 'T' + id,
  candidateId: 'c' + id,
  candidateName: 'Candidate ' + id,
  jobId: 'j1',
  jobTitle: 'ICU RN',
  pipelineId: 'p1',
  stageId: 's1',
  stageName: 'Applied',
  stageKind: StageKindConstants.Active,
  currentStageEnteredAt: '2026-10-01T00:00:00Z',
  lastActivityAt: '2026-10-02T00:00:00Z',
  integrityFlagged: false,
  customFieldValues: {},
  licenceStates: [],
  ...over,
});

const page = (items: TicketGridRowModel[], over: Record<string, unknown> = {}) => ({
  items,
  totalItems: items.length,
  pageNumber: 1,
  pageSize: 20,
  totalPages: 1,
  ...over,
});

const FILTERS: PipelineGridFilters = {
  savedViewId: null,
  clientId: null,
  facilityId: null,
  pipelineId: 'p1',
  assigneeIds: [],
  unassigned: false,
  blockedOnly: false,
  flaggedOnly: false,
  chip: null,
  colorMode: null,
  search: '',
};

const view = (over: Partial<SavedView> = {}): SavedView => ({ id: 'v1', name: 'My view', ownerUserId: 'u1', shareScope: 'Private', subject: 'TicketBoard', ...over });

describe('PipelineGridComponent', () => {
  const getGrid = vi.fn<(q: TicketGridQuery) => Observable<unknown>>();
  const patchFields = vi.fn<(id: string, b: PatchTicketFieldsPayload) => Observable<Ticket>>();
  const saveGridState = vi.fn<(id: string, s: { columns: string[] | null; sort: string | null }) => Observable<SavedView>>();
  const toastError = vi.fn<(m: string) => void>();
  let fixture: ComponentFixture<PipelineGridComponent>;
  let el: HTMLElement;

  function create(inputs: Record<string, unknown> = {}): PipelineGridComponent {
    TestBed.configureTestingModule({
      imports: [PipelineGridComponent],
      providers: [
        { provide: TicketService, useValue: { getGrid, patchFields } },
        { provide: SavedViewService, useValue: { saveGridState } },
        { provide: ToastService, useValue: { error: toastError } },
        { provide: CustomFieldService, useValue: { list: () => of([{ id: 'f1', name: 'Shift', type: 'Text', isRequired: false, displayOrder: 1 }]) } },
        { provide: TicketLookupService, useValue: { userOptions: () => [{ id: 'u1', name: 'Uma User' }, { id: 'u2', name: 'Ben Two' }], userName: (id: string) => ({ u1: 'Uma User', u2: 'Ben Two' })[id] } },
      ],
    });
    fixture = TestBed.createComponent(PipelineGridComponent);
    const defaults: Record<string, unknown> = {
      filters: FILTERS,
      colour: { mode: BoardCardColorModeConstants.StageTime, rules: [], clientIds: [] },
      canEdit: true,
      canMoveStage: true,
      currentUserId: 'u1',
      stageOptionsFor: (r: TicketGridRowModel) => [{ value: r.stageId, label: r.stageName }, { value: 's2', label: 'Interview' }],
    };
    for (const [k, v] of Object.entries({ ...defaults, ...inputs })) fixture.componentRef.setInput(k, v);
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
    return fixture.componentInstance;
  }

  const lastQuery = () => getGrid.mock.calls.at(-1)?.[0] as TicketGridQuery;
  const cell = (r: number, c: number) => el.querySelector<HTMLElement>(`td[data-r="${r}"][data-c="${c}"]`) as HTMLElement;
  const headers = () => Array.from(el.querySelectorAll('th')).map((h) => h.textContent?.replace(/[\u25B2\u25BC]/g, '').trim());
  const key = (target: HTMLElement, k: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };

  beforeEach(() => {
    getGrid.mockReset().mockReturnValue(of(page([row('1', { assignedToUserId: 'u1', assignedToName: 'Uma User' }), row('2', { stageName: 'Interview', stageId: 's2' })])));
    patchFields.mockReset();
    saveGridState.mockReset();
    toastError.mockReset();
    try {
      localStorage.clear();
    } catch {
      // ignore
    }
  });

  it('asks the server for the first page with the board\'s filters and the default order', () => {
    create({ filters: { ...FILTERS, assigneeIds: ['u1'], unassigned: true, blockedOnly: true, search: 'jo', savedViewId: 'v9' } });
    expect(lastQuery()).toMatchObject({ pipelineId: 'p1', assigneeIds: ['u1'], unassigned: true, blockedOnly: true, search: 'jo', savedViewId: 'v9', pageNumber: 1, pageSize: 20, order: null });
  });

  it('shows the default columns, with the checkbox column when the viewer can move stages', () => {
    create();
    expect(headers()).toEqual(['', 'Candidate', 'Job', 'Facility', 'Stage', 'In stage', 'Assignee', 'Credentials', 'Last activity']);
    expect(el.querySelectorAll('tr.data-grid__row').length).toBe(2);
    expect(el.querySelector('.pipeline-grid__link')?.textContent).toBe('Candidate 1');
  });

  it('keeps the checkbox column without the move permission (Compare needs it), and has no editors without the edit permission', () => {
    create({ canEdit: false, canMoveStage: false });
    expect(headers()[0]).toBe('');
    expect(headers()[1]).toBe('Candidate');
    key(cell(0, 3), 'Enter'); // the stage cell: read-only, so Enter opens the row
    expect(el.querySelector('.data-grid__editor')).toBeNull();
  });

  it('shows the columns saved on the view, and says where changes are saved', () => {
    create({ view: view({ gridColumns: ['candidate', 'client', 'readiness'] }) });
    expect(headers()).toEqual(['', 'Candidate', 'Client', 'Credentials']);
    expect(el.querySelector('.pipeline-grid__note')?.textContent).toContain('saved on your view "My view"');
  });

  it('passes the view\'s saved sort to the server and shows it', () => {
    create({ view: view({ gridSort: 'job:desc' }) });
    expect(lastQuery().order).toBe('job:desc');
    expect(el.querySelectorAll('th')[2].getAttribute('aria-sort')).toBe('descending');
  });

  it('marks the default sort on the In stage column', () => {
    create();
    expect(Array.from(el.querySelectorAll('th')).find((h) => h.textContent?.includes('In stage'))?.getAttribute('aria-sort')).toBe('descending');
  });

  it('sorts from a header click, back to page 1, and saves it on the viewer\'s own view', () => {
    saveGridState.mockReturnValue(of(view({ gridSort: 'job:asc' })));
    const saved: SavedView[] = [];
    const c = create({ view: view() });
    c.viewSaved.subscribe((v) => saved.push(v));
    Array.from(el.querySelectorAll<HTMLButtonElement>('.data-grid__sort')).find((b) => b.textContent?.includes('Job'))?.click();
    fixture.detectChanges();
    expect(saveGridState).toHaveBeenCalledWith('v1', { columns: null, sort: 'job:asc' });
    expect(lastQuery()).toMatchObject({ order: 'job:asc', pageNumber: 1 });
    expect(saved[0].gridSort).toBe('job:asc');
  });

  it('saves a column change on the viewer\'s own view', () => {
    saveGridState.mockReturnValue(of(view({ gridColumns: ['candidate', 'job'] })));
    create({ view: view({ gridSort: 'job:asc' }) });
    (el.querySelector('.data-grid__columns-button') as HTMLButtonElement).click();
    fixture.detectChanges();
    const items = Array.from(el.querySelectorAll<HTMLElement>('.data-grid__chooser-item'));
    const facility = items.find((i) => i.textContent?.includes('Facility')) as HTMLElement;
    (facility.querySelector('input') as HTMLInputElement).click();
    fixture.detectChanges();
    const args = saveGridState.mock.calls.at(-1) as [string, { columns: string[] | null; sort: string | null }];
    expect(args[0]).toBe('v1');
    expect(args[1].columns).not.toContain('facility');
    expect(args[1].columns?.[0]).toBe('candidate');
    expect(args[1].sort).toBe('job:asc');
    expect(headers()).not.toContain('Facility');
  });

  it('keeps the choice on this device when the view belongs to someone else, or there is no view', () => {
    create({ view: view({ ownerUserId: 'someone-else', shareScope: 'Tenant', name: 'Shared' }) });
    expect(el.querySelector('.pipeline-grid__note')?.textContent).toContain('belongs to someone else');
    Array.from(el.querySelectorAll<HTMLButtonElement>('.data-grid__sort')).find((b) => b.textContent?.includes('Candidate'))?.click();
    fixture.detectChanges();
    expect(saveGridState).not.toHaveBeenCalled();
    expect(JSON.parse(localStorage.getItem(prefsKey('v1')) as string)).toEqual({ columns: null, sort: 'candidate:asc' });
    expect(lastQuery().order).toBe('candidate:asc');
  });

  it('reads what this device remembered', () => {
    localStorage.setItem(prefsKey(null), JSON.stringify({ columns: ['candidate', 'stage'], sort: 'stage:desc' }));
    create();
    expect(headers()).toEqual(['', 'Candidate', 'Stage']);
    expect(lastQuery().order).toBe('stage:desc');
  });

  it('tells the viewer when saving the columns on their view fails', () => {
    saveGridState.mockReturnValue(throwError(() => ({ error: { detail: 'nope' } })));
    create({ view: view() });
    Array.from(el.querySelectorAll<HTMLButtonElement>('.data-grid__sort')).find((b) => b.textContent?.includes('Job'))?.click();
    expect(toastError).toHaveBeenCalled();
  });

  it('goes back to page 1 when a filter changes, and reloads on a refresh from the board', () => {
    getGrid.mockReturnValue(of(page([row('1')], { totalItems: 60, totalPages: 3 })));
    const c = create();
    (c as unknown as { goToPage(n: number): void }).goToPage(3);
    fixture.detectChanges();
    expect(lastQuery().pageNumber).toBe(3);
    fixture.componentRef.setInput('filters', { ...FILTERS, flaggedOnly: true });
    fixture.detectChanges();
    expect(lastQuery()).toMatchObject({ flaggedOnly: true, pageNumber: 1 });
    const calls = getGrid.mock.calls.length;
    fixture.componentRef.setInput('refresh', 1);
    fixture.detectChanges();
    expect(getGrid.mock.calls.length).toBe(calls + 1);
  });

  it('shows an error line and keeps working when the page cannot be loaded', () => {
    getGrid.mockReturnValue(throwError(() => ({ error: { detail: 'down' } })));
    create();
    expect(toastError).toHaveBeenCalled();
    expect(el.querySelector('.pipeline-grid__error')?.textContent).toContain("Couldn't load the grid");
  });

  it('opens the ticket from the candidate link and from Enter on a read-only cell', () => {
    const opened: string[] = [];
    const c = create();
    c.ticketOpened.subscribe((id) => opened.push(id));
    (el.querySelector('.pipeline-grid__link') as HTMLElement).click();
    key(cell(1, 2), 'Enter'); // the job cell is read-only
    expect(opened).toEqual(['1', '2']);
  });

  it('shows "Past target" as words next to the days', () => {
    getGrid.mockReturnValue(of(page([row('1', { signals: { ticketId: '1', daysInStage: 9, stageTimeState: BoardStageTimeStateConstants.Over } as never })])));
    create();
    expect(el.querySelector('.pipeline-grid__past-target')?.textContent).toContain('Past target');
    expect(el.querySelector('.data-grid__accent')?.textContent).toContain('Over target');
  });

  describe('Due first (Chunk 60a)', () => {
    const dueButton = () => el.querySelector<HTMLButtonElement>('.pipeline-grid__due-first') as HTMLButtonElement;

    it('sorts soonest-due first, shows the Due column to read it, and saves both on the viewer\'s own view', () => {
      saveGridState.mockReturnValue(of(view()));
      create({ view: view() });
      expect(dueButton().getAttribute('aria-pressed')).toBe('false');
      expect(headers()).not.toContain('Due');

      dueButton().click();
      fixture.detectChanges();

      expect(lastQuery()).toMatchObject({ order: 'due:asc', pageNumber: 1 });
      expect(headers()).toContain('Due');
      expect(headers().indexOf('Due')).toBe(headers().indexOf('In stage') + 1);
      expect(dueButton().getAttribute('aria-pressed')).toBe('true');
      const args = saveGridState.mock.calls.at(-1) as [string, { columns: string[] | null; sort: string | null }];
      expect(args[1].sort).toBe('due:asc');
      expect(args[1].columns).toContain('due');
    });

    it('is pressed again to go back to the default order', () => {
      saveGridState.mockReturnValue(of(view()));
      create({ view: view({ gridSort: 'due:asc', gridColumns: ['candidate', 'due'] }) });
      expect(dueButton().getAttribute('aria-pressed')).toBe('true');
      expect(el.querySelectorAll('th')[2].getAttribute('aria-sort')).toBe('ascending');

      dueButton().click();
      fixture.detectChanges();

      // The sort goes back to "none" on the view (the board then hands the saved view back with no sort); the columns the viewer chose stay.
      expect(saveGridState).toHaveBeenCalledWith('v1', { columns: ['candidate', 'due'], sort: null });
    });

    it('is not pressed for a descending due sort', () => {
      create({ view: view({ gridSort: 'due:desc' }) });
      expect(dueButton().getAttribute('aria-pressed')).toBe('false');
    });

    it('shows the clock in words with an icon, and nothing for a ticket with no clock', () => {
      const soon = new Date(Date.now() + 3 * 3_600_000).toISOString();
      const late = new Date(Date.now() - 2 * 86_400_000 - 3_600_000).toISOString();
      getGrid.mockReturnValue(
        of(
          page([
            row('1', { signals: { ticketId: '1', daysInStage: 1, stageTimeState: BoardStageTimeStateConstants.Within, dueAt: soon } as never }),
            row('2', { signals: { ticketId: '2', daysInStage: 9, stageTimeState: BoardStageTimeStateConstants.Over, dueAt: late } as never }),
            row('3', { signals: { ticketId: '3', daysInStage: 1, stageTimeState: BoardStageTimeStateConstants.NoTarget } as never }),
          ]),
        ),
      );
      create({ view: view({ gridColumns: ['candidate', 'due'] }) });
      const cells = Array.from(el.querySelectorAll<HTMLElement>('.pipeline-grid__due')).map((c) => c.textContent?.trim());
      expect(cells).toEqual(['Due in 3h', 'Late 2d']);
      expect(el.querySelectorAll('.pipeline-grid__due app-icon').length).toBe(2);
    });
  });

  describe('inline edits', () => {
    const edit = (rowIndex: number, colIndex: number, value: string) => {
      key(cell(rowIndex, colIndex), 'Enter');
      const editor = el.querySelector('.data-grid__editor') as HTMLInputElement | HTMLSelectElement;
      editor.value = value;
      editor.dispatchEvent(new Event(editor.tagName === 'SELECT' ? 'change' : 'input'));
      if (editor.tagName !== 'SELECT') key(editor, 'Enter');
      fixture.detectChanges();
    };
    const colOf = (label: string) => headersFor().indexOf(label);
    const headersFor = () => headers();

    it('asks the board to move the ticket when a stage is picked, and changes nothing itself', () => {
      const moves: { ticketId: string; stageId: string }[] = [];
      const c = create();
      c.stageMoveRequested.subscribe((m) => moves.push(m));
      edit(0, colOf('Stage'), 's2');
      expect(moves).toEqual([{ ticketId: '1', stageId: 's2' }]);
      expect(patchFields).not.toHaveBeenCalled();
      expect(cell(0, colOf('Stage')).textContent).toContain('Applied');
    });

    it('sets the assignee through the allow-listed endpoint and shows the new name', () => {
      patchFields.mockReturnValue(of({ id: '2', assignedToUserId: 'u2' } as Ticket));
      const changed: Ticket[] = [];
      const c = create();
      c.ticketChanged.subscribe((t) => changed.push(t));
      edit(1, colOf('Assignee'), 'u2');
      expect(patchFields).toHaveBeenCalledWith('2', { assignedToUserId: 'u2' });
      expect(cell(1, colOf('Assignee')).textContent).toContain('Ben Two');
      expect(changed.length).toBe(1);
    });

    it('clears the assignee when Unassigned is picked', () => {
      patchFields.mockReturnValue(of({ id: '1', assignedToUserId: null } as Ticket));
      create();
      edit(0, colOf('Assignee'), '');
      expect(patchFields).toHaveBeenCalledWith('1', { clearAssignee: true });
      expect(cell(0, colOf('Assignee')).textContent?.trim()).toBe('');
    });

    it('saves a custom field value, and clears it with an empty box', () => {
      patchFields.mockReturnValue(of({ id: '1', customFieldValues: { f1: 'Nights' } } as unknown as Ticket));
      localStorage.setItem(prefsKey(null), JSON.stringify({ columns: ['candidate', 'cf:f1'], sort: null }));
      create();
      edit(0, 2, 'Nights');
      expect(patchFields).toHaveBeenCalledWith('1', { customFieldValues: { f1: 'Nights' } });
      expect(cell(0, 2).textContent).toContain('Nights');
    });

    it('checks a blocked reason is 3 to 280 characters before it asks the server', () => {
      localStorage.setItem(prefsKey(null), JSON.stringify({ columns: ['candidate', 'blocked'], sort: null }));
      create();
      edit(0, 2, 'ab');
      expect(patchFields).not.toHaveBeenCalled();
      expect(toastError).toHaveBeenCalled();
    });

    it('blocks and unblocks through the same endpoint', () => {
      localStorage.setItem(prefsKey(null), JSON.stringify({ columns: ['candidate', 'blocked'], sort: null }));
      patchFields.mockReturnValue(of({ id: '1', blockedReason: 'Waiting on licence' } as Ticket));
      create();
      edit(0, 2, 'Waiting on licence');
      expect(patchFields).toHaveBeenCalledWith('1', { blockedReason: 'Waiting on licence' });
      expect(cell(0, 2).textContent).toContain('Waiting on licence');
      patchFields.mockReturnValue(of({ id: '1', blockedReason: null } as Ticket));
      edit(0, 2, '');
      expect(patchFields).toHaveBeenLastCalledWith('1', { blockedReason: '' });
    });

    it('toasts the server\'s message and leaves the old value when a save fails', () => {
      patchFields.mockReturnValue(throwError(() => ({ error: { detail: 'No such user' } })));
      create();
      edit(1, colOf('Assignee'), 'u2');
      expect(toastError).toHaveBeenCalled();
      expect(cell(1, colOf('Assignee')).textContent?.trim()).toBe('');
    });
  });

  it('passes the page\'s ids up when the header checkbox is ticked, and a row toggle up on its own', () => {
    const picked: { ids: string[]; checked: boolean }[] = [];
    const toggled: string[] = [];
    const c = create();
    c.pageSelected.subscribe((p) => picked.push(p));
    c.selectionToggled.subscribe((id) => toggled.push(id));
    (el.querySelector('th input') as HTMLInputElement).click();
    (cell(1, 0).querySelector('input') as HTMLInputElement).click();
    expect(picked).toEqual([{ ids: ['1', '2'], checked: true }]);
    expect(toggled).toEqual(['2']);
  });

  it('has an Export CSV button that sends the columns on screen, in order (Chunk 59c)', () => {
    getGrid.mockReturnValue(of(page([row('1')])));
    create();
    const button = fixture.debugElement.query(By.directive(ExportCsvButtonComponent));
    expect(button).not.toBeNull();
    expect(button.componentInstance.path()).toBe('/tickets/grid/export');
    const params = (button.componentInstance.params() as () => Record<string, unknown>)();
    expect(String(params['Columns']).split(',').length).toBeGreaterThan(1);
  });
});
