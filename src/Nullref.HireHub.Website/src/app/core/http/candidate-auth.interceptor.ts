import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { CandidateSessionService } from '../candidate/candidate-session.service';
import { isApiArea } from './api-path';

/**
 * Candidate-hub counterpart of authInterceptor: attaches the candidate token to
 * `${apiBaseUrl}/candidate/...` requests and to nothing else. A 401 there means the token is
 * missing or expired, so the session is cleared and the candidate is sent back to that tenant's
 * sign-in page; the error is rethrown so the caller can still stop its loading state.
 */
export const candidateAuthInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isApiArea(req.url, 'candidate')) {
    return next(req);
  }

  const session = inject(CandidateSessionService);
  const router = inject(Router);
  const token = session.validToken();
  const outgoing = token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(outgoing).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        const slug = session.tenantSlug();
        session.signOut();
        if (slug) {
          void router.navigate(['/careers', slug, 'my']);
        }
      }
      return throwError(() => error);
    }),
  );
};
