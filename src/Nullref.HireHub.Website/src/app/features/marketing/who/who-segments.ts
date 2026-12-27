import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MkIconComponent } from '../shared/mk-icon';

type MockKind = 'startup' | 'clinic' | 'local' | 'lean';

interface Segment {
  /** Short line under the tab title. */
  short: string;
  /** Mono label in the detail panel, after the number. */
  kicker: string;
  /** Optional detail page for this audience. */
  link?: string;
  linkLabel?: string;
  title: string;
  body: string;
  points: string[];
  mock: MockKind;
}

/**
 * "Made for teams hiring 5 to 50 people a year": four segment tabs (tablist pattern, arrow keys,
 * first tab selected) and a detail panel with a static product mock. The mocks use fictional data
 * and only show things that exist in the product. The healthcare copy mirrors the Cedar Grove
 * Health demo tenant.
 */
@Component({
  selector: 'app-who-segments',
  standalone: true,
  imports: [RouterLink, MkIconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './who-segments.html',
  styleUrl: './who-segments.scss',
})
export class WhoSegmentsComponent {
  readonly segments: Segment[] = [
    {
      short: 'Engineers, designers and sellers, hired in parallel.',
      kicker: 'Parallel pipelines',
      title: 'Startups and scale-ups',
      body: 'You are hiring engineers, designers and sellers at the same time, and every hire matters.',
      points: [
        'Separate pipelines for technical and go-to-market roles',
        'Structured interview loops that scale as you add interviewers',
        'Referrals from the whole company, with referrers kept in the loop',
      ],
      mock: 'startup',
    },
    {
      short: 'Clinical scorecards and careful record-keeping.',
      kicker: 'Credential-heavy roles',
      link: '/healthcare',
      linkLabel: 'See HireHub for healthcare',
      title: 'Healthcare and clinics',
      body: 'Your roles are credential-heavy, your hiring managers are busy clinicians, and record-keeping matters.',
      points: [
        'Clinical scorecards: judgement, patient safety, bedside manner',
        'Retention rules and legal holds for hiring records',
        'Simple, mobile-friendly applications for shift workers',
      ],
      mock: 'clinic',
    },
    {
      short: 'Leaving the inbox and spreadsheet behind.',
      kicker: 'No IT project',
      title: 'Growing local businesses',
      body: 'Hiring has lived in an inbox and a spreadsheet. It is time for something better, without an IT project.',
      points: [
        'A branded career site live in minutes',
        'CSV import for the candidates you already have',
        'Email templates so every applicant gets a proper reply',
      ],
      mock: 'local',
    },
    {
      short: 'One or two recruiters, dozens of hiring managers.',
      kicker: 'Leverage',
      title: 'Lean People teams',
      body: 'One or two recruiters support dozens of hiring managers. Leverage is everything.',
      points: [
        'Automations for the repetitive follow-ups',
        'Stalled-candidate alerts instead of manual chasing',
        'Reports that show where the process is slowing down',
      ],
      mock: 'lean',
    },
  ];

  readonly active = signal(0);

  select(i: number): void {
    this.active.set(i);
  }

  /** Roving tabindex + arrow keys, as in the WAI-ARIA tabs pattern. */
  onKey(e: KeyboardEvent, i: number): void {
    const n = this.segments.length;
    let next: number;
    switch (e.key) {
      case 'ArrowDown':
      case 'ArrowRight':
        next = (i + 1) % n;
        break;
      case 'ArrowUp':
      case 'ArrowLeft':
        next = (i + n - 1) % n;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = n - 1;
        break;
      default:
        return;
    }
    e.preventDefault();
    this.active.set(next);
    (e.currentTarget as HTMLElement).parentElement?.querySelectorAll<HTMLElement>('[role=tab]')[next]?.focus();
  }
}
