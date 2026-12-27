import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { PublicTicketStatusModel } from '../../api/models/public-ticket-status-model';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { PublicPortalService } from '../../api/services/public-portal.service';
import { CandidatePortalComponent } from './candidate-portal';

const status = (over: Partial<PublicTicketStatusModel> = {}): PublicTicketStatusModel => ({
  companyName: 'Acme',
  jobTitle: 'Engineer',
  stageKind: StageKindConstants.Active,
  stageLabel: 'Interviewing',
  ...over,
});

describe('CandidatePortalComponent', () => {
  const get = vi.fn<(p: unknown) => Observable<PublicTicketStatusModel>>();

  function create() {
    TestBed.configureTestingModule({
      imports: [CandidatePortalComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme', token: 'tok' }) } },
        },
        { provide: PublicPortalService, useValue: { apiV1PublicTenantSlugPortalTokenGet: get } },
      ],
    });
    const fixture = TestBed.createComponent(CandidatePortalComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => get.mockReset());

  it('loads the status using the route params and renders it', () => {
    get.mockReturnValue(of(status()));
    const fixture = create();
    const c = fixture.componentInstance;
    expect(get).toHaveBeenCalledWith({ tenantSlug: 'acme', token: 'tok' });
    expect(c.status()?.jobTitle).toBe('Engineer');
    expect(c.loading()).toBe(false);
    expect(c.notFound()).toBe(false);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Engineer');
    expect(text).toContain('Interviewing');
  });

  it('shows a busy skeleton while loading, without the not-found state', () => {
    get.mockReturnValue(NEVER);
    const fixture = create();
    const el = fixture.nativeElement as HTMLElement;
    expect(fixture.componentInstance.loading()).toBe(true);
    expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
    expect(el.textContent).not.toContain('Status Not Found');
  });

  it('shows the not-found state when the lookup fails', () => {
    get.mockReturnValue(throwError(() => ({ status: 404 })));
    const fixture = create();
    const c = fixture.componentInstance;
    expect(c.notFound()).toBe(true);
    expect(c.loading()).toBe(false);
    expect(c.status()).toBeNull();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Status Not Found');
  });

  it('renders the decision note and contact only when supplied', () => {
    get.mockReturnValue(
      of(status({ outcomeReasonName: 'Position filled', contactName: 'Pat', contactEmail: 'pat@acme.io' })),
    );
    const text = (create().nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Position filled');
    expect(text).toContain('Pat');
    expect(text).toContain('pat@acme.io');
  });

  it('omits the decision note and contact block when absent', () => {
    get.mockReturnValue(of(status()));
    const text = (create().nativeElement as HTMLElement).textContent ?? '';
    expect(text).not.toContain('Decision Note');
    expect(text).not.toContain('Recruiting Contact');
  });

  describe('getStageBadgeClass', () => {
    it.each([
      [StageKindConstants.Hired, 'portal-badge--hired'],
      [StageKindConstants.Rejected, 'portal-badge--rejected'],
      [StageKindConstants.Withdrawn, 'portal-badge--withdrawn'],
      [StageKindConstants.OnHold, 'portal-badge--on-hold'],
      [StageKindConstants.Active, 'portal-badge--active'],
      [null, 'portal-badge--active'],
      [undefined, 'portal-badge--active'],
    ])('maps %s to %s', (kind, expected) => {
      get.mockReturnValue(of(status()));
      expect(create().componentInstance.getStageBadgeClass(kind)).toBe(expected);
    });
  });
});
