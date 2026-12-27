import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { TicketCompareModel } from '../../../api/models/ticket-compare-model';
import { TicketService } from '../ticket.service';
import { COMPARE_PRINT_BODY_CLASS, COMPARE_PRINT_PAGE_CSS, CompareDialogComponent } from './compare-dialog';

function makeModel(over: Partial<TicketCompareModel> = {}): TicketCompareModel {
  const base = {
    candidateId: 'c',
    stageName: 'Phone screen',
    stageKind: StageKindConstants.Active,
    daysInStage: 2,
    readinessMissing: [],
    licenceStates: ['CA'],
    scorecardCount: 0,
    recommendYes: 0,
    recommendNo: 0,
    averages: [],
    submittals: [],
  };
  return {
    generatedAt: '2026-10-09T12:00:00Z',
    jobId: 'j1',
    jobTitle: 'Staff Nurse',
    clientName: 'Mercy Health',
    canViewRates: false,
    canViewCandidateFacts: true,
    scaleMax: 4,
    scorecardAttributes: [],
    columns: [
      { ...base, ticketId: 't1', candidateName: 'Ada Lovelace' },
      { ...base, ticketId: 't2', candidateName: 'Grace Hopper' },
    ],
    ...over,
  } as TicketCompareModel;
}

describe('CompareDialogComponent', () => {
  let fixture: ComponentFixture<CompareDialogComponent>;
  let compare: ReturnType<typeof vi.fn>;

  function create(result: unknown = of(makeModel())) {
    compare = vi.fn(() => result);
    TestBed.configureTestingModule({ imports: [CompareDialogComponent], providers: [provideRouter([{ path: 'tickets/:id', children: [] }]), { provide: TicketService, useValue: { compare } }] });
    fixture = TestBed.createComponent(CompareDialogComponent);
    fixture.componentRef.setInput('ticketIds', ['t1', 't2']);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  it('asks the server for the selected tickets in order', () => {
    create();
    expect(compare).toHaveBeenCalledWith(['t1', 't2']);
  });

  it('shows a loading line while it waits', () => {
    create(NEVER);
    expect(q('compare-loading')?.getAttribute('aria-busy')).toBe('true');
  });

  it('shows one column per candidate with a row header per fact', () => {
    create();
    const heads = Array.from(el().querySelectorAll('thead th')).map((h) => h.textContent?.trim());
    expect(heads).toContain('Ada Lovelace');
    expect(heads).toContain('Grace Hopper');
    expect(q('compare-headline')?.textContent).toContain('Staff Nurse (Mercy Health)');
    expect(q('compare-row-licences')?.querySelector('th')?.getAttribute('scope')).toBe('row');
    expect(q('compare-row-licences')?.textContent).toContain('CA');
    expect(q('compare-row-rate')).toBeNull();
  });

  it('links each candidate to the ticket and closes when followed', async () => {
    const c = create();
    const closed = vi.fn();
    c.closed.subscribe(closed);
    const link = el().querySelector('thead a') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/tickets/t1');
    link.click();
    expect(closed).toHaveBeenCalled();
    await fixture.whenStable();
  });

  it('shows the rate row only when the server allows rates', () => {
    create(of(makeModel({ canViewRates: true })));
    expect(q('compare-row-rate')?.textContent).toContain('No rate presented');
  });

  it('shows the server\'s reason when the comparison is refused', () => {
    create(throwError(() => ({ status: 422, error: { message: 'Only candidates on the same job can be compared.' } })));
    expect(q('compare-error')?.textContent).toBeTruthy();
    expect(q('compare-table')).toBeNull();
  });

  describe('printable form', () => {
    afterEach(() => {
      window.dispatchEvent(new Event('afterprint'));
      vi.restoreAllMocks();
    });

    it('has a Print button that opens the browser print dialog', () => {
      create();
      const print = vi.spyOn(window, 'print').mockImplementation(() => undefined);
      const button = q('compare-print')!.querySelector('button')!;
      expect(button.textContent?.trim()).toBe('Print');
      button.click();
      expect(print).toHaveBeenCalledTimes(1);
    });

    it('disables Print until the comparison has loaded', () => {
      create(NEVER);
      expect(q('compare-print')!.querySelector('button')!.disabled).toBe(true);
    });

    it('marks the print area, with a title, the date, a Decision row and notes lines that are only for paper', () => {
      create();
      const area = q('compare-print-area')!;
      expect(area.contains(q('compare-table'))).toBe(true);
      expect(area.contains(q('compare-headline'))).toBe(true);
      expect(q('compare-print-title')?.textContent).toContain('Candidate comparison');
      expect(q('compare-print-title')?.classList).toContain('compare__print-only');
      expect(q('compare-print-date')?.textContent).toContain('2026');
      const decision = q('compare-row-decision')!;
      expect(decision.querySelector('th')?.getAttribute('scope')).toBe('row');
      expect(decision.querySelector('th')?.textContent?.trim()).toBe('Decision');
      expect(decision.querySelectorAll('td').length).toBe(2);
      expect(decision.classList).toContain('compare__print-only');
      expect(q('compare-notes')?.classList).toContain('compare__print-only');
      expect(q('compare-notes')?.querySelectorAll('.compare__notes-line').length).toBeGreaterThanOrEqual(4);
    });

    it('keeps the buttons outside the print area and marks them to be hidden on paper', () => {
      create();
      expect(q('compare-print-area')!.contains(q('compare-print'))).toBe(false);
      expect(q('compare-print')!.closest('.compare__actions')).not.toBeNull();
    });

    it('prepares the page on beforeprint (body class, landscape @page) and cleans up on afterprint', () => {
      create();
      window.dispatchEvent(new Event('beforeprint'));
      expect(document.body.classList).toContain(COMPARE_PRINT_BODY_CLASS);
      expect(document.getElementById('compare-print-page-style')?.textContent).toBe(COMPARE_PRINT_PAGE_CSS);
      expect(COMPARE_PRINT_PAGE_CSS).toContain('landscape');
      window.dispatchEvent(new Event('afterprint'));
      expect(document.body.classList).not.toContain(COMPARE_PRINT_BODY_CLASS);
      expect(document.getElementById('compare-print-page-style')).toBeNull();
    });

    it('removes the print preparation when the dialog is destroyed', () => {
      create();
      window.dispatchEvent(new Event('beforeprint'));
      fixture.destroy();
      expect(document.body.classList).not.toContain(COMPARE_PRINT_BODY_CLASS);
    });

    it('prints four candidates as four columns, rates only when the server sent them', () => {
      const four = makeModel().columns[0];
      const columns = ['t1', 't2', 't3', 't4'].map((id, i) => ({ ...four, ticketId: id, candidateName: `Nurse ${i + 1}` }));
      create(of(makeModel({ columns, canViewRates: false })));
      expect(el().querySelectorAll('thead th').length).toBe(5);
      expect(q('compare-row-decision')!.querySelectorAll('td').length).toBe(4);
      expect(q('compare-row-rate')).toBeNull();
    });
  });

  it('closes from the Close button', () => {
    const c = create();
    const closed = vi.fn();
    c.closed.subscribe(closed);
    q('compare-close')!.querySelector('button')!.click();
    expect(closed).toHaveBeenCalled();
  });
});
