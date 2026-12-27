import { Component, input, output } from '@angular/core';

/**
 * Chunk 57b: the line above a page that a link from the client page narrowed to one client or facility ("Showing only Mercy Health."), with a button to drop the narrowing. A status
 * region, in words, so it is not colour alone.
 */
@Component({
  selector: 'app-scope-banner',
  standalone: true,
  template: `
    <p class="scope-banner" role="status" data-testid="scope-banner">
      <span>Showing only <strong>{{ label() }}</strong>.</span>
      <button type="button" class="scope-banner__clear" (click)="cleared.emit()" data-testid="scope-banner-clear">Show everything</button>
    </p>
  `,
  styles: `
    .scope-banner {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.5rem 1rem;
      margin: 0 0 1rem;
      padding: 0.6rem 0.9rem;
      border: 1px solid var(--color-border-strong);
      border-radius: var(--radius-sm);
      background: var(--color-primary-soft);
      color: var(--color-text);
      font-size: 0.9rem;
    }

    .scope-banner__clear {
      padding: 0.25rem 0.7rem;
      border: 1px solid var(--color-border-strong);
      border-radius: 999px;
      background: var(--color-surface);
      color: var(--color-text);
      font-size: 0.85rem;
      cursor: pointer;

      &:hover {
        background: var(--color-surface-hover);
      }

      &:focus-visible {
        outline: 2px solid var(--color-accent);
        outline-offset: 2px;
      }
    }
  `,
})
export class ScopeBannerComponent {
  /** What the page is narrowed to, in words ("Mercy Health"). */
  readonly label = input.required<string>();
  readonly cleared = output<void>();
}
