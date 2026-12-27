import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { PendingApprovalOffer } from '../../shared/models/offer';
import { TicketService } from '../board/ticket.service';
import { ApprovalsComponent } from './approvals';

const offer = (over: Partial<PendingApprovalOffer> = {}): PendingApprovalOffer => ({
  offerId: 'o1',
  ticketId: 't1',
  candidateId: 'c1',
  candidateDisplayName: 'Alice Smith',
  jobId: 'j1',
  jobTitle: 'Engineer',
  compensationAmount: 120000,
  compensationCurrency: 'USD',
  startDate: '2026-10-01',
  submittedForApprovalAt: '2026-09-20T00:00:00Z',
  ...over,
});

describe('ApprovalsComponent', () => {
  const getPending = vi.fn<() => Observable<PendingApprovalOffer[]>>();

  function create() {
    TestBed.configureTestingModule({
      imports: [ApprovalsComponent],
      providers: [provideRouter([]), { provide: TicketService, useValue: { getPendingApprovalOffers: getPending } }],
    });
    const fixture = TestBed.createComponent(ApprovalsComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => getPending.mockReset());

  it('loads the pending offers and renders them', () => {
    getPending.mockReturnValue(of([offer(), offer({ offerId: 'o2', candidateDisplayName: 'Bob Jones' })]));
    const fixture = create();
    const c = fixture.componentInstance;
    expect(c.loading()).toBe(false);
    expect(c.loadError()).toBe(false);
    expect(c.offers()).toHaveLength(2);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Alice Smith');
    expect(text).toContain('Bob Jones');
  });

  it('shows an empty list without an error when nothing is pending', () => {
    getPending.mockReturnValue(of([]));
    const c = create().componentInstance;
    expect(c.offers()).toEqual([]);
    expect(c.loadError()).toBe(false);
    expect(c.loading()).toBe(false);
  });

  it('sets loadError and stops loading when the request fails', () => {
    getPending.mockReturnValue(throwError(() => ({ status: 403 })));
    const c = create().componentInstance;
    expect(c.loadError()).toBe(true);
    expect(c.loading()).toBe(false);
    expect(c.offers()).toEqual([]);
  });

  describe('compensationDisplay', () => {
    beforeEach(() => getPending.mockReturnValue(of([])));

    it('formats currency and amount', () => {
      expect(create().componentInstance.compensationDisplay(offer())).toBe(
        `USD ${(120000).toLocaleString()}`,
      );
    });

    it('shows Hidden when either field is masked (null)', () => {
      const c = create().componentInstance;
      expect(c.compensationDisplay(offer({ compensationAmount: null }))).toBe('Hidden');
      expect(c.compensationDisplay(offer({ compensationCurrency: null }))).toBe('Hidden');
    });

    it('does not treat a real zero amount as hidden', () => {
      expect(create().componentInstance.compensationDisplay(offer({ compensationAmount: 0 }))).toBe(
        'USD 0',
      );
    });
  });

  it('shows a skeleton table (not the empty state) while loading', () => {
    getPending.mockReturnValue(NEVER);
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('app-skeleton-table[aria-busy="true"]')).not.toBeNull();
    expect(el.querySelector('table')).toBeNull();
    expect(el.textContent).not.toContain('No offers pending approval.');
  });
});
