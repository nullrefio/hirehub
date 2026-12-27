/**
 * Navigation and footer link configuration for the public site -- the ONE place to add a page
 * to the header "More" menu or the footer. Every path must be a real route under
 * MarketingLayoutComponent (or the sample candidate career site); marketing-links.spec.ts
 * checks that against app.routes.ts, so a typo or a removed page fails a test.
 */

export interface MarketingLink {
  label: string;
  path: string;
  /** A static file served outside the Angular router (e.g. the /help guide): rendered as a plain link that opens in a new tab, and skipped by the route check in marketing-links.spec.ts. */
  external?: boolean;
}

export interface MarketingLinkGroup {
  heading: string;
  links: MarketingLink[];
}

/** Short main header nav. Keep it short; everything else goes in MORE_NAV and the footer. */
export const MAIN_NAV: MarketingLink[] = [
  { label: 'Product', path: '/product' },
  { label: 'Why HireHub', path: '/why-hirehub' },
  { label: "Who it's for", path: '/who-its-for' },
  { label: 'Security', path: '/security' },
];

/** Header "More" dropdown (and the second block of the mobile menu). */
export const MORE_NAV: MarketingLink[] = [
  { label: 'Candidate experience', path: '/candidate-experience' },
  { label: 'Reporting', path: '/reporting' },
  { label: 'Integrations & API', path: '/integrations' },
  { label: 'Healthcare', path: '/healthcare' },
  { label: 'Compliance', path: '/compliance' },
  { label: 'Our AI stance', path: '/ai' },
  { label: 'Switching to HireHub', path: '/switch' },
  { label: 'Changelog', path: '/changelog' },
  { label: 'Live demo', path: '/demo' },
  { label: 'Walkthrough guide', path: '/help/hirehub-walkthrough.html', external: true },
];

/** Footer link columns, in display order. */
export const FOOTER_COLUMNS: MarketingLinkGroup[] = [
  {
    heading: 'Product',
    links: [
      { label: 'Features', path: '/product' },
      { label: 'Candidate experience', path: '/candidate-experience' },
      { label: 'Reporting', path: '/reporting' },
      { label: 'Integrations & API', path: '/integrations' },
      { label: 'Switching to HireHub', path: '/switch' },
      { label: 'Live demo', path: '/demo' },
    ],
  },
  {
    heading: 'Trust & fit',
    links: [
      { label: 'Security', path: '/security' },
      { label: 'Compliance', path: '/compliance' },
      { label: 'Our AI stance', path: '/ai' },
      { label: 'Healthcare', path: '/healthcare' },
      { label: "Who it's for", path: '/who-its-for' },
    ],
  },
  {
    heading: 'Company',
    links: [
      { label: 'About', path: '/about' },
      { label: 'Contact', path: '/contact' },
      { label: 'Changelog', path: '/changelog' },
      { label: 'Why HireHub', path: '/why-hirehub' },
      { label: 'Example career site', path: '/careers/brightwater-analytics' },
    ],
  },
  {
    heading: 'Get started',
    links: [
      { label: 'Create workspace', path: '/create-tenant' },
      { label: 'Sign in', path: '/login' },
      { label: 'Walkthrough guide', path: '/help/hirehub-walkthrough.html', external: true },
    ],
  },
];

/** Legal row at the bottom of the footer. All four are DRAFT pages (see legal/legal.config.ts). */
export const LEGAL_LINKS: MarketingLink[] = [
  { label: 'Terms', path: '/terms' },
  { label: 'Privacy', path: '/privacy' },
  { label: 'Cookies', path: '/cookies' },
  { label: 'DPA', path: '/dpa' },
];
