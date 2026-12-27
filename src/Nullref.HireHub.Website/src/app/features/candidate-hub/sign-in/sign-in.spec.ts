import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { PublicCandidateAuthService } from '../../../api/services/public-candidate-auth.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { CareersService, PublicCompanyModel } from '../../careers/careers.service';
import { CandidateSignInComponent } from './sign-in';

const CONFIRMATION =
  "If that email has an application with us, we've sent a sign-in link that expires in 15 minutes.";

describe('CandidateSignInComponent', () => {
  const requestLink = vi.fn<(p: unknown) => Observable<void>>();
  const getCompany = vi.fn<(slug: string) => Observable<PublicCompanyModel>>();

  function create(before?: () => void) {
    TestBed.configureTestingModule({
      imports: [CandidateSignInComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme' }) } },
        },
        {
          provide: PublicCandidateAuthService,
          useValue: { apiV1PublicTenantSlugCandidateAuthRequestLinkPost: requestLink },
        },
        { provide: CareersService, useValue: { getCompany } },
      ],
    });
    before?.();
    const fixture = TestBed.createComponent(CandidateSignInComponent);
    fixture.detectChanges();
    return fixture;
  }

  const text = (f: { nativeElement: unknown }) => (f.nativeElement as HTMLElement).textContent ?? '';

  beforeEach(() => {
    sessionStorage.clear();
    requestLink.mockReset();
    getCompany.mockReset();
    getCompany.mockReturnValue(throwError(() => new Error('no branding')));
  });
  afterEach(() => sessionStorage.clear());

  it('blocks submit for an invalid email without calling the API', () => {
    const fixture = create();
    const c = fixture.componentInstance;
    c.form.controls.email.setValue('nope');
    c.submit();
    expect(requestLink).not.toHaveBeenCalled();
    expect(c.sent()).toBe(false);
  });

  it('requests a link and shows the confirmation', () => {
    requestLink.mockReturnValue(of(undefined));
    const fixture = create();
    const c = fixture.componentInstance;
    c.form.controls.email.setValue('  jo@example.com ');
    c.submit();
    fixture.detectChanges();
    expect(requestLink).toHaveBeenCalledWith({
      tenantSlug: 'acme',
      body: { email: 'jo@example.com' },
    });
    expect(text(fixture)).toContain(CONFIRMATION);
  });

  it('shows the identical confirmation when the API fails (4xx/5xx)', () => {
    requestLink.mockReturnValue(of(undefined));
    const ok = create();
    ok.componentInstance.form.controls.email.setValue('jo@example.com');
    ok.componentInstance.submit();
    ok.detectChanges();
    const okHtml = (ok.nativeElement as HTMLElement).querySelector('.hub-page__confirmation')!.innerHTML;

    for (const status of [400, 404, 500]) {
      TestBed.resetTestingModule();
      requestLink.mockReturnValue(throwError(() => new HttpErrorResponse({ status })));
      const bad = create();
      bad.componentInstance.form.controls.email.setValue('jo@example.com');
      bad.componentInstance.submit();
      bad.detectChanges();
      const badHtml = (bad.nativeElement as HTMLElement).querySelector('.hub-page__confirmation')!.innerHTML;
      expect(badHtml.replace(/<!--.*?-->/g, '')).toBe(okHtml.replace(/<!--.*?-->/g, ''));
    }
  });

  it('shows a generic retry message (not the confirmation) on 429', () => {
    requestLink.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 429 })));
    const fixture = create();
    const c = fixture.componentInstance;
    c.form.controls.email.setValue('jo@example.com');
    c.submit();
    fixture.detectChanges();
    expect(c.sent()).toBe(false);
    expect(c.submitting()).toBe(false);
    expect(text(fixture)).toContain('Too many requests');
    expect(text(fixture)).not.toContain(CONFIRMATION);
  });

  it('ignores a second submit while one is in flight', () => {
    requestLink.mockReturnValue(new Observable<void>(() => undefined));
    const fixture = create();
    const c = fixture.componentInstance;
    c.form.controls.email.setValue('jo@example.com');
    c.submit();
    c.submit();
    expect(requestLink).toHaveBeenCalledTimes(1);
  });

  it('redirects to the applications page when already signed in for this tenant', () => {
    const navigate = vi.fn().mockResolvedValue(true);
    create(() => {
      TestBed.inject(CandidateSessionService).start({
        accessToken: 't',
        expiresAtUtc: new Date(Date.now() + 3600_000).toISOString(),
        tenantSlug: 'acme',
      });
      vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation(navigate);
    });
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my', 'applications'], {
      replaceUrl: true,
    });
  });

  it('shows branding when the public company lookup works', () => {
    getCompany.mockReturnValue(
      of({ name: 'Acme Corp', logoUrl: null, primaryColorHex: '#123456' } as PublicCompanyModel),
    );
    const fixture = create();
    expect(text(fixture)).toContain('Acme Corp');
  });
});
