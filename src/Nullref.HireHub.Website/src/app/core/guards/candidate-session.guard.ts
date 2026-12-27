import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { CandidateSessionService } from '../candidate/candidate-session.service';

/** Lets a candidate into the hub only with an unexpired session for this route's tenant. */
export const candidateSessionGuard: CanActivateFn = (route) => {
  const session = inject(CandidateSessionService);
  const router = inject(Router);
  const tenantSlug = route.paramMap.get('tenantSlug') ?? '';

  if (session.isSignedIn(tenantSlug)) {
    return true;
  }

  return router.createUrlTree(['/careers', tenantSlug, 'my']);
};
