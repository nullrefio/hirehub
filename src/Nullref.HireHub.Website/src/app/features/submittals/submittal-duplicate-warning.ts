import { Component, computed, input } from '@angular/core';
import { SubmittalDuplicateCheckModel } from '../../api/models/submittal-duplicate-check-model';
import { SubmittalDuplicateModel } from '../../api/models/submittal-duplicate-model';
import { IconComponent } from '../../shared/components/icon/icon';

/**
 * The duplicate / ownership warning of Chunk 58c: "Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)". Shown in the submit-to-client dialog and in the ticket drawer's Submittals section.
 * The sentence comes from the server (`message`), so the warning and a refusal read the same. It is words plus an icon, never colour alone. When the company blocks duplicates (`isBlocked`) it says the
 * submittal will be refused instead of asking for care. Renders nothing when there is no match.
 *
 * `excludeThisTicket` leaves out the ticket's own earlier submittals (the drawer lists those itself); the dialog keeps them, since sending the same candidate to the same job again is a duplicate too.
 */
@Component({
  selector: 'app-submittal-duplicate-warning',
  standalone: true,
  imports: [IconComponent],
  template: `
    @if (items().length > 0) {
      <div class="dup" [class.dup--blocked]="blocked()" [attr.role]="blocked() ? 'alert' : 'status'" data-testid="duplicate-warning">
        <p class="dup__title">
          <app-icon [name]="blocked() ? 'lock' : 'alert-triangle'" [size]="16" />
          @if (blocked()) {
            <strong data-testid="duplicate-title">Blocked: already submitted to this client</strong>
          } @else {
            <strong data-testid="duplicate-title">Check before you submit</strong>
          }
        </p>
        <ul class="dup__list">
          @for (item of items(); track item.submittalId) {
            <li data-testid="duplicate-item">{{ item.message }}.</li>
          }
        </ul>
        <p class="dup__hint" data-testid="duplicate-hint">
          @if (blocked()) {
            Your company does not allow a candidate to be sent to the same client twice within {{ check()?.ownershipDays }} days, so this will be refused.
          } @else {
            Clients can penalise a double submission. This client was last sent the candidate within your {{ check()?.ownershipDays }}-day window; check who owns the candidate before you send again.
          }
        </p>
      </div>
    }
  `,
  styles: [
    `
      .dup {
        margin: 0 0 var(--space-3, 0.75rem);
        padding: var(--space-2, 0.5rem) var(--space-3, 0.75rem);
        border: 1px solid var(--color-warning, #b54708);
        border-left-width: 4px;
        border-radius: var(--radius-md, 6px);
        background: var(--color-warning-bg, #fffaeb);
      }
      /* The blocked state differs by border style and wording as well as colour. */
      .dup--blocked {
        border-style: double;
        border-color: var(--color-danger, #b42318);
        background: var(--color-danger-bg, #fef3f2);
      }
      .dup__title {
        display: flex;
        align-items: center;
        gap: 0.4rem;
        margin: 0 0 0.25rem;
      }
      .dup__list {
        margin: 0;
        padding-left: 1.25rem;
      }
      .dup__hint {
        margin: 0.35rem 0 0;
        color: var(--color-text-muted, #5b6472);
        font-size: 0.875rem;
      }
    `,
  ],
})
export class SubmittalDuplicateWarningComponent {
  readonly check = input<SubmittalDuplicateCheckModel | null | undefined>(null);
  readonly excludeThisTicket = input(false);

  readonly items = computed<SubmittalDuplicateModel[]>(() => {
    const items = this.check()?.items ?? [];
    return this.excludeThisTicket() ? items.filter((x) => !x.isThisTicket) : items;
  });

  /** The company refuses it: only when the blocking applies to what is shown. */
  readonly blocked = computed(() => this.check()?.isBlocked === true && this.items().length > 0);
}
