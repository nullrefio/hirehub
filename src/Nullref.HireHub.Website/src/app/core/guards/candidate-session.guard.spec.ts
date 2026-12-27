import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  convertToParamMap,
  provideRouter,
} from '@angular/router';
import { CandidateSessionService } from '../candidate/candidate-session.service';
import { candidateSessionGuard } from './candidate-session.guard';

describe('candidateSessionGuard', () => {
  const isSignedIn = vi.fn<(slug: string) => boolean>();

  beforeEach(() => {
    isSignedIn.mockReset();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: CandidateSessionService, useValue: { isSignedIn } }],
    });
  });

  const run = () =>
    TestBed.runInInjectionContext(() =>
      candidateSessionGuard(
        { paramMap: convertToParamMap({ tenantSlug: 'acme' }) } as ActivatedRouteSnapshot,
        {} as RouterStateSnapshot,
      ),
    );

  it('allows a candidate signed in for the route tenant', () => {
    isSignedIn.mockReturnValue(true);
    expect(run()).toBe(true);
    expect(isSignedIn).toHaveBeenCalledWith('acme');
  });

  it('redirects to the tenant sign-in page otherwise', () => {
    isSignedIn.mockReturnValue(false);
    const result = run();
    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/careers/acme/my');
  });
});
