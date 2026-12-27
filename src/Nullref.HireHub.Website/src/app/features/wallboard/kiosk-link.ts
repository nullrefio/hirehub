/** The URL fragment key that carries the kiosk token (`/wallboard/{tenant}#k={token}`). A fragment is never sent to a server and never appears in a server log. */
export const KIOSK_FRAGMENT_KEY = 'k';

/** The link to put on the TV: the wallboard page for this tenant with the token in the fragment. */
export function kioskLink(origin: string, tenantSlug: string, token: string): string {
  return `${origin.replace(/\/+$/, '')}/wallboard/${encodeURIComponent(tenantSlug)}#${KIOSK_FRAGMENT_KEY}=${encodeURIComponent(token)}`;
}

/** The kiosk token from a URL fragment (without the `#`), or null when it is missing or empty. */
export function readKioskToken(fragment: string | null | undefined): string | null {
  const token = new URLSearchParams(fragment ?? '').get(KIOSK_FRAGMENT_KEY);
  return token ? token : null;
}
