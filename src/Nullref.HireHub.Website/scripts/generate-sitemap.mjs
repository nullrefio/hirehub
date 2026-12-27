// Generates public/sitemap.xml and public/robots.txt from the marketing sitemap list.
// Run by `npm run sitemap` and automatically before `npm run build` (prebuild).
//
// Sources (single source of truth, no duplicated lists):
//   paths     -> src/app/features/marketing/sitemap.config.ts   (SITEMAP_PATHS)
//   base URL  -> env SITE_BASE_URL, else SITE_BASE_URL in src/app/features/marketing/site.config.ts
//                (placeholder https://hirehub.example -- REPLACE before launch)
// Needs Node >= 22.18 (native TypeScript type stripping) to import the two .ts files.
import { writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const marketing = join(root, 'src/app/features/marketing');
const { SITEMAP_PATHS } = await import(pathToFileURL(join(marketing, 'sitemap.config.ts')).href);
const { SITE_BASE_URL } = await import(pathToFileURL(join(marketing, 'site.config.ts')).href);

const baseUrl = (process.env.SITE_BASE_URL || SITE_BASE_URL).trim().replace(/\/+$/, '');
if (!/^https?:\/\/[^\s/]+$/.test(baseUrl)) {
  console.error(`SITE_BASE_URL must be an origin like https://example.com (got "${baseUrl}")`);
  process.exit(1);
}

const escapeXml = (s) =>
  s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&apos;');

const urls = SITEMAP_PATHS.map((p) => `${baseUrl}/${p}`);
const xml =
  '<?xml version="1.0" encoding="UTF-8"?>\n' +
  '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n' +
  urls.map((u) => `  <url><loc>${escapeXml(u)}</loc></url>\n`).join('') +
  '</urlset>\n';

writeFileSync(join(root, 'public/sitemap.xml'), xml);
writeFileSync(join(root, 'public/robots.txt'), `User-agent: *\nAllow: /\n\nSitemap: ${baseUrl}/sitemap.xml\n`);
console.log(`sitemap: ${urls.length} URLs, base ${baseUrl}`);
