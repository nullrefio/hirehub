import { Component, computed, input, model } from '@angular/core';

/** One small read-only label in a card's detail (a pipeline stage, a permission). */
export interface SelectableCardChip {
  label: string;
  /** Drawn with the soft accent, for example a closing stage. */
  emphasis?: boolean;
}

export interface SelectableCardItem {
  key: string;
  title: string;
  description?: string;
  /** Small label next to the title, for example "Built in". */
  badge?: string;
  /** Always on and not changeable: the box is ticked and disabled, and the key is never in `selected`. */
  locked?: boolean;
  /** Read-only chips under the description. */
  detail?: SelectableCardChip[];
}

let nextListId = 0;

/**
 * A list of cards with a checkbox or a radio button each: title, description and optional read-only chips. The starter wizard's
 * roles, pipelines, default-pipeline and included-defaults choices all use it, so they look and behave alike.
 *
 *   <app-selectable-card-list mode="checkbox" [items]="roles" [(selected)]="pickedRoleKeys" label="Extra roles" />
 *
 * `selected` holds the ticked keys (one key at most in radio mode). Locked items show ticked but are not part of it.
 * With `detailMode="expandable"` the chips sit behind a "Show ..." disclosure; with "always" (the default) they are shown.
 */
@Component({
  selector: 'app-selectable-card-list',
  standalone: true,
  templateUrl: './selectable-card-list.html',
  styleUrl: './selectable-card-list.scss',
})
export class SelectableCardListComponent {
  readonly items = input.required<readonly SelectableCardItem[]>();
  readonly mode = input<'checkbox' | 'radio'>('checkbox');
  /** Accessible name of the group. */
  readonly label = input('');
  readonly detailMode = input<'always' | 'expandable'>('always');
  /** What the disclosure says for expandable detail, for example "permissions". */
  readonly detailLabel = input('details');
  readonly selected = model<readonly string[]>([]);

  protected readonly name = `selectable-card-list-${nextListId++}`;
  protected readonly selectedSet = computed(() => new Set(this.selected()));

  protected isChecked(item: SelectableCardItem): boolean {
    return item.locked === true || this.selectedSet().has(item.key);
  }

  protected toggle(item: SelectableCardItem, checked: boolean): void {
    if (item.locked) {
      return;
    }
    if (this.mode() === 'radio') {
      this.selected.set(checked ? [item.key] : []);
      return;
    }
    const without = this.selected().filter((k) => k !== item.key);
    this.selected.set(checked ? [...without, item.key] : without);
  }
}
