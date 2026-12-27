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
 * '/compliance' -- record-keeping and fairness tooling (kept apart from '/security' so that page
 * stays short). Maps to Chunk 3 (hash-chained audit log incl. reads, demographic enclave),
 * Chunk 21 (retention, legal holds, tombstones + purge worker, posting snapshots, comparable
 * positions), Chunk 22 (application integrity), Chunk 23 (pay transparency) and Chunk 11B
 * (separation of duties on offers).
 *
 * Deliberately NOT claimed: any certification or attestation; that the audit log is "certified"
 * or "immutable" (it is tamper-EVIDENT: hash-chained); that self-identification data is
 * encrypted (per-tenant encryption is still open, it is stored in a separate schema only); ID
 * verification (only a disabled no-op hook exists, so it is listed as coming soon); or that using
 * HireHub makes anyone compliant with a specific law. No laws are cited on purpose.
 */
@Component({
  selector: 'app-compliance',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './compliance.html',
  styleUrl: './compliance.scss',
})
export class ComplianceComponent {
  readonly records: Capability[] = [
    {
      icon: 'clock',
      title: 'Retention policies',
      body: 'Set how long hiring records are kept, with effective dates, so a policy change never rewrites what applied to older records.',
    },
    {
      icon: 'lock',
      title: 'Legal holds',
      body: 'Place a hold when a matter is open and nothing under it can be purged while the hold stands.',
    },
    {
      icon: 'doc',
      title: 'Soft delete and a purge worker',
      body: 'Deleted records are tombstoned first. A background worker only purges records that were deleted and are not under a hold.',
    },
    {
      icon: 'eye',
      title: 'Snapshots of job postings',
      body: 'Keep the exact posting a candidate applied to, even after the job is edited or closed.',
    },
    {
      icon: 'target',
      title: 'Comparable-position lookup',
      body: 'Find how other candidates for the same kind of role were handled, for a consistent, defensible answer.',
    },
  ];

  readonly integrity: Capability[] = [
    {
      icon: 'users',
      title: 'Duplicate detection',
      body: 'The same person applying to the same job twice is stopped. Reused emails and phone numbers across candidates are flagged for a person to review.',
    },
    {
      icon: 'bolt',
      title: 'Velocity and email-domain signals',
      body: 'Bursts of applications from one source, or from suspicious email domains, are flagged for review rather than auto-rejected.',
    },
    {
      icon: 'shield',
      title: 'Spam blocklist',
      body: 'Admins can block specific emails, email domains or IP addresses from applying.',
    },
  ];
}
