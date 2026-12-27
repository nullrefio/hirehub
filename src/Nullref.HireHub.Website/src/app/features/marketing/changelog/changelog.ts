import { Component } from '@angular/core';
import { CtaBandComponent } from '../shared/cta-band';
import { CHANGELOG_ENTRIES, groupByMonth } from './changelog.config';

/** '/changelog' -- renders CHANGELOG_ENTRIES (changelog.config.ts), grouped by month. */
@Component({
  selector: 'app-changelog',
  standalone: true,
  imports: [CtaBandComponent],
  templateUrl: './changelog.html',
  styleUrl: './changelog.scss',
})
export class ChangelogComponent {
  readonly months = groupByMonth(CHANGELOG_ENTRIES);
  readonly total = CHANGELOG_ENTRIES.length;
}
