import { Component, input, output } from '@angular/core';
import { CredentialTypeModel } from '../../../api/models/credential-type-model';

/** What is asked of one credential type: 'required' (counted in "n/m ready"), 'optional' (listed as nice to have, never counted) or absent from the record (not asked). */
export type RequirementChoice = 'required' | 'optional';
export type RequirementChoices = Record<string, RequirementChoice>;

/** The record after one select changed: any value other than 'required' or 'optional' ("Not needed") removes the type. Never mutates the record it was given. */
export function applyRequirementChoice(current: RequirementChoices, typeId: string, value: string): RequirementChoices {
  const next = { ...current };
  if (value === 'required' || value === 'optional') {
    next[typeId] = value;
  } else {
    delete next[typeId];
  }
  return next;
}

/** The `items` a PUT .../credential-requirements takes, from the record. */
export function requirementInputs(choices: RequirementChoices): { credentialTypeId: string; isRequired: boolean }[] {
  return Object.entries(choices).map(([credentialTypeId, v]) => ({ credentialTypeId, isRequired: v === 'required' }));
}

/** The record from the rows a GET .../credential-requirements returned. */
export function requirementChoices(items: { credentialTypeId: string; isRequired: boolean }[]): RequirementChoices {
  const choices: RequirementChoices = {};
  items.forEach((i) => (choices[i.credentialTypeId] = i.isRequired ? 'required' : 'optional'));
  return choices;
}

/**
 * The list of credential types with a Not needed / Required / Nice to have select each (Chunk 57c: lifted out of the job form so the client page and the facility dialog edit their requirements the
 * same way). It owns no state: the parent holds the record and applies each `changed`. `idPrefix` keeps the select ids unique when two pickers are on a page.
 */
@Component({
  selector: 'app-credential-requirement-picker',
  standalone: true,
  template: `
    <ul class="credential-requirement-picker" data-testid="requirement-picker">
      @for (t of types(); track t.id) {
        <li>
          <label [for]="idPrefix() + t.id">{{ t.name }}</label>
          <select [id]="idPrefix() + t.id" [disabled]="disabled()" [value]="value()[t.id] ?? ''" (change)="changed.emit({ typeId: t.id, value: $any($event.target).value })">
            <option value="">Not needed</option>
            <option value="required">Required</option>
            <option value="optional">Nice to have</option>
          </select>
        </li>
      }
    </ul>
  `,
  styles: [
    `
      .credential-requirement-picker {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        margin: 0 0 1rem;
        padding: 0;
        list-style: none;
      }
      li {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: 0.75rem;
      }
    `,
  ],
})
export class CredentialRequirementPickerComponent {
  readonly types = input.required<CredentialTypeModel[]>();
  readonly value = input<RequirementChoices>({});
  readonly disabled = input(false);
  readonly idPrefix = input('req-');
  readonly changed = output<{ typeId: string; value: string }>();
}
