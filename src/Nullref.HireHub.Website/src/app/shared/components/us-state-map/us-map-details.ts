import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { UsMapLayout } from './us-state-map-model';
import { usMapFill } from './us-map-fill';

/**
 * Chunk 68b: the legend and the collapsible text table of a US map, shared by the tile grid (`app-us-state-map`) and the outline map (`app-us-map`). Both draw the swatches with the pattern ids of their own svg (`uid`).
 * The table is always in the DOM (inside a closed `details`), so it is the text alternative of the picture.
 */
@Component({
  selector: 'app-us-map-details',
  standalone: true,
  templateUrl: './us-map-details.html',
  styleUrl: './us-map-details.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsMapDetailsComponent {
  readonly map = input.required<UsMapLayout>();
  /** The `uid` of the map whose svg defines the patterns the swatches refer to. */
  readonly uid = input.required<string>();
  readonly detailsLabel = input('Details by state');

  fill(style: string): string | null {
    return usMapFill(this.uid(), style);
  }
}
