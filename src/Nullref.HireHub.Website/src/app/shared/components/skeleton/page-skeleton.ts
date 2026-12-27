import { ChangeDetectionStrategy, Component, Input } from '@angular/core';
import { SkeletonComponent } from './skeleton';
import { SkeletonTableComponent } from './skeleton-table';

/**
 * Generic whole-screen placeholder (title bar + table) shown by layouts while a navigation is
 * pending, before the destination component has even been loaded.
 */
@Component({
  selector: 'app-page-skeleton',
  standalone: true,
  imports: [SkeletonComponent, SkeletonTableComponent],
  template: `
    <div class="page-skeleton" [class.page]="page" role="status" aria-busy="true" aria-label="Loading page">
      <app-skeleton width="14rem" height="1.75rem" />
      <app-skeleton-table [rows]="6" [columns]="4" label="Loading" />
    </div>
  `,
  styles: [
    `
      :host {
        display: block;
      }
      .page-skeleton {
        display: flex;
        flex-direction: column;
        gap: 1.25rem;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PageSkeletonComponent {
  /** Apply the global `.page` wrapper (centered, max width). */
  @Input() page = true;
}
