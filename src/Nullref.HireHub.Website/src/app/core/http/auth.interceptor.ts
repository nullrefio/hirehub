import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { AuthService } from '../auth/auth.service';
import { isApiArea } from './api-path';

/**
 * Attaches the staff bearer token (when present) to outgoing API requests, except the candidate
 * and public areas: a signed-in recruiter's staff token must never travel to candidate endpoints
 * (which use their own scheme) or to anonymous public endpoints.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (isApiArea(req.url, 'candidate') || isApiArea(req.url, 'public')) {
    return next(req);
  }

  const auth = inject(AuthService);
  const token = auth.token();

  if (!token) {
    return next(req);
  }

  return next(
    req.clone({
      setHeaders: { Authorization: `Bearer ${token}` },
    }),
  );
};
