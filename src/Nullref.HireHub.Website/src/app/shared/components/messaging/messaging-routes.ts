import { UrlMatchResult, UrlSegment } from '@angular/router';

/**
 * Matches `messages` and `messages/:conversationId` with ONE route config, so opening a
 * conversation from the list re-uses the inbox component instead of rebuilding it (two separate
 * `path` routes would tear the component, the list and its polling down on every click).
 */
export function staffMessagesMatcher(segments: UrlSegment[]): UrlMatchResult | null {
  if (segments.length < 1 || segments.length > 2 || segments[0].path !== 'messages') {
    return null;
  }
  return segments.length === 2
    ? { consumed: segments, posParams: { conversationId: segments[1] } }
    : { consumed: segments };
}

/**
 * Matches `careers/:tenantSlug/my/messages` and `careers/:tenantSlug/my/messages/:conversationId`.
 * The literal `careers/:tenantSlug/my/messages/new` route must be declared before this one.
 */
export function candidateMessagesMatcher(segments: UrlSegment[]): UrlMatchResult | null {
  if (
    (segments.length !== 4 && segments.length !== 5) ||
    segments[0].path !== 'careers' ||
    segments[2].path !== 'my' ||
    segments[3].path !== 'messages'
  ) {
    return null;
  }
  const posParams: Record<string, UrlSegment> = { tenantSlug: segments[1] };
  if (segments.length === 5) {
    posParams['conversationId'] = segments[4];
  }
  return { consumed: segments, posParams };
}
