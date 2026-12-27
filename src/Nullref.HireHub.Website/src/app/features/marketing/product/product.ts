import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';

interface ProductFeature {
  title: string;
  body: string;
}

interface ProductArea {
  id: string;
  icon: string;
  eyebrow: string;
  title: string;
  intro: string;
  features: ProductFeature[];
}

/**
 * '/product' -- the full feature tour. Each area below corresponds to shipped work in
 * ROADMAP.md (chunk numbers noted per area) so the page can be audited against the codebase.
 * If a feature is removed or renamed in the app, update the matching entry here.
 *
 * NOT claimed: pricing, plans or trials, AI features, named job boards or calendar sync. The
 * mocks are static markup with fictional data.
 */
@Component({
  selector: 'app-product',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './product.html',
  styleUrl: './product.scss',
})
export class ProductComponent {
  readonly areas: ProductArea[] = [
    {
      // Chunks 1, 5, 14, 16, 18, 41
      id: 'board',
      icon: 'board',
      eyebrow: 'The hiring board',
      title: 'See every candidate, in every stage, at a glance.',
      intro:
        'The board is home base. Each candidate application is a card; each stage in your process is a column. Move someone forward by dragging their card.',
      features: [
        { title: 'Your stages, your way', body: 'Design pipelines that match how you really hire, with a separate pipeline for engineering, sales or clinical roles.' },
        { title: 'Stage rules', body: 'Require a scorecard before an offer, or block skipping a stage. Rules run every time a card moves.' },
        { title: 'Custom fields', body: 'Track anything your team cares about, from notice period to visa sponsorship, right on the card.' },
        { title: 'Saved views and filters', body: 'Build a filter once, save it, and come back to "my candidates waiting on feedback" in one click.' },
        { title: 'Board or list', body: 'Switch to a dense, sortable candidate list when you need to scan or act on many people at once.' },
        { title: 'Full stage history', body: 'Every move is permanently recorded with who made it and when. Nothing is overwritten.' },
      ],
    },
    {
      // Chunks 6, 7, 8, 14, 22, 23, 39, 49a, 49c
      id: 'sourcing',
      icon: 'globe',
      eyebrow: 'Attract and apply',
      title: 'An application candidates actually finish.',
      intro:
        'Your branded career site and a fast, mobile-first application form, designed around the research on why candidates give up.',
      features: [
        { title: 'Branded career site', body: 'A hosted jobs page with your colours, description and open roles, plus an XML feed for job aggregators.' },
        { title: 'Under-five-minute apply', body: 'Resume first, with parsed details filled in automatically. Built for phones, where most applicants start.' },
        { title: 'Question drop-off analytics', body: 'See exactly how many applicants each question costs you, so you only ask what you really need.' },
        { title: 'Pay transparency', body: 'Structured salary ranges on every job, shown on your career site, and optionally required before a job can be posted.' },
        { title: 'Talent pool and referrals', body: 'Keep sourced people in a searchable pool, import from CSV, and let any employee refer a friend.' },
        { title: 'Application integrity', body: 'Catch duplicate and suspicious applications with blocklist rules, flagged on the board for review.' },
        { title: 'Jobs on your own website', body: 'Embed your open jobs on your site with a short snippet, and print a flyer with a QR code for any posted job.' },
      ],
    },
    {
      // Chunks 10, 11, 19, 50a
      id: 'interviews',
      icon: 'star',
      eyebrow: 'Interviews and decisions',
      title: 'Structured interviews, without the admin.',
      intro:
        'Consistent, well-documented interviews are fairer to candidates and lead to better hires. HireHub makes them the easy path.',
      features: [
        { title: 'Job kickoff', body: 'Agree the must-have attributes with the hiring manager before the first interview happens.' },
        { title: 'Panel scheduling', body: 'Schedule a whole interview loop as one panel, then reschedule or cancel it in one step.' },
        { title: 'Candidate self-scheduling', body: 'Offer a set of time slots and send a link. The candidate picks the time that works for them.' },
        { title: 'Interview kits', body: 'Give each interviewer the focus attributes and questions for their part of the loop.' },
        { title: 'Scorecards', body: 'Structured ratings against the attributes that matter, with coverage tracking so nothing goes unassessed.' },
        { title: 'Side-by-side review', body: 'See every interviewer\'s scorecard together before the hiring decision is made.' },
        { title: 'Feedback reminders', body: 'Interviewers are reminded when their scorecard is overdue, so decisions are not held up.' },
      ],
    },
    {
      // Chunk 11B, 30, 51
      id: 'offers',
      icon: 'doc',
      eyebrow: 'Offers',
      title: 'Offers that go out right the first time.',
      intro: 'Build offers from templates, route them for sign-off, and let candidates accept online.',
      features: [
        { title: 'Offer letter templates', body: 'Versioned templates that fill in the candidate, role and compensation for you.' },
        { title: 'Approval chains', body: 'Send offers to the right approvers, with a single queue showing everything waiting on sign-off. Approvers can also approve from a secure email link.' },
        { title: 'Online accept and e-sign', body: 'Candidates review, sign and accept from a secure link, on any device.' },
        { title: 'Decline reasons', body: 'When an offer is declined, capture why, so you can see patterns in your offer acceptance rate.' },
      ],
    },
    {
      // Chunks 9, 13, 24, 43, 44
      id: 'candidate-experience',
      icon: 'heart',
      eyebrow: 'Candidate experience',
      title: 'Close the black hole.',
      intro: 'Candidates remember how you treated them long after the role is filled. HireHub helps you treat them well.',
      features: [
        { title: 'Candidate status portal', body: 'Every applicant gets a private page showing their stage, next step and who to contact.' },
        { title: 'Candidate hub and messages', body: 'Candidates sign in with an emailed link to see all their applications and message your team in one place.' },
        { title: 'Ghosted-candidate worklist', body: 'A running list of candidates waiting too long without an update, so someone follows up.' },
        { title: 'Outcome reasons', body: 'One consistent way to close out every application, hired or not, with reasons you can report on.' },
        { title: 'Email templates', body: 'Reusable messages with candidate and job details filled in, sent from inside the candidate record.' },
      ],
    },
    {
      // Chunks 17, 18, 50b
      id: 'automation',
      icon: 'bolt',
      eyebrow: 'Automation',
      title: 'Let the busywork run itself.',
      intro: 'Simple "when this happens, do that" rules keep candidates moving without anyone babysitting the board.',
      features: [
        { title: 'Automation rules', body: 'When a candidate enters a stage, is tagged or waits too long: send an email, add a note or tag, set a field, move them, or notify the referrer.' },
        { title: 'Job-specific or company-wide', body: 'Scope any rule to one job or the whole company, with optional conditions using the same filters as saved views.' },
        { title: 'Stalled-candidate alerts', body: 'Set how long each stage should take. Recruiters get a digest of anyone who has stalled, with links straight to them.' },
        { title: 'Run history', body: 'Every automation run is logged, so you can always see what fired and why.' },
        { title: 'Slack and Teams alerts', body: 'Post new applications, overdue feedback, offers awaiting approval and hires to a team channel.' },
      ],
    },
    {
      // Chunks 12, 20, 27, 37
      id: 'analytics',
      icon: 'chart',
      eyebrow: 'Analytics',
      title: 'Reports that answer the real questions.',
      intro:
        'Because HireHub records every stage change as it happens, reports are built on real history rather than snapshots.',
      features: [
        { title: 'Funnel pass-through', body: 'Where candidates move forward and where they drop out, by job and time period.' },
        { title: 'Source effectiveness', body: 'Which sources produce hires, not just applications.' },
        { title: 'Application drop-off', body: 'Completion and abandonment for each question in your application form.' },
        { title: 'Offer acceptance', body: 'How many offers are accepted, and the reasons behind the ones that are not.' },
        { title: 'Interviewer load', body: 'Who is carrying the interview burden, so you can spread it fairly.' },
        { title: 'Owner tab for agencies', body: 'Gross profit booked ahead, heads on billing, client scorecards and profitability, retention, fall-offs and where your people are working, each with a table and a CSV.' },
        { title: 'Cost per source', body: 'Enter what you spend on each job board to see the cost per application, submittal and start. Spend is shown only to people who can see rates.' },
        { title: 'Cohort, activity and snapshot views', body: 'Look at a group of applicants over time, activity in a period, or the state of things today.' },
      ],
    },
    {
      // Chunks 2, 3, 21, 25, 46
      id: 'admin',
      icon: 'shield',
      eyebrow: 'Administration and trust',
      title: 'Control who sees what, and prove it.',
      intro: 'Admin tools that small teams can set up in an afternoon, with the audit trail larger organisations expect.',
      features: [
        { title: 'Roles and permissions', body: 'Start with Admin, Recruiter and Manager, then fine-tune exactly what each role can do.' },
        { title: 'Per-job access', body: 'Give hiring managers, interviewers, approvers and observers access to just the jobs they work on.' },
        { title: 'Audit log, including views', body: 'Know who viewed or changed a candidate record, and when.' },
        { title: 'Retention and legal holds', body: 'Keep records as long as required, then clear them on schedule, with holds when a matter is open.' },
        { title: 'Company settings', body: 'Switch on guaranteed candidate updates, required pay ranges, automations, stalled-candidate alerts and more, to suit how you work.' },
        { title: 'Integration API', body: 'A versioned, documented API for job boards and partner systems, with a separate token for each partner.' },
      ],
    },
  ];
}
