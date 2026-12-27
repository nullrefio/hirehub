import { Type, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { AboutComponent } from './about/about';
import { CHANGELOG_ENTRIES, groupByMonth } from './changelog/changelog.config';
import { ChangelogComponent } from './changelog/changelog';
import { ContactComponent } from './contact/contact';
import { LEGAL_SLUGS, LegalSlug } from './legal/legal.config';
import { LegalPageComponent } from './legal/legal-page';
import { CONTACT_EMAIL, mailto } from './site.config';
import { SwitchComponent } from './switch/switch';

function render(component: Type<unknown>, data: Record<string, unknown> = {}): HTMLElement {
  TestBed.configureTestingModule({
    imports: [component],
    providers: [
      provideRouter([]),
      { provide: AuthService, useValue: { isAuthenticated: signal(false) } },
      { provide: ActivatedRoute, useValue: { snapshot: { data } } },
    ],
  });
  const fixture = TestBed.createComponent(component);
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

describe('site.config', () => {
  it('builds mailto links from the single placeholder address', () => {
    expect(mailto()).toBe(`mailto:${CONTACT_EMAIL}`);
    expect(mailto('A b', 'x\ny')).toBe(`mailto:${CONTACT_EMAIL}?subject=A%20b&body=x%0Ay`);
  });

  it('keeps the placeholder address on a reserved .example domain', () => {
    expect(CONTACT_EMAIL).toMatch(/\.example$/);
  });
});

describe('legal pages', () => {
  it('has the five expected pages', () => {
    expect([...LEGAL_SLUGS].sort()).toEqual(['cookies', 'dpa', 'privacy', 'privacy-app', 'terms']);
  });

  for (const slug of ['terms', 'privacy', 'privacy-app', 'cookies', 'dpa'] as LegalSlug[]) {
    it(`/${slug} renders under the DRAFT banner and is marked to be completed`, () => {
      const el = render(LegalPageComponent, { legal: slug });
      expect(el.querySelector('h1')).not.toBeNull();
      expect(el.querySelector('.mk-draft')!.textContent).toContain('DRAFT — not legal text');
      expect(el.textContent).toMatch(/Owner to complete|to be confirmed/);
    });
  }

  it('cites no specific law or certification', () => {
    for (const slug of LEGAL_SLUGS) {
      const text = render(LegalPageComponent, { legal: slug }).textContent ?? '';
      expect(text, slug).not.toMatch(/GDPR|CCPA|HIPAA|SOC ?2|ISO ?27001|EEOC/i);
      TestBed.resetTestingModule();
    }
  });

  it('the mobile app policy covers push, biometrics and data deletion', () => {
    const text = render(LegalPageComponent, { legal: 'privacy-app' }).textContent ?? '';
    for (const word of ['Push notifications', 'Biometrics', 'Request data deletion', 'refresh token']) {
      expect(text, word).toContain(word);
    }
  });

});

describe('company pages', () => {
  it('about has a headline, links to the changelog and never claims facts it cannot back', () => {
    const el = render(AboutComponent);
    expect(el.querySelector('h1')!.textContent).toContain('small team');
    expect(el.querySelector('a[href="/changelog"]')).not.toBeNull();
    expect(el.textContent).not.toMatch(/founded in|\d+ employees|customers worldwide/i);
  });

  it('contact uses mailto links only, with no form', () => {
    const el = render(ContactComponent);
    expect(el.querySelector('form')).toBeNull();
    expect(el.querySelector('input, textarea')).toBeNull();
    const mails = Array.from(el.querySelectorAll('a[href^="mailto:"]'));
    expect(mails.length).toBeGreaterThanOrEqual(4);
    for (const a of mails) expect(a.getAttribute('href')).toContain(CONTACT_EMAIL);
  });

  it('switch shows export, import, pipeline and first job steps and offers help by email', () => {
    const el = render(SwitchComponent);
    const steps = Array.from(el.querySelectorAll('.rail h2')).map((h) => h.textContent!.trim());
    expect(steps).toEqual(['Export', 'Import', 'Set up your pipeline', 'Post your first job']);
    expect(el.querySelector('a[href^="mailto:"]')).not.toBeNull();
    expect(el.querySelector('a[href="/contact"]')).not.toBeNull();
  });
});

describe('changelog', () => {
  it('has valid, unique entries', () => {
    for (const e of CHANGELOG_ENTRIES) {
      expect(e.date, e.title).toMatch(/^\d{4}-\d{2}-\d{2}$/);
      expect(e.title.length).toBeGreaterThan(0);
      expect(e.body.length).toBeGreaterThan(0);
      expect(e.title + e.body, e.title).not.toMatch(/chunk|SOC ?2/i);
    }
    const titles = CHANGELOG_ENTRIES.map((e) => e.title);
    expect(new Set(titles).size).toBe(titles.length);
  });

  it('has an entry for every placement and insight feature, including the help that explains them', () => {
    const titles = CHANGELOG_ENTRIES.map((e) => e.title);
    for (const title of [
      'Credential readiness on every card',
      'Credential expiry radar',
      'Licensed in: a map and a filter',
      'Placement assignments',
      'Assignment timeline',
      'Ending-soon queue',
      'My Desk',
      'Team conversion',
      'Job-board yield',
      'Demand and openings flow',
      'Why this matters, on every new page',
      'Clients and facilities',
    ]) {
      expect(titles, title).toContain(title);
    }
  });

  it('groups by month, newest first', () => {
    const groups = groupByMonth([
      { date: '2026-08-02', kind: 'new', title: 'a', body: 'a' },
      { date: '2026-09-30', kind: 'new', title: 'b', body: 'b' },
      { date: '2026-09-01', kind: 'improved', title: 'c', body: 'c' },
    ]);
    expect(groups.map((g) => g.label)).toEqual(['September 2026', 'August 2026']);
    expect(groups[0].entries.map((e) => e.title)).toEqual(['b', 'c']);
  });

  it('renders every entry', () => {
    const el = render(ChangelogComponent);
    expect(el.querySelectorAll('.entry')).toHaveLength(CHANGELOG_ENTRIES.length);
    expect(el.querySelector('.month__title')!.textContent).toContain('October 2026');
  });
});
