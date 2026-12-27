import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';
import { mailto } from '../site.config';

interface Step {
  title: string;
  body: string;
}

/**
 * '/switch' -- moving from spreadsheets or another tool. Built today: CSV import of candidates
 * into the talent pool, bulk move/reject/tag (Chunk 14), and a candidate history that follows
 * them across jobs. Deliberately NOT claimed: importing from any named ATS, importing jobs or
 * stage history, or automated migration. Help is offered by email (site.config.ts placeholder).
 */
@Component({
  selector: 'app-switch',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './switch.html',
  styleUrl: './switch.scss',
})
export class SwitchComponent {
  readonly helpLink = mailto('Help switching to HireHub');

  readonly steps: Step[] = [
    { title: 'Export', body: 'Get your candidates out of the spreadsheet or your current tool as a CSV file.' },
    { title: 'Import', body: 'Upload the CSV. Candidates land in your talent pool, ready to be attached to a job.' },
    { title: 'Set up your pipeline', body: 'Name your stages, choose who sees what, and add the custom fields your team tracks.' },
    { title: 'Post your first job', body: 'Publish to your branded career site, and move the people you already know straight into the process.' },
  ];

  readonly benefits = [
    { icon: 'inbox', title: 'CSV import into the talent pool', body: 'Bring the candidates you already have without retyping them.' },
    { icon: 'board', title: 'Bulk actions on the board', body: 'Move, reject or tag many candidates at once, which makes a first clean-up quick.' },
    { icon: 'flow', title: 'History that follows the person', body: 'A candidate keeps one record across every job they apply to, so you always see the whole story.' },
  ];
}
