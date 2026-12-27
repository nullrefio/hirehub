import { ChangeDetectionStrategy, Component, Input } from '@angular/core';

/**
 * A single shimmering placeholder shape. Compose several of these (or use
 * `app-skeleton-list` / `app-skeleton-table`) to mimic the layout of the content that is
 * still loading. Purely decorative (`aria-hidden`) -- announce loading state on the
 * wrapping region with `aria-busy` / `app-skeleton-status` instead.
 *
 * Any CSS length works for `width`/`height` ('60%', '8rem', '2.5rem').
 */
@Component({
  selector: 'app-skeleton',
  standalone: true,
  template: '',
  styleUrl: './skeleton.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    'aria-hidden': 'true',
    '[class.skeleton--line]': "variant === 'line'",
    '[class.skeleton--block]': "variant === 'block'",
    '[class.skeleton--circle]': "variant === 'circle'",
    '[style.width]': 'width',
    '[style.height]': 'height',
  },
})
export class SkeletonComponent {
  /** line = a text line (default); block = a rectangle (card/image/chart); circle = avatar. */
  @Input() variant: 'line' | 'block' | 'circle' = 'line';
  @Input() width: string | null = null;
  @Input() height: string | null = null;
}
