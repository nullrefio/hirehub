import { Component, computed, input, output } from '@angular/core';
import { IconComponent } from '../icon/icon';
import { PAGE_SIZE_OPTIONS, PageItem, buildPageItems } from '../../utils/paging';

/**
 * The one paginator every paged list uses: Previous / numbered pages (with "…" gaps) / Next on the
 * left, a "Per page" 10/20/50/100 picker on the right. It is purely presentational — feed it the
 * fields a `PaginatedResponseModel<T>` already returns and handle the two outputs:
 *
 * ```html
 * <app-paginator
 *   [pageNumber]="page()"
 *   [pageSize]="pageSize()"
 *   [totalPages]="totalPages()"
 *   [totalItems]="totalItems()"
 *   (pageChange)="goToPage($event)"
 *   (pageSizeChange)="changePageSize($event)"
 * />
 * ```
 *
 * `pageSizeChange` means "go back to page 1 with this size" — the page you were on may not exist
 * at the new size, so the host should reset `page` to 1 and reload.
 *
 * Hidden entirely while the whole result fits on the smallest page size. Wrap-up of the contract
 * lives in shared/utils/paging.ts.
 */
@Component({
  selector: 'app-paginator',
  standalone: true,
  imports: [IconComponent],
  templateUrl: './paginator.html',
  styleUrl: './paginator.scss',
})
export class PaginatorComponent {
  readonly pageNumber = input.required<number>();
  readonly pageSize = input.required<number>();
  readonly totalPages = input.required<number>();
  readonly totalItems = input.required<number>();
  readonly pageSizes = input<readonly number[]>(PAGE_SIZE_OPTIONS);
  /** Disables every control, e.g. while the next page is loading. */
  readonly disabled = input(false);

  readonly pageChange = output<number>();
  readonly pageSizeChange = output<number>();

  protected readonly items = computed<PageItem[]>(() => buildPageItems(this.pageNumber(), this.totalPages()));
  protected readonly hasPrevious = computed(() => this.pageNumber() > 1);
  protected readonly hasNext = computed(() => this.pageNumber() < this.totalPages());
  protected readonly visible = computed(
    () => this.totalItems() > Math.min(...this.pageSizes()),
  );
  protected readonly rangeText = computed(() => {
    const total = this.totalItems();
    if (total === 0) {
      return 'No results';
    }
    const first = (this.pageNumber() - 1) * this.pageSize() + 1;
    const last = Math.min(this.pageNumber() * this.pageSize(), total);
    return `Showing ${first}–${last} of ${total}`;
  });

  protected goTo(page: number): void {
    if (this.disabled() || page < 1 || page > this.totalPages() || page === this.pageNumber()) {
      return;
    }
    this.pageChange.emit(page);
  }

  protected selectSize(size: number): void {
    if (this.disabled() || size === this.pageSize()) {
      return;
    }
    this.pageSizeChange.emit(size);
  }
}
