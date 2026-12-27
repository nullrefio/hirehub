import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { DemoCandidateLinkModel } from '../../api/models/demo-candidate-link-model';
import { DemoStaffAccountModel } from '../../api/models/demo-staff-account-model';
import { LoginResponseModel } from '../../api/models/login-response-model';
import { PublicCandidateAuthService } from '../../api/services/public-candidate-auth.service';
import { PublicDemoService } from '../../api/services/public-demo.service';
import { CurrentUser } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { DemoPickerComponent } from './demo-picker';

describe('DemoPickerComponent', () => {
  const staffAccounts = vi.fn<() => Observable<DemoStaffAccountModel[]>>();
  const staffLogin = vi.fn<(p: { body: { key: string } }) => Observable<LoginResponseModel>>();
  const demoLinks = vi.fn<(p: { tenantSlug: string }) => Observable<DemoCandidateLinkModel[]>>();
  const establishSession = vi.fn<(r: { accessToken: string }) => Observable<CurrentUser>>();

  function account(key: string, tenantSlug: string, tenantName: string, displayName: string): DemoStaffAccountModel {
    return { key, tenantSlug, tenantName, displayName, persona: 'Recruiter', title: 'Senior Recruiter', blurb: 'Runs hiring.' };
  }

  function link(slug: string, name: string, token: string): DemoCandidateLinkModel {
    return {
      name,
      email: `${name.toLowerCase().replace(' ', '.')}@example.test`,
      summary: `${name} summary`,
      token,
      expiresAtUtc: '2026-09-29T12:00:00Z',
      tenantSlug: slug,
    };
  }

  function create() {
    TestBed.configureTestingModule({
      imports: [DemoPickerComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { establishSession } },
        {
          provide: PublicDemoService,
          useValue: {
            apiV1PublicDemoStaffAccountsGet: staffAccounts,
            apiV1PublicDemoStaffLoginPost: staffLogin,
          },
        },
        {
          provide: PublicCandidateAuthService,
          useValue: { apiV1PublicTenantSlugCandidateAuthDemoLinksGet: demoLinks },
        },
      ],
    });
    const fixture = TestBed.createComponent(DemoPickerComponent);
    fixture.detectChanges();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    return { c: fixture.componentInstance, fixture, navigate, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    staffAccounts.mockReset();
    staffLogin.mockReset();
    demoLinks.mockReset();
    establishSession.mockReset();
    staffAccounts.mockReturnValue(
      of([
        account('bw-recruiter', 'brightwater-analytics', 'Brightwater Analytics', 'Riley Chen'),
        account('bw-admin', 'brightwater-analytics', 'Brightwater Analytics', 'Alex Morgan'),
        account('cg-admin', 'cedar-grove-health', 'Cedar Grove Health', 'Helen Brooks'),
      ]),
    );
    demoLinks.mockImplementation(({ tenantSlug }) => of([link(tenantSlug, 'Sam Rivera', `tok-${tenantSlug}`)]));
  });

  describe('staff group', () => {
    it('renders persona cards grouped by company, with names and no email or password', () => {
      const { el } = create();
      const groups = Array.from(el.querySelectorAll('[data-testid="staff-section"] .demo-picker__tenant'));
      expect(groups.map((g) => g.getAttribute('data-tenant'))).toEqual([
        'brightwater-analytics',
        'cedar-grove-health',
      ]);
      expect(groups[0].querySelectorAll('button.demo-card').length).toBe(2);
      const staff = el.querySelector('[data-testid="staff-section"]')!;
      expect(staff.textContent).toContain('Riley Chen');
      expect(staff.textContent).toContain('Senior Recruiter');
      expect(staff.textContent).not.toContain('@');
      expect(staff.textContent?.toLowerCase()).not.toContain('password');
    });

    it('a click signs in with the key, stores the session and opens My Desk', () => {
      staffLogin.mockReturnValue(of({ accessToken: 'tok', expiresAtUtc: 'x', userId: 'u', tenantId: 't' }));
      establishSession.mockReturnValue(of({} as CurrentUser));
      const { fixture, navigate } = create();

      fixture.debugElement.query(By.css('button[data-key="bw-admin"]')).nativeElement.click();

      expect(staffLogin).toHaveBeenCalledWith({ body: { key: 'bw-admin' } });
      expect(establishSession).toHaveBeenCalledWith(expect.objectContaining({ accessToken: 'tok' }));
      expect(navigate).toHaveBeenCalledWith(['/desk']);
    });

    it('shows a spinner on the clicked card and disables the others while signing in', () => {
      staffLogin.mockReturnValue(new Observable<LoginResponseModel>());
      const { fixture, el, navigate } = create();

      fixture.debugElement.query(By.css('button[data-key="bw-recruiter"]')).nativeElement.click();
      fixture.detectChanges();

      const clicked = el.querySelector('button[data-key="bw-recruiter"]')!;
      expect(clicked.querySelector('.demo-card__spinner')).not.toBeNull();
      expect(clicked.textContent).toContain('Signing in');
      expect(el.querySelector('button[data-key="bw-admin"]')!.hasAttribute('disabled')).toBe(true);
      expect(el.querySelectorAll('.demo-card__spinner').length).toBe(1);
      expect(navigate).not.toHaveBeenCalled();
    });

    it('shows an error and re-enables the cards when the sign-in fails', () => {
      staffLogin.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
      const { fixture, el, navigate } = create();

      fixture.debugElement.query(By.css('button[data-key="bw-admin"]')).nativeElement.click();
      fixture.detectChanges();

      expect(el.querySelector('[role="alert"]')!.textContent).toContain('not available');
      expect(el.querySelector('button[data-key="bw-admin"]')!.hasAttribute('disabled')).toBe(false);
      expect(navigate).not.toHaveBeenCalled();
      expect(establishSession).not.toHaveBeenCalled();
    });

    it('is hidden when the staff-accounts call 404s, while the candidate group stays', () => {
      staffAccounts.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
      const { el } = create();
      expect(el.querySelector('[data-testid="staff-section"]')).toBeNull();
      expect(el.querySelector('button.demo-card')).toBeNull();
      expect(el.querySelector('[data-testid="candidate-section"]')).not.toBeNull();
      expect(el.querySelector('[data-testid="demo-unavailable"]')).toBeNull();
    });
  });

  describe('candidate group', () => {
    it('shows the Sample badge, the mock email and links to verify with the token fragment', () => {
      const { fixture, el } = create();
      const candidates = el.querySelector('[data-testid="candidate-section"]')!;
      expect(candidates.querySelector('h2')!.textContent).toContain('For candidates');
      expect(candidates.querySelector('.demo-picker__badge')!.textContent).toContain('Sample');
      expect(candidates.querySelector('.demo-picker__mail')).not.toBeNull();
      expect(demoLinks).toHaveBeenCalledWith({ tenantSlug: 'brightwater-analytics' });
      expect(demoLinks).toHaveBeenCalledWith({ tenantSlug: 'cedar-grove-health' });
      const anchors = fixture.debugElement
        .queryAll(By.css('a.demo-picker__link-btn'))
        .map((d) => d.nativeElement as HTMLAnchorElement);
      expect(anchors.map((a) => a.getAttribute('href'))).toEqual([
        '/careers/brightwater-analytics/my/verify#token=tok-brightwater-analytics',
        '/careers/cedar-grove-health/my/verify#token=tok-cedar-grove-health',
      ]);
      expect(el.textContent).toContain('Sam Rivera summary');
    });

    it('keeps a tenant whose call fails as an unavailable note, next to the working one', () => {
      demoLinks.mockImplementation(({ tenantSlug }) =>
        tenantSlug === 'cedar-grove-health'
          ? throwError(() => new HttpErrorResponse({ status: 404 }))
          : of([link(tenantSlug, 'Sam Rivera', 't1')]),
      );
      const { el } = create();
      expect(el.querySelectorAll('a.demo-picker__link-btn').length).toBe(1);
      expect(el.querySelector('[data-testid="candidate-section"] [data-tenant="cedar-grove-health"]')!.textContent).toContain(
        'Sample links are unavailable on this environment.',
      );
    });

    it('is hidden when every demo-links call fails', () => {
      demoLinks.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
      const { el, c } = create();
      expect(c.candidatesAvailable()).toBe(false);
      expect(el.querySelector('[data-testid="candidate-section"]')).toBeNull();
      expect(el.querySelector('[data-testid="staff-section"]')).not.toBeNull();
    });

    it('shows a loading message until the calls complete', () => {
      demoLinks.mockReturnValue(new Observable<DemoCandidateLinkModel[]>());
      const { c } = create();
      expect(c.candidateLoading()).toBe(true);
    });

    it('refresh re-fetches and replaces the tokens', () => {
      const { fixture, c } = create();
      expect(demoLinks).toHaveBeenCalledTimes(2);
      demoLinks.mockImplementation(({ tenantSlug }) => of([link(tenantSlug, 'Sam Rivera', `new-${tenantSlug}`)]));
      c.loadCandidateLinks();
      fixture.detectChanges();
      expect(demoLinks).toHaveBeenCalledTimes(4);
      const first = fixture.nativeElement.querySelector('a.demo-picker__link-btn') as HTMLAnchorElement;
      expect(first.getAttribute('href')).toContain('token=new-brightwater-analytics');
    });

    it('the refresh button triggers a re-fetch', () => {
      const { fixture } = create();
      fixture.debugElement.query(By.css('.demo-picker__samples-head button')).nativeElement.click();
      expect(demoLinks).toHaveBeenCalledTimes(4);
    });
  });

  describe('tabs', () => {
    const visible = (el: HTMLElement, testid: string) =>
      !(el.querySelector(`[data-testid="${testid}"]`) as HTMLElement).hidden;

    it('shows recruiters first, and switches to candidates on click', () => {
      const { fixture, el } = create();
      const tabs = el.querySelectorAll('[role="tab"]');
      expect(tabs.length).toBe(2);
      expect(tabs[0].getAttribute('aria-selected')).toBe('true');
      expect(visible(el, 'staff-section')).toBe(true);
      expect(visible(el, 'candidate-section')).toBe(false);

      (tabs[1] as HTMLElement).click();
      fixture.detectChanges();

      expect(tabs[1].getAttribute('aria-selected')).toBe('true');
      expect(visible(el, 'staff-section')).toBe(false);
      expect(visible(el, 'candidate-section')).toBe(true);
    });

    it('arrow keys move between the tabs', () => {
      const { fixture, el } = create();
      const list = el.querySelector('[role="tablist"]')!;
      list.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
      fixture.detectChanges();
      expect(visible(el, 'candidate-section')).toBe(true);
    });

    it('has no tabs when only one group is available', () => {
      staffAccounts.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
      const { el } = create();
      expect(el.querySelector('[role="tablist"]')).toBeNull();
      expect(visible(el, 'candidate-section')).toBe(true);
    });
  });

  it('says the demo is off when neither group is available', () => {
    staffAccounts.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
    demoLinks.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
    const { el } = create();
    expect(el.querySelector('[data-testid="staff-section"]')).toBeNull();
    expect(el.querySelector('[data-testid="candidate-section"]')).toBeNull();
    expect(el.querySelector('[data-testid="demo-unavailable"]')!.textContent).toContain('not switched on');
  });
});
