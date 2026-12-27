import { By } from '@angular/platform-browser';
import { ExportCsvButtonComponent } from '../../shared/components/export-csv-button/export-csv-button';
import { SimpleChange } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { SubmittalListItemModel } from '../../api/models/submittal-list-item-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { SubmittalListComponent } from './submittal-list';
import { NO_FILTERS } from './submittal-list-view';
import { SubmittalService } from './submittal.service';

function row(extra: Partial<SubmittalListItemModel> = {}): SubmittalListItemModel {
  return {
    id: 's1', ticketId: 't1', candidateId: 'p1', candidateName: 'Ada Nurse', jobId: 'j1', jobTitle: 'ICU RN', facilityName: 'Mercy General', clientName: 'Mercy Health', contactName: 'Jo Ortiz',
    submittedAt: '2026-10-02T09:00:00Z', submittedByUserId: 'u1', submittedByName: 'Devon Pike', status: SubmittalStatusConstants.Sent, isAwaiting: true, isNoReply: true, daysWaiting: 3, ...extra,
  };
}

const page = (items: SubmittalListItemModel[], extra: Record<string, unknown> = {}) => ({ items, pageNumber: 1, pageSize: 10, totalItems: items.length, totalPages: 1, ...extra });

describe('SubmittalListComponent', () => {
  const list = vi.fn();
  const updateStatus = vi.fn();

  function create(options: { canAnswer?: boolean; clientId?: string | null; initial?: Partial<typeof NO_FILTERS> } = {}) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: SubmittalService, useValue: { list, updateStatus } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => (options.canAnswer ?? true) && p === Permission.MoveTicketStage } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(SubmittalListComponent);
    fixture.componentInstance.clientId = options.clientId ?? null;
    fixture.componentInstance.initialFilters = { ...NO_FILTERS, ...options.initial };
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    list.mockReset();
    updateStatus.mockReset();
  });

  it('shows a row with the candidate, job, place, contact, who sent it and the wait', () => {
    list.mockReturnValue(of(page([row()])));
    const { el } = create();

    const text = el.querySelector('[data-testid="submittal-row"]')!.textContent!;
    expect(text).toContain('Ada Nurse');
    expect(text).toContain('ICU RN');
    expect(el.querySelector('[data-testid="submittal-place"]')?.textContent).toContain('Mercy General (Mercy Health)');
    expect(el.querySelector('[data-testid="submittal-contact"]')?.textContent).toContain('Jo Ortiz');
    expect(text).toContain('by Devon Pike');
    expect(el.querySelector('[data-testid="submittal-waiting"]')?.textContent).toContain('3 days');
    expect(el.querySelector('[data-testid="submittal-candidate"]')?.getAttribute('href')).toBe('/tickets/t1');
  });

  it('marks a row with no reply in words and an icon, not colour alone', () => {
    list.mockReturnValue(of(page([row(), row({ id: 's2', isNoReply: false, daysWaiting: 1, candidateName: 'Fresh' })])));
    const { el } = create();

    const marks = el.querySelectorAll('[data-testid="submittal-no-reply"]');
    expect(marks.length).toBe(1);
    expect(marks[0].textContent).toContain('No reply 3d');
    expect(marks[0].querySelector('svg')).not.toBeNull();
  });

  it('shows the status in words with an icon, and the answer date instead of a wait once answered', () => {
    list.mockReturnValue(
      of(page([row({ status: SubmittalStatusConstants.InterviewRequested, isAwaiting: false, isNoReply: false, daysWaiting: null, clientRespondedAt: '2026-10-04T10:00:00Z' })])),
    );
    const { el } = create();

    expect(el.querySelector('[data-testid="submittal-status"]')?.textContent).toContain('Interview requested');
    expect(el.querySelector('[data-testid="submittal-status"] svg')).not.toBeNull();
    expect(el.querySelector('[data-testid="submittal-waiting"]')?.textContent).toContain('answered');
    expect(el.querySelector('[data-testid="submittal-no-reply"]')).toBeNull();
  });

  it('says "No contact recorded" when the submittal had none', () => {
    list.mockReturnValue(of(page([row({ contactName: null })])));
    const { el } = create();

    expect(el.querySelector('[data-testid="submittal-contact"]')?.textContent).toContain('No contact recorded');
  });

  it('asks the server with the starting filters and the fixed client', () => {
    list.mockReturnValue(of(page([])));
    create({ clientId: 'c1', initial: { awaiting: true, mine: true } });

    expect(list).toHaveBeenCalledWith(expect.objectContaining({ awaiting: true, mine: true, clientId: 'c1', pageNumber: 1 }));
  });

  it('presses a quick filter: it reloads from page 1, tells the host and shows the pressed state', () => {
    list.mockReturnValue(of(page([row()])));
    const { el, component } = create();
    const changes: unknown[] = [];
    component.filtersChange.subscribe((f) => changes.push(f));

    (el.querySelector('[data-testid="chip-week"]') as HTMLButtonElement).click();
    expect(list).toHaveBeenCalledTimes(2);
    const query = list.mock.calls[1][0];
    expect(query.from).toBeTruthy();
    expect(query.to).toBeTruthy();
    expect(changes).toEqual([{ ...NO_FILTERS, thisWeek: true }]);
  });

  it('reports the number waiting in the summary line', () => {
    list.mockReturnValue(of(page([row(), row({ id: 's2' })], { totalItems: 2 })));
    const { el } = create({ initial: { awaiting: true } });

    expect(el.querySelector('[data-testid="submittal-summary"]')?.textContent).toContain('2 submittals waiting on the client.');
  });

  it('says so when nothing is waiting', () => {
    list.mockReturnValue(of(page([])));
    const { el } = create({ initial: { awaiting: true } });

    expect(el.querySelector('[data-testid="submittal-empty"]')?.textContent).toContain('Nothing is waiting on a client.');
  });

  it('shows an error with a retry', () => {
    list.mockReturnValue(throwError(() => new Error('boom')));
    const { el } = create();

    expect(el.querySelector('[data-testid="submittal-error"]')).not.toBeNull();
    list.mockReturnValue(of(page([row()])));
    (el.querySelector('[data-testid="submittal-error"] button') as HTMLButtonElement).click();
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('offers Update only to someone who may move cards', () => {
    list.mockReturnValue(of(page([row()])));
    const allowed = create({ canAnswer: true });
    expect(allowed.el.querySelector('[data-testid="submittal-answer"]')).not.toBeNull();
    TestBed.resetTestingModule();

    list.mockReturnValue(of(page([row()])));
    const denied = create({ canAnswer: false });
    expect(denied.el.querySelector('[data-testid="submittal-answer"]')).toBeNull();
  });

  it('opens the response dialog for the row, keeps the existing note, and reloads after saving', () => {
    list.mockReturnValue(of(page([row({ clientResponseNote: 'Reviewing Monday' })])));
    const { el, component, fixture } = create();

    ((el.querySelector('[data-testid="submittal-answer"]') as HTMLElement).querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();

    const dialog = component.answeringSubmittal()!;
    expect(dialog.id).toBe('s1');
    expect(dialog.ticketId).toBe('t1');
    expect(dialog.clientResponseNote).toBe('Reviewing Monday');
    expect(el.ownerDocument.querySelector('[data-testid="status-form"]')).not.toBeNull();

    component.answered();
    expect(component.answering()).toBeNull();
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('starts again from page 1 when the host changes the client', () => {
    list.mockReturnValue(of(page([row()])));
    const { fixture, component } = create({ clientId: 'c1' });
    component.pageNumber.set(3);

    // A host binding change (createComponent never runs ngOnChanges for the first input, so call it as Angular would).
    component.clientId = null;
    component.ngOnChanges({ clientId: new SimpleChange('c1', null, false) });
    fixture.detectChanges();

    expect(component.pageNumber()).toBe(1);
    expect(list.mock.calls[1][0].clientId).toBeUndefined();
  });

  it('debounces the search box', () => {
    vi.useFakeTimers();
    try {
      list.mockReturnValue(of(page([])));
      const { component } = create();

      component.onSearch('ort');
      component.onSearch('ortiz');
      expect(list).toHaveBeenCalledTimes(1);
      vi.advanceTimersByTime(300);

      expect(list).toHaveBeenCalledTimes(2);
      expect(list.mock.calls[1][0].search).toBe('ortiz');
    } finally {
      vi.useRealTimers();
    }
  });

  it('has an Export CSV button that sends the filters on screen (Chunk 59c)', () => {
    list.mockReturnValue(of(page([row()])));
    const { fixture } = create({ initial: { search: 'ada' } });
    const button = fixture.debugElement.query(By.directive(ExportCsvButtonComponent));
    expect(button.componentInstance.path()).toBe('/submittals/export');
    const params = (button.componentInstance.params() as () => Record<string, unknown>)();
    expect(params['Search']).toBe('ada');
  });
});
