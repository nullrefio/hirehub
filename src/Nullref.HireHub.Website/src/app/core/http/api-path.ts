import { environment } from '../../../environments/environment';

/**
 * True when `url` is the API's `/{segment}` area or anything below it, e.g. segment 'candidate'
 * matches `${apiBaseUrl}/candidate/me?x=1` but not `${apiBaseUrl}/users?next=/candidate/` and not
 * `${apiBaseUrl}/candidates` (a different, staff-only area). The query string and fragment are
 * ignored, so a `/candidate/` inside them can never trigger (or dodge) a rule.
 */
export function isApiArea(url: string, segment: string): boolean {
  const path = url.split(/[?#]/, 1)[0].toLowerCase();
  const prefix = `${environment.apiBaseUrl.replace(/\/+$/, '')}/${segment}`.toLowerCase();
  return path === prefix || path.startsWith(`${prefix}/`);
}
