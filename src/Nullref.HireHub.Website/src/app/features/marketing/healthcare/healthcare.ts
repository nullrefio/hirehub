import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';

interface Point {
  icon: string;
  title: string;
  body: string;
}

interface Feature {
  title: string;
  body: string;
}

/**
 * '/healthcare' -- one of the four audiences on '/who-its-for'; Cedar Grove Health is the demo
 * tenant. The job record carries specialty, facility, employment type, shift, start date and
 * duration in weeks (Job entity, populated in the demo data and exposed by the public jobs API).
 * Clinical scorecards come from the interview-kit and scorecard catalogs (Chunk 11).
 *
 * Credential readiness, the expiry radar, the licensed-in map and assignments are built (Chunks
 * 53 and 54) and are listed as Available; the exact behaviour is in PLACEMENT-INSIGHTS-PLAN.md.
 *
 * Deliberately NOT claimed: that HireHub verifies licences with a board or issuer (staff mark
 * credentials verified; the page says so), NPI lookup (parked, not built or planned), HIPAA or any
 * other certification or regulation, shift-scheduling of staff, timesheets, pay or billing, or that
 * the job form in the app edits every clinical field today. The clinical fields shown in the mock
 * are demo data.
 */
@Component({
  selector: 'app-healthcare',
  standalone: true,
  imports: [RouterLink, CtaBandComponent],
  templateUrl: './healthcare.html',
  styleUrl: './healthcare.scss',
})
export class HealthcareComponent {
  readonly available: Feature[] = [
    {
      title: 'Credential readiness',
      body: 'Each candidate card shows how many of the job\'s required credentials are verified and valid for the assignment dates, with what is missing one hover away. Moving someone to the offer stage with items outstanding asks you to confirm first.',
    },
    {
      title: 'Credential expiry radar',
      body: 'A weekly chart of licences, life-support cards and health records that expire over the coming weeks, a one-click renewal reminder, and a flag when an expiry falls inside a live assignment.',
    },
    {
      title: 'Licensed-in map',
      body: 'See which states a clinician\'s verified licences cover on their profile, compact licences included, and filter the candidate list by licence state before you submit.',
    },
    {
      title: 'Assignments',
      body: 'When a clinician is hired, the placement is recorded with its dates, shift and facility. See everyone on one timeline, extend or end an assignment, and see who finishes soon with the open jobs that fit them.',
    },
  ];

  /** Data Insights features (changelog 2026-10-29); each is built, worded from changelog.config.ts. */
  readonly insights: Feature[] = [
    {
      title: 'Clear to start',
      body: 'A Not clear to start list shows assignments starting in the next 14 days with a required document missing, expired or not yet verified, and the gross profit at risk for people who can see rates. The expiry radar adds the same at-risk figure for live assignments.',
    },
    {
      title: 'Where your clinicians are working',
      body: 'A US map of facilities by clinicians on assignment, when assignments end and where open orders have nobody placed. The wallboard version shows counts and facility names only, never money or candidate names.',
    },
    {
      title: 'Who lives near the job',
      body: 'Record a candidate\'s city, state and ZIP (no street address), then find candidates within a number of miles of a facility or ZIP. Distances are straight lines between ZIP centres, so they are always about.',
    },
    {
      title: 'Fall-offs, ratings and Do Not Return',
      body: 'Record who called a placement off and why, rate how a placement went, and mark a clinician Do Not Return at a facility or client. Candidates never see it.',
    },
    {
      title: 'Personnel-file completeness',
      body: 'See the share of placements whose file held every required credential, a competency record and a background check, and which files to fix before an audit. Joint Commission HCSS-6 and HCSS-7 labels are optional. It is an aid to your own review.',
    },
  ];

  readonly points: Point[] = [
    {
      icon: 'health',
      title: 'Clinical job details',
      body: 'Jobs can carry specialty, facility, employment type, shift, start date and assignment length in weeks, the details clinicians actually filter on.',
    },
    {
      icon: 'star',
      title: 'Clinical scorecards',
      body: 'Score candidates on judgement, patient safety and bedside manner, with interview kits so every panel asks the same questions.',
    },
    {
      icon: 'chat',
      title: 'Apply from a phone between shifts',
      body: 'The application is built phone-first, autofills from a resume and is designed to take under five minutes.',
    },
    {
      icon: 'clock',
      title: 'Careful record-keeping',
      body: 'An audit log that records who viewed a record, retention policies and legal holds. HireHub provides tools, not legal advice.',
    },
  ];
}
