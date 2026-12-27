import { Type, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { AiComponent } from './ai/ai';
import { CandidateExperienceComponent } from './candidate-experience/candidate-experience';
import { ComplianceComponent } from './compliance/compliance';
import { HealthcareComponent } from './healthcare/healthcare';
import { IntegrationsComponent } from './integrations/integrations';
import { ReportingComponent } from './reporting/reporting';

interface PageCase {
  name: string;
  component: Type<unknown>;
  h1: string;
  /** Text the page must contain. */
  contains: string[];
  /** Hrefs the page must contain. */
  links?: string[];
}

/** Claims the marketing site must never make (MARKETING-PLAN.md section 0). */
const FORBIDDEN = [
  /SOC ?2/i,
  /ISO ?27001/i,
  /HIPAA/i,
  /GDPR/i,
  /\bcertified\b/i,
  /\bencrypted\b/i,
  /checkout/i,
  /google calendar|outlook/i,
  /linkedin|glassdoor|ziprecruiter|greenhouse|lever\b|workable|bamboohr/i,
];

const PAGES: PageCase[] = [
  {
    name: 'candidate experience',
    component: CandidateExperienceComponent,
    h1: 'Every candidate knows where they stand',
    contains: ['Apply in under five minutes', 'status page', 'magic link', 'Pick a time', 'real reasons', 'Pay range'],
    links: ['/careers/brightwater-analytics', '/demo'],
  },
  {
    name: 'reporting',
    component: ReportingComponent,
    h1: 'Answers you can trust, because the history is real',
    contains: [
      'which question makes candidates quit',
      'Cohort reports',
      'Activity reports',
      'Snapshot reports',
      'Insufficient data',
      'Time in stage',
      'Charts for staffing agencies',
      'Which job board sends people we actually place?',
      'Where is demand, and are we keeping up?',
      'Whose credentials expire in the next 90 days',
    ],
  },
  {
    name: 'compliance',
    component: ComplianceComponent,
    h1: 'Records you can stand behind',
    contains: ['tamper-evident', 'Legal holds', 'Separation of duties', 'Spam blocklist', 'not legal advice', 'separate store'],
    links: ['/security', '/ai'],
  },
  {
    name: 'integrations',
    component: IntegrationsComponent,
    h1: 'Your hiring data is yours to connect',
    contains: ['Available today', 'The Integration API', 'Push jobs and candidates in', 'XML feed', 'shown once', 'For job boards', 'Careers widget', 'Slack and Microsoft Teams alerts'],
    links: ['/contact'],
  },
  {
    name: 'healthcare',
    component: HealthcareComponent,
    h1: 'Hiring for clinical teams',
    contains: ['Specialty and facility', 'duration in weeks', 'Credential readiness', 'Credential expiry radar', 'Licensed-in map', 'Assignments', 'Available', 'Cedar Grove Health'],
    links: ['/demo'],
  },
  {
    name: 'AI stance',
    component: AiComponent,
    h1: 'No algorithm decides who you hire',
    contains: ['Nothing ranks your candidates', 'never rank or score', 'disclosed to candidates', 'not legal advice'],
    links: ['/compliance'],
  },
];

describe('feature pages', () => {
  function render(component: Type<unknown>, authenticated = false): HTMLElement {
    TestBed.configureTestingModule({
      imports: [component],
      providers: [provideRouter([]), { provide: AuthService, useValue: { isAuthenticated: signal(authenticated) } }],
    });
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  for (const page of PAGES) {
    describe(page.name, () => {
      it('renders its headline and key sections', () => {
        const el = render(page.component);
        expect(el.querySelectorAll('h1')).toHaveLength(1);
        expect(el.querySelector('h1')!.textContent).toContain(page.h1);
        for (const text of page.contains) {
          expect(el.textContent, text).toContain(text);
        }
      });

      it('links where it says it does', () => {
        const el = render(page.component);
        for (const href of page.links ?? []) {
          expect(el.querySelector(`a[href="${href}"]`), href).not.toBeNull();
        }
      });

      it('ends with the shared call to action and never points at /login', () => {
        const el = render(page.component);
        expect(el.querySelector('app-cta-band')).not.toBeNull();
        expect(el.querySelector('a[href="/create-tenant"]')).not.toBeNull();
        expect(el.querySelector('a[href="/demo"]')).not.toBeNull();
        expect(el.querySelector('a[href="/login"]')).toBeNull();
      });

      it('makes none of the claims the site must not make', () => {
        const text = render(page.component).textContent ?? '';
        for (const re of FORBIDDEN) {
          expect(text, String(re)).not.toMatch(re);
        }
      });
    });
  }

  it('presents the built Integration API as available, not coming soon', () => {
    const el = render(IntegrationsComponent);
    expect(el.querySelectorAll('.mk-card--soon').length).toBe(0);
    expect(el.textContent).not.toMatch(/coming soon|not available yet/i);
  });

  it('lists the built credential and assignment features as Available, with nothing left as coming soon', () => {
    const el = render(HealthcareComponent);
    expect(el.querySelectorAll('.mk-card--soon')).toHaveLength(0);
    expect(el.textContent).not.toMatch(/coming soon|not available yet/i);
    const cards = Array.from(el.querySelectorAll('.mk-card'));
    for (const title of ['Credential readiness', 'Credential expiry radar', 'Licensed-in map', 'Assignments']) {
      const card = cards.find((c) => c.querySelector('h3')?.textContent?.trim() === title);
      expect(card, title).toBeDefined();
      expect(card!.querySelector('.mk-pill--green')?.textContent?.trim(), title).toBe('Available');
    }
  });

  it('does not claim NPI lookup, licence verification with a board, pricing or billing on the healthcare page', () => {
    const text = (render(HealthcareComponent).textContent ?? '').replace(/\s+/g, ' ');
    expect(text).not.toMatch(/\bNPI\b/);
    expect(text).not.toMatch(/\$\s?\d|per month|pricing|invoice|payroll|timesheet/i);
    expect(text).toContain('does not check licences with the board or issuer');
  });

  it('captions every agency chart on the reporting page with its recruiter question and shows no fake imagery', () => {
    const el = render(ReportingComponent);
    const figures = Array.from(el.querySelectorAll('figure.gal'));
    expect(figures).toHaveLength(9);
    for (const figure of figures) {
      expect(figure.querySelector('figcaption strong')?.textContent).toMatch(/^\u201C.+\?\u201D$/);
      expect(figure.querySelector('img, svg')).toBeNull();
      expect(figure.querySelector('.gal__frame')?.getAttribute('aria-label')).toContain('screenshot to be added');
    }
  });

  it('does not describe self-identification data as encrypted, or the audit log as certified', () => {
    const el = render(ComplianceComponent);
    expect(el.textContent).toContain('Tamper-evident means tampering can be detected');
    expect(el.textContent).not.toMatch(/encrypt/i);
  });
});
