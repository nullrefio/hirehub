import { Component } from '@angular/core';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';

interface Principle {
  icon: string;
  title: string;
  body: string;
  proof: string;
}

interface ComparisonRow {
  topic: string;
  typical: string;
  hirehub: string;
}

/**
 * '/why-hirehub' -- the positioning argument, drawn from FEATURES.md §1 (strategic wedge and
 * the SMB decision), §4.1 (do table stakes better), §4.2 (application flow), §5.8 (candidate
 * experience) and §8 (compliance substrate). Competitors are deliberately never named.
 *
 * NOT claimed: pricing or seat terms, AI features, named integrations, certifications.
 */
@Component({
  selector: 'app-why',
  standalone: true,
  imports: [CtaBandComponent, MkIconComponent],
  templateUrl: './why.html',
  styleUrl: './why.scss',
})
export class WhyComponent {
  /** The first three principles get full-width rows with a visual; the rest are compact cards. */
  get featured(): Principle[] {
    return this.principles.slice(0, 3);
  }

  get rest(): Principle[] {
    return this.principles.slice(3);
  }

  readonly principles: Principle[] = [
    {
      icon: 'board',
      title: 'Nobody needs training to use it.',
      body: 'Hiring managers and interviewers log in a few times a month. HireHub uses the board-and-card layout they already know from project tools, so they can find their candidates and give feedback without a walkthrough.',
      proof: 'Drag-and-drop board, pipeline tabs, one-click saved views.',
    },
    {
      icon: 'heart',
      title: 'Every candidate deserves an answer.',
      body: 'The biggest complaint about hiring is not the decision, it is the silence. HireHub gives every applicant a status page and surfaces anyone who has waited too long, so your company is never the one that ghosted them.',
      proof: 'Candidate portal, ghosted worklist, guaranteed outcome setting.',
    },
    {
      icon: 'clock',
      title: 'Short applications win.',
      body: 'Applications that take under five minutes are completed three and a half times as often. HireHub is built to that budget: resume first, autofill, mobile-friendly, and a report showing what each extra question costs you.',
      proof: 'Per-question drop-off analytics, resume parsing, mobile-first form.',
    },
    {
      icon: 'chart',
      title: 'Reports should be built on facts.',
      body: 'Most tools only store where a candidate is right now, so "how long do people wait in phone screen?" is a guess. HireHub records every stage move permanently from day one, which makes time-in-stage, funnel and source reports trustworthy.',
      proof: 'Append-only stage history behind every report.',
    },
    {
      icon: 'users',
      title: 'Hiring is a team sport. Access shouldn\'t be rationed.',
      body: 'Rationing access quietly pushes interviewers out of the tool and back into email. HireHub lets the whole hiring team work in one place, with per-job access control so everyone sees only what they should.',
      proof: 'Whole team in one place, with per-job access control.',
    },
    {
      icon: 'scale',
      title: 'Fair and defensible by default.',
      body: 'Structured scorecards reduce bias. An audit trail that records who viewed a record answers the questions that come up in a dispute. Demographic data is stored apart from hiring decisions. None of it needs a consultant to switch on.',
      proof: 'Scorecards, read-audit log, separated demographic data, retention and holds.',
    },
    {
      icon: 'code',
      title: 'Your data stays yours.',
      body: 'Every company\'s data lives in its own isolated database schema. The API uses the same IDs as the app so integrating or leaving is never held hostage.',
      proof: 'Per-company schema isolation, documented Integration API, CSV import.',
    },
    {
      icon: 'sparkle',
      title: 'People make the decisions.',
      body: 'HireHub does not use AI to score, rank or reject candidates. Your team decides, with structured evidence in front of them, and you can explain every outcome.',
      proof: 'No automated decision-making on candidates.',
    },
  ];

  readonly comparison: ComparisonRow[] = [
    { topic: 'Setup', typical: 'Weeks of implementation and training', hirehub: 'Sign up, post a job and add your team the same day' },
    { topic: 'Rejected candidates', typical: 'Often never hear back', hirehub: 'Status portal, templates with reasons and a ghosted worklist' },
    { topic: 'Application form', typical: 'Long, desktop-first, no visibility into abandonment', hirehub: 'Under five minutes, mobile-first, drop-off shown per question' },
    { topic: 'Reporting', typical: 'Current-state snapshots, exported to spreadsheets', hirehub: 'Built on a permanent stage history, inside the product' },
    { topic: 'Audit trail', typical: 'Who changed what', hirehub: 'Who changed and who viewed what' },
    { topic: 'Screening', typical: 'Opaque AI ranking', hirehub: 'Structured scorecards and human decisions' },
  ];
}
