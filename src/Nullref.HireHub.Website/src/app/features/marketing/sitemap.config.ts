/**
 * Single source of truth for public/sitemap.xml (Chunk 49b follow-up).
 *
 * NO imports on purpose: scripts/generate-sitemap.mjs loads this file directly with Node's
 * built-in TypeScript type stripping (Node >= 22.18), so it must stay plain, erasable TS.
 *
 * SITEMAP_PATHS lists ONLY public, indexable marketing pages ('' is the home page). When you add
 * a marketing route to app.routes.ts, add it here; sitemap.spec.ts fails if you forget.
 * Never list authenticated app routes, /login, /create-tenant (and its /signup redirect),
 * careers/apply/portal/scheduling/offer pages (tenant-branded, per-tenant).
 */
export const SITEMAP_PATHS: string[] = [
  '',
  'product',
  'why-hirehub',
  'who-its-for',
  'security',
  'candidate-experience',
  'reporting',
  'compliance',
  'integrations',
  'healthcare',
  'ai',
  'demo',
  'about',
  'contact',
  'changelog',
  'switch',
  'terms',
  'privacy',
  'privacy-app',
  'cookies',
  'dpa',
];

/**
 * Marketing-layout routes that are deliberately NOT in the sitemap. sitemap.spec.ts requires every
 * marketing-layout page to be in exactly one of the two lists.
 */
export const SITEMAP_EXCLUDED_PATHS: string[] = ['login', 'create-tenant'];
