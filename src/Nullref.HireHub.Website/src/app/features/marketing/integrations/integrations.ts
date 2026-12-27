import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';

interface Capability {
  icon: string;
  title: string;
  body: string;
}

/**
 * '/integrations' -- what connects to HireHub. Built today: the generic Indeed-schema XML job
 * feed (Chunk 6), admin-managed API tokens (Chunk 45; shown once, stored as a SHA-256 hash,
 * revocable), the careers widget (49a, iframe snippet), Slack and Teams alerts (50b), and the
 * Integration API (Chunk 46a-46f): integration clients, PUT/GET jobs, candidates (with resume
 * upload) and applications keyed by the partner's own ids, application status feed and withdraw,
 * postings with their questions (opt-in per client), the company profile, per-client rate limits,
 * and a public OpenAPI description (Swagger UI on the integration host).
 *
 * Deliberately NOT claimed: posting to any named job board, partner names, calendar sync, push
 * webhooks or credential sync (phase 2, not built), a price for API access, or a public URL for
 * the API docs (the integration host is not deployed yet). Competitors are not named or compared.
 */
@Component({
  selector: 'app-integrations',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './integrations.html',
  styleUrl: './integrations.scss',
})
export class IntegrationsComponent {
  readonly today: Capability[] = [
    {
      icon: 'globe',
      title: 'Job feed for aggregators',
      body: 'Every posted job is published in an Indeed-format XML feed that job aggregators can pull from, alongside your branded career site.',
    },
    {
      icon: 'key',
      title: 'API tokens you control',
      body: 'Admins create named tokens, choose an expiry, and revoke them at any time. A token is shown once when created and only a hash of it is stored.',
    },
    {
      icon: 'users',
      title: 'Integration clients',
      body: 'Register each partner or system as an integration client and bind tokens to it, so you can see and switch off one partner without touching the others.',
    },
    {
      icon: 'board',
      title: 'Careers widget for your own site',
      body: 'Paste a short snippet into your website to show your open jobs there. Each job opens your HireHub career site, where candidates apply.',
    },
    {
      icon: 'chat',
      title: 'Slack and Microsoft Teams alerts',
      body: 'Post a short message to a Slack or Teams channel for new applications, overdue interview feedback, offers awaiting approval, accepted or declined offers, and hires. The webhook address stays private, and candidate names are optional.',
    },
  ];

  readonly api: Capability[] = [
    {
      icon: 'code',
      title: 'Push jobs and candidates in',
      body: 'Partner sites send jobs, candidates, resumes and applications straight into HireHub, using their own IDs, ready for your pipeline.',
    },
    {
      icon: 'inbox',
      title: 'Read status back',
      body: 'Partners read application status, your posted jobs with their questions, and your company profile, so their candidates stay informed too.',
    },
    {
      icon: 'star',
      title: 'Versioned and documented',
      body: 'A versioned API with a published OpenAPI description, clear error codes and fair rate limits per partner, so integrations keep working.',
    },
  ];
}
