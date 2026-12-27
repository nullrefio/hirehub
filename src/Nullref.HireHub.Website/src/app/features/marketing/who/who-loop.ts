import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MkIconComponent } from '../shared/mk-icon';

type LoopMock = 'candidate' | 'board' | 'scorecard' | 'offer';

interface Role {
  icon: string;
  role: string;
  headline: string;
  points: string[];
  mock: LoopMock;
}

/**
 * "Everyone in the loop": a four-node rail (candidates, recruiters, interviewers, hiring
 * managers) with a small static mock per role, plus a strip for People and HR admins. Role copy
 * is the source of truth; mocks use fictional data and only show shipped things (status portal,
 * board with a stalled-candidate alert, structured scorecards, the offer approvals queue).
 */
@Component({
  selector: 'app-who-loop',
  standalone: true,
  imports: [MkIconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './who-loop.html',
  styleUrl: './who-loop.scss',
})
export class WhoLoopComponent {
  readonly roles: Role[] = [
    {
      icon: 'heart',
      role: 'Candidates',
      headline: 'Always know where you stand.',
      points: ['A five-minute application', 'Pick your own interview time', 'A status page and a real answer'],
      mock: 'candidate',
    },
    {
      icon: 'target',
      role: 'Recruiters',
      headline: 'Run every search from one board.',
      points: ['Drag candidates between stages', 'Bulk actions and saved views', 'Automations and SLA alerts'],
      mock: 'board',
    },
    {
      icon: 'star',
      role: 'Interviewers',
      headline: 'Show up prepared, give useful feedback.',
      points: ['Interview kit with your focus areas', 'Quick structured scorecards', 'Access to just the jobs you interview for'],
      mock: 'scorecard',
    },
    {
      icon: 'briefcase',
      role: 'Hiring managers',
      headline: 'See your candidates, and nothing else.',
      points: ['Per-job access to your pipeline', 'Kickoff to agree what "good" looks like', 'Approve offers from one queue'],
      mock: 'offer',
    },
  ];

  readonly adminPoints: string[] = [
    'Roles and permissions',
    'Custom fields',
    'Audit log with record views',
    'Retention policies',
    'Legal holds',
  ];
}
