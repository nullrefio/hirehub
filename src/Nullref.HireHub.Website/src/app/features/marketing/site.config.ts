/**
 * Site-wide facts for the public pages -- the ONE place to change them.
 *
 * OWNER TO REVIEW before this site is shown to real prospects:
 *  - CONTACT_EMAIL is a PLACEHOLDER on the reserved ".example" domain. Every mailto link on
 *    /contact, /switch, /about and the legal pages reads it. There is deliberately no contact
 *    form and no backend endpoint; replace this with a real, monitored mailbox.
 *  - SITE_BASE_URL is a PLACEHOLDER too (reserved ".example" domain). scripts/generate-sitemap.mjs
 *    writes it into public/sitemap.xml and public/robots.txt; set the SITE_BASE_URL env var at
 *    build time or replace the value here with the real public origin (no trailing slash).
 *  - LEGAL_ENTITY is what the legal drafts call the company.
 */
export const CONTACT_EMAIL = 'hello@hirehub.example';

/** Public origin of the marketing site, no trailing slash. PLACEHOLDER: replace before launch. */
export const SITE_BASE_URL = 'https://hirehub.example';

export const LEGAL_ENTITY = 'Nullref';

/** Builds a mailto: link with an optional subject and body. */
export function mailto(subject?: string, body?: string): string {
  const params: string[] = [];
  if (subject) params.push('subject=' + encodeURIComponent(subject));
  if (body) params.push('body=' + encodeURIComponent(body));
  return `mailto:${CONTACT_EMAIL}${params.length ? '?' + params.join('&') : ''}`;
}
