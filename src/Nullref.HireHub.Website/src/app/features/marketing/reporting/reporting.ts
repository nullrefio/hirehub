import { Component } from '@angular/core';
import { CtaBandComponent } from '../shared/cta-band';
import { FunnelMockComponent } from '../shared/funnel-mock';

interface ReportGroup {
  icon: string;
  name: string;
  blurb: string;
  reports: string[];
}

interface GalleryItem {
  name: string;
  question: string;
  note: string;
}

interface OwnerAnswer {
  question: string;
  answer: string;
}

interface DropOffRow {
  question: string;
  reached: number;
}

/**
 * '/reporting' -- the fixed analytics dashboard (Chunks 12, 20, 27) grouped exactly as the app
 * groups it (Cohort / Activity / Snapshot), plus per-question drop-off (Chunk 7) and small-N
 * suppression (Chunk 20).
 *
 * The agency chart gallery (Chunk 56) lists the placement and insight charts of Chunks 53 to 55,
 * each captioned with the recruiter question it answers; the picture frames are labelled
 * placeholders until real screenshots are taken from the Cedar Grove demo tenant.
 *
 * The 'For owners and executives' block lists the Owner tab questions of the 2026-10-29 Data
 * Insights release, worded from changelog.config.ts (the source of truth for what is built).
 *
 * Deliberately NOT claimed: a custom report builder (the roadmap decided on the fixed dashboard),
 * scheduled report emails, exports to BI tools, or adverse-impact analysis (deferred). Numbers in
 * the mocks are illustrative.
 */
@Component({
  selector: 'app-reporting',
  standalone: true,
  imports: [CtaBandComponent, FunnelMockComponent],
  templateUrl: './reporting.html',
  styleUrl: './reporting.scss',
})
export class ReportingComponent {
  /** Illustrative drop-off for a fictional application form. */
  readonly dropOff: DropOffRow[] = [
    { question: 'Resume upload', reached: 100 },
    { question: 'Contact details', reached: 96 },
    { question: 'Work authorisation', reached: 91 },
    { question: 'Expected salary', reached: 63 },
    { question: 'Cover letter (required)', reached: 41 },
    { question: 'Submit', reached: 38 },
  ];

  readonly owners: OwnerAnswer[] = [
    { question: 'What will we earn next quarter?', answer: 'The Owner tab shows gross profit already booked for the next 13 or 26 weeks, the extra if ending assignments are extended, and how many people are on billing each week.' },
    { question: 'Which clients are worth the effort?', answer: 'Every client plotted by submittals per start and what each start brings in, plus how much of your profit rides on one relationship. Each client page opens with a scorecard and speed to submit.' },
    { question: 'Which job boards pay off?', answer: 'Enter what you spend on each board and see the cost per application, submittal and start, and gross profit per dollar spent.' },
    { question: 'Where are our people working?', answer: 'A US map of clinicians on assignment, when assignments end and where open orders sit, also on the wallboard as a screen with counts and facility names only.' },
    { question: 'Which starts are at risk?', answer: 'Assignments starting in the next 14 days with a missing, expired or unverified credential, and, for people who can see rates, the gross profit at risk.' },
    { question: 'Why do placements fall off, and do clinicians stay?', answer: 'Who called a placement off and why, facility ratings and Do Not Return by recruiter, retention by start month and the clinicians who earn the most over their lifetime.' },
    { question: 'Where is supply out of step with demand?', answer: 'Clinicians free to start against open orders by specialty and state, and who could work a job by licence, compacts included.' },
    { question: 'Are our personnel files audit-ready?', answer: 'The share of placements whose file held every required credential, a competency record and a background check, and which files to fix. Joint Commission HCSS-6 and HCSS-7 labels are optional.' },
  ];

  readonly gallery: GalleryItem[] = [
    { name: 'My Desk', question: 'What do I need to do today, and am I on track this week?', note: 'Your week in four counts with a 12-week trend, and a to-do list.' },
    { name: 'Credential readiness', question: 'Which of my candidates can I submit today?', note: 'An "n of m ready" pill on every card, with what is missing.' },
    { name: 'Credential expiry radar', question: 'Whose credentials expire in the next 90 days, and is anyone on an assignment going to lapse?', note: 'Expiries per week, stacked by type.' },
    { name: 'Licensed-in map', question: 'Which states can she work in?', note: 'Verified licences on a tile map, compact licences included.' },
    { name: 'Assignment timeline', question: 'Who finishes when, and does anything go wrong in between?', note: 'A bar per placement, with a red diamond where a credential expires mid-assignment.' },
    { name: 'Ending-soon queue', question: 'Who is coming off contract, and what can I offer them?', note: 'The open jobs that fit, with the reasons they fit.' },
    { name: 'Team conversion', question: 'Who converts submittals to interviews, and who needs help?', note: 'A conversation starter, not a ranking.' },
    { name: 'Job-board yield', question: 'Which job board sends people we actually place?', note: 'A flow from each source to the furthest stage its candidates reached.' },
    { name: 'Demand heat map', question: 'Where is demand, and are we keeping up?', note: 'Open openings by specialty and state, and openings opened against filled.' },
  ];

  readonly groups: ReportGroup[] = [
    {
      icon: 'target',
      name: 'Cohort reports',
      blurb: 'Follow a group of candidates who applied in the same period and see what became of them.',
      reports: ['Funnel pass-through', 'Source effectiveness', 'Application drop-off by question', 'Offer acceptance'],
    },
    {
      icon: 'clock',
      name: 'Activity reports',
      blurb: 'What happened in a period, regardless of when the candidate applied.',
      reports: ['Time to fill', 'Time to hire', 'Time to first posting', 'Hires over time', 'Interviewer load'],
    },
    {
      icon: 'board',
      name: 'Snapshot reports',
      blurb: 'How things stand right now.',
      reports: ['Pipeline counts by stage', 'Time in stage, with stalled candidates'],
    },
  ];
}
