import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { Company } from '../../shared/models/company';
import { GhostedTicket } from '../../shared/models/ticket';
import { AuthService } from '../../core/auth/auth.service';
import { CompanyService } from '../admin/company/company.service';
import { TicketService } from '../board/ticket.service';
import { GhostedComponent } from './ghosted';

const row = (over: Partial<GhostedTicket> = {}): GhostedTicket => ({
  ticketId: 't1',
  candidateId: 'c1',
  candidateDisplayName: 'Alice Smith',
  jobId: 'j1',
  jobTitle: 'Engineer',
  stageId: 's1',
  stageName: 'Interview',
  daysSinceEnteredStage: 12,
  ...over,
});

describe('GhostedComponent', () => {
  const getGhosted = vi.fn<() => Observable<GhostedTicket[]>>();
  const getCompany = vi.fn<() => Observable<Company>>();

  function create() {
    TestBed.configureTestingModule({
      imports: [GhostedComponent],
      providers: [
        provideRouter([]),
        { provide: TicketService, useValue: { getGhosted } },
        { provide: CompanyService, useValue: { get: getCompany } },
        { provide: AuthService, useValue: { hasPermission: () => true, currentUser: () => ({ userId: 'u1' }) } },
      ],
    });
    const fixture = TestBed.createComponent(GhostedComponent);
    fixture.detectChanges();
    return fixture;
  }

  const company = (enabled: boolean) => ({ guaranteedOutcomeNotificationEnabled: enabled }) as Company;

  beforeEach(() => {
    getGhosted.mockReset().mockReturnValue(of([]));
    getCompany.mockReset().mockReturnValue(of(company(false)));
  });

  it('loads tickets and clears loading', () => {
    getGhosted.mockReturnValue(of([row(), row({ ticketId: 't2', candidateDisplayName: 'Bob Jones' })]));
    const fixture = create();
    const c = fixture.componentInstance;
    expect(c.tickets().length).toBe(2);
    expect(c.loading()).toBe(false);
    expect(c.loadError()).toBe(false);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Alice Smith');
    expect(text).toContain('Bob Jones');
  });

  it('flags a load error and shows an empty list when the fetch fails', () => {
    getGhosted.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create().componentInstance;
    expect(c.loadError()).toBe(true);
    expect(c.tickets()).toEqual([]);
    expect(c.loading()).toBe(false);
  });

  it('reflects the company feature flag', () => {
    getCompany.mockReturnValue(of(company(true)));
    expect(create().componentInstance.featureEnabled()).toBe(true);
  });

  it('keeps the feature flag off when the company is disabled', () => {
    expect(create().componentInstance.featureEnabled()).toBe(false);
  });

  it('keeps the feature flag off when the company lookup fails', () => {
    getCompany.mockReturnValue(throwError(() => ({ status: 403 })));
    const c = create().componentInstance;
    expect(c.featureEnabled()).toBe(false);
    expect(c.loadError()).toBe(false);
  });

  it('shows a skeleton table (not the empty state) while loading', () => {
    getGhosted.mockReturnValue(NEVER);
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('app-skeleton-table[aria-busy="true"]')).not.toBeNull();
    expect(el.querySelector('table')).toBeNull();
    expect(el.textContent).not.toContain('No ghosted candidates');
  });
});
