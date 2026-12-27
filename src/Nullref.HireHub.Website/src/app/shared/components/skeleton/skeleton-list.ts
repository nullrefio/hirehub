import { ChangeDetectionStrategy, Component, Input } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { CardComponent } from '../card/card';
import { SkeletonComponent } from './skeleton';

/**
 * Placeholder for a vertical list of card rows (job list, approvals, catalog editors...).
 * Each row is a title line plus `lines - 1` shorter detail lines.
 */
@Component({
  selector: 'app-skeleton-list',
  standalone: true,
  imports: [CardComponent, SkeletonComponent, NgTemplateOutlet],
  templateUrl: './skeleton-list.html',
  styleUrl: './skeleton-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'status',
    'aria-busy': 'true',
    '[attr.aria-label]': 'label',
  },
})
export class SkeletonListComponent {
  @Input() rows = 4;
  /** Lines per row, including the title line. */
  @Input() lines = 2;
  /** Wrap each row in an `app-card` (default) or render bare rows. */
  @Input() cards = true;
  /** Accessible name announced to screen readers. */
  @Input() label = 'Loading';

  get rowIndexes(): number[] {
    return Array.from({ length: this.rows }, (_, i) => i);
  }

  get detailIndexes(): number[] {
    return Array.from({ length: Math.max(0, this.lines - 1) }, (_, i) => i);
  }
}
