/**
 * Shared paging constants + the page-number list builder behind `app-paginator`
 * (shared/components/paginator). Every paged list page in the app uses these instead of its own
 * hard-coded page size, so "default 20, choose 20/50/100" stays one decision in one place.
 *
 * The server side of the same contract is `PagingCriteriaModel` in / `PaginatedResponseModel<T>`
 * out (CONVENTIONS.md A10); `PaginatedResult<T>` (shared/models/ticket.ts) is its wire shape.
 */

/** The page sizes a user can pick from, smallest first. */
export const PAGE_SIZE_OPTIONS: readonly number[] = [10, 20, 50, 100];

/** The page size every paged list starts on. */
export const DEFAULT_PAGE_SIZE = 10;

/** A single slot in the page-number strip: a page number, or a "…" gap. */
export type PageItem = number | 'gap';

/**
 * Builds the page-number strip for `current` of `count` pages (both 1-based): the first page, the
 * last page, the current page and one neighbour either side, with a gap marker wherever pages are
 * skipped. Up to 7 pages are listed in full. Examples (count = 10255): page 1 -> 1 2 … 10255;
 * page 50 -> 1 … 49 50 51 … 10255; page 10255 -> 1 … 10254 10255.
 */
export function buildPageItems(current: number, count: number): PageItem[] {
  if (count <= 0) {
    return [];
  }
  if (count <= 7) {
    return Array.from({ length: count }, (_, i) => i + 1);
  }
  const page = Math.min(Math.max(current, 1), count);
  const items: PageItem[] = [1];
  const start = Math.max(2, page - 1);
  const end = Math.min(count - 1, page + 1);
  if (start > 2) {
    items.push('gap');
  }
  for (let i = start; i <= end; i++) {
    items.push(i);
  }
  if (end < count - 1) {
    items.push('gap');
  }
  items.push(count);
  return items;
}
