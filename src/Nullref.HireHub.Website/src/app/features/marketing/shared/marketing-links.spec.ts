import { Route } from '@angular/router';
import { routes } from '../../../app.routes';
import { FOOTER_COLUMNS, LEGAL_LINKS, MAIN_NAV, MORE_NAV, MarketingLink } from './marketing-links';

/** Paths of the routes a marketing link may point at: the marketing layout's children, plus the sample career site. */
function knownPaths(): Set<string> {
  const layout = routes.find((r) => r.path === '' && r.children && r.loadComponent) as Route;
  const set = new Set<string>((layout.children ?? []).map((r) => '/' + r.path));
  set.add('/careers/brightwater-analytics'); // matched by 'careers/:tenantSlug', a demo tenant slug
  return set;
}

const allLinks = (): MarketingLink[] => [
  ...MAIN_NAV,
  ...MORE_NAV,
  ...FOOTER_COLUMNS.flatMap((c) => c.links),
  ...LEGAL_LINKS,
];

describe('marketing link config', () => {
  it('only links to routes that exist', () => {
    const known = knownPaths();
    for (const link of allLinks().filter((l) => !l.external)) {
      expect(known.has(link.path), `${link.label} -> ${link.path}`).toBe(true);
    }
  });

  it('keeps the header nav short and puts the new pages in More', () => {
    expect(MAIN_NAV.map((l) => l.path)).toEqual(['/product', '/why-hirehub', '/who-its-for', '/security']);
    const more = MORE_NAV.map((l) => l.path);
    for (const p of ['/candidate-experience', '/reporting', '/integrations', '/healthcare', '/compliance', '/ai', '/demo']) {
      expect(more, p).toContain(p);
    }
  });

  it('puts the walkthrough guide in More as an external link that opens in a new tab', () => {
    const guide = MORE_NAV.find((l) => l.path === '/help/hirehub-walkthrough.html');
    expect(guide?.external).toBe(true);
  });

  it('has no duplicate paths within one list, and no empty labels', () => {
    for (const list of [MAIN_NAV, MORE_NAV, LEGAL_LINKS, ...FOOTER_COLUMNS.map((c) => c.links)]) {
      const paths = list.map((l) => l.path);
      expect(new Set(paths).size).toBe(paths.length);
      expect(list.every((l) => l.label.trim().length > 0)).toBe(true);
    }
  });

  it('reaches every feature page from the footer', () => {
    const footer = FOOTER_COLUMNS.flatMap((c) => c.links.map((l) => l.path));
    for (const p of ['/candidate-experience', '/reporting', '/integrations', '/healthcare', '/compliance', '/ai', '/demo']) {
      expect(footer, p).toContain(p);
    }
  });

  it('has the plan\'s Company column and a legal row', () => {
    const company = FOOTER_COLUMNS.find((c) => c.heading === 'Company')!;
    expect(company.links.map((l) => l.path)).toEqual([
      '/about',
      '/contact',
      '/changelog',
      '/why-hirehub',
      '/careers/brightwater-analytics',
    ]);
    expect(LEGAL_LINKS.map((l) => l.path)).toEqual(['/terms', '/privacy', '/cookies', '/dpa']);
  });

  it('reaches the switch and changelog pages from More and the footer', () => {
    const footer = FOOTER_COLUMNS.flatMap((c) => c.links.map((l) => l.path));
    for (const p of ['/switch', '/changelog']) {
      expect(MORE_NAV.map((l) => l.path), p).toContain(p);
      expect(footer, p).toContain(p);
    }
  });
});
