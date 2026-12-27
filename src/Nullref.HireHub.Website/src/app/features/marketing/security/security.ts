import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';

interface TrustItem {
  icon: string;
  title: string;
  body: string;
}

/**
 * '/security' -- trust and compliance. Every item describes an architectural property that
 * exists in the codebase (per-tenant Postgres schema, resource-scoped permissions from Chunk 2,
 * read-audit + demographic enclave from Chunk 3, retention/holds from Chunk 21, integrity from
 * Chunk 22, pay transparency from Chunk 23).
 *
 * Deliberately claims NO certifications (SOC 2, ISO 27001, ...), hosting region, encryption-at-
 * rest specifics or uptime figures -- none of those are established facts for this product yet.
 * Add them here only once they are true.
 */
@Component({
  selector: 'app-security',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './security.html',
  styleUrl: './security.scss',
})
export class SecurityComponent {
  readonly dataItems: TrustItem[] = [
    {
      icon: 'lock',
      title: 'Isolated per company',
      body: 'Each company\'s data lives in its own database schema, separate from every other customer. Requests are resolved to exactly one company before any data is read.',
    },
    {
      icon: 'users',
      title: 'Least-privilege access',
      body: 'Role-based permissions plus per-job assignments, so a hiring manager sees their own requisitions and an interviewer sees only the candidates they are meeting.',
    },
    {
      icon: 'eye',
      title: 'Audit log that includes reads',
      body: 'HireHub records who viewed a candidate record, not only who changed it. That is the question that actually gets asked when a hiring decision is challenged.',
    },
    {
      icon: 'shield',
      title: 'Sensitive data kept apart',
      body: 'Voluntary demographic information is stored separately from the hiring record, behind its own permissions, so it stays out of the hiring decision.',
    },
  ];

  readonly complianceItems: TrustItem[] = [
    {
      icon: 'clock',
      title: 'Retention policies and legal holds',
      body: 'Keep hiring records for as long as you are required to, clear them on schedule afterwards, and place holds when a matter is open.',
    },
    {
      icon: 'scale',
      title: 'Structured, consistent evaluation',
      body: 'Scorecards against agreed attributes, with coverage tracking, make it easier to show every candidate was assessed on the same basis.',
    },
    {
      icon: 'doc',
      title: 'Pay transparency',
      body: 'Store a structured salary range on every job, show it on your career site, and require one before a job can be posted.',
    },
    {
      icon: 'target',
      title: 'Point-in-time lookups',
      body: 'Reconstruct where every candidate on a job stood on any past date, exactly the view you need when a decision is questioned months later.',
    },
    {
      icon: 'flow',
      title: 'Permanent stage history',
      body: 'Every stage move is appended to a history that is never overwritten, so the record of what happened is complete.',
    },
    {
      icon: 'sparkle',
      title: 'No automated decisions',
      body: 'HireHub does not use AI to screen, score or rank candidates, so there is no automated decision to explain or defend.',
    },
  ];
}
