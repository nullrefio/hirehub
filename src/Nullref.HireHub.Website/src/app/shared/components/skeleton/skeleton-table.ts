import { ChangeDetectionStrategy, Component, Input } from '@angular/core';
import { SkeletonComponent } from './skeleton';

/**
 * Placeholder for a table: a header strip plus `rows` rows of `columns` cells. Renders a
 * CSS grid (not a <table>) so it can sit inside or outside an `app-card` and never
 * conflicts with a real table's markup that is swapped in when loading finishes.
 */
@Component({
  selector: 'app-skeleton-table',
  standalone: true,
  imports: [SkeletonComponent],
  templateUrl: './skeleton-table.html',
  styleUrl: './skeleton-table.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'status',
    'aria-busy': 'true',
    '[attr.aria-label]': 'label',
    '[style.--skeleton-columns]': 'columns',
  },
})
export class SkeletonTableComponent {
  @Input() rows = 6;
  @Input() columns = 4;
  @Input() label = 'Loading';

  get rowIndexes(): number[] {
    return Array.from({ length: this.rows }, (_, i) => i);
  }

  get columnIndexes(): number[] {
    return Array.from({ length: this.columns }, (_, i) => i);
  }
}
