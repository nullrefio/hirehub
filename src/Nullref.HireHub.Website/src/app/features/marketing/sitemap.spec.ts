import { Route } from '@angular/router';
import { routes } from '../../app.routes';
import { SITEMAP_EXCLUDED_PATHS, SITEMAP_PATHS } from './sitemap.config';

const layout = routes.find((r) => r.path === '' && r.children && r.loadComponent) as Route;
const pages = (layout.children ?? [])
  .filter((r) => r.loadComponent && r.path !== undefined)
  .map((r) => r.path as string);

describe('sitemap list', () => {
  it('contains every public marketing page', () => {
    const missing = pages.filter((p) => !SITEMAP_PATHS.includes(p) && !SITEMAP_EXCLUDED_PATHS.includes(p));
    expect(missing, 'add to SITEMAP_PATHS (or SITEMAP_EXCLUDED_PATHS)').toEqual([]);
  });

  it('only lists real marketing routes, without duplicates', () => {
    expect(SITEMAP_PATHS.filter((p) => !pages.includes(p))).toEqual([]);
    expect(new Set(SITEMAP_PATHS).size).toBe(SITEMAP_PATHS.length);
  });

  it('never lists private, sign-in, billing or tenant-branded routes', () => {
    for (const p of SITEMAP_PATHS) {
      expect(p, p).not.toMatch(
        /^(login|signup|create-tenant|board|admin|setup|careers|act|portal|scheduling|offers|jobs|candidates|tickets|messages|analytics|ghosted|approvals|refer|comparable-positions)(\/|$)/,
      );
      expect(p).not.toContain(':');
    }
    for (const p of SITEMAP_EXCLUDED_PATHS) expect(SITEMAP_PATHS).not.toContain(p);
  });
});
