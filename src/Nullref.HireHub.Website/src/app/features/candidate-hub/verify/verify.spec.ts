import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { CandidateSessionModel } from '../../../api/models/candidate-session-model';
import { PublicCandidateAuthService } from '../../../api/services/public-candidate-auth.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { CandidateVerifyComponent } from './verify';

describe('CandidateVerifyComponent', () => {
  const verify = vi.fn<(p: unknown) => Observable<CandidateSessionModel>>();
  let navigate: ReturnType<typeof vi.spyOn>;

  function create(fragment: string | null) {
    TestBed.configureTestingModule({
      imports: [CandidateVerifyComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme' }), fragment },
          },
        },
        {
          provide: PublicCandidateAuthService,
          useValue: { apiV1PublicTenantSlugCandidateAuthVerifyPost: verify },
        },
      ],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(CandidateVerifyComponent);
    fixture.detectChanges();
    return fixture;
  }

  const el = (f: { nativeElement: unknown }) => f.nativeElement as HTMLElement;
  const button = (f: { nativeElement: unknown }) =>
    el(f).querySelector('button') as HTMLButtonElement | null;

  beforeEach(() => {
    sessionStorage.clear();
    verify.mockReset();
  });
  afterEach(() => sessionStorage.clear());

  it('strips the fragment from the address bar and does not call the API until Continue', () => {
    const fixture = create('token=abc123');
    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({ fragment: undefined, replaceUrl: true }),
    );
    expect(verify).not.toHaveBeenCalled();
    expect(button(fixture)?.textContent).toContain('Continue');
    expect(el(fixture).textContent).not.toContain('abc123');
  });

  it('on Continue posts the token, starts the session and goes to the applications page', () => {
    verify.mockReturnValue(
      of({
        accessToken: 'sess',
        expiresAtUtc: new Date(Date.now() + 3600_000).toISOString(),
        tenantSlug: 'acme',
      }),
    );
    const fixture = create('token=abc123');
    button(fixture)!.click();
    expect(verify).toHaveBeenCalledWith({ tenantSlug: 'acme', body: { token: 'abc123' } });
    expect(TestBed.inject(CandidateSessionService).isSignedIn('acme')).toBe(true);
    expect(navigate).toHaveBeenLastCalledWith(['/careers', 'acme', 'my', 'applications'], {
      replaceUrl: true,
    });
  });

  it('shows one generic message and a request-new-link button when verification fails', () => {
    verify.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400 })));
    const fixture = create('token=abc123');
    button(fixture)!.click();
    fixture.detectChanges();
    const text = el(fixture).textContent ?? '';
    expect(text).toContain('This link is invalid or has expired');
    expect(el(fixture).querySelector('a')?.getAttribute('href')).toBe('/careers/acme/my');
    expect(TestBed.inject(CandidateSessionService).isSignedIn('acme')).toBe(false);
    expect(button(fixture)).toBeNull();
  });

  it('shows the invalid message straight away when the link has no token', () => {
    const fixture = create(null);
    expect(el(fixture).textContent).toContain('This link is invalid or has expired');
    expect(navigate).not.toHaveBeenCalled();
    expect(verify).not.toHaveBeenCalled();
  });

  it('ignores a second Continue while the first is in flight', () => {
    verify.mockReturnValue(new Observable<CandidateSessionModel>(() => undefined));
    const fixture = create('token=abc123');
    fixture.componentInstance.onContinue();
    fixture.componentInstance.onContinue();
    expect(verify).toHaveBeenCalledTimes(1);
  });
});
