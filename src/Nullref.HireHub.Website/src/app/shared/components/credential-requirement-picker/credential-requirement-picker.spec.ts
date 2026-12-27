import { TestBed } from '@angular/core/testing';
import { CredentialTypeModel } from '../../../api/models/credential-type-model';
import { CredentialRequirementPickerComponent, applyRequirementChoice, requirementChoices, requirementInputs } from './credential-requirement-picker';

const TYPES = [
  { id: 't1', name: 'RN licence', isActive: true },
  { id: 't2', name: 'BLS', isActive: true },
] as CredentialTypeModel[];

describe('credential requirement helpers', () => {
  it('sets, changes and clears a pick without touching the record it was given', () => {
    const start = { t1: 'required' as const };
    const added = applyRequirementChoice(start, 't2', 'optional');
    expect(added).toEqual({ t1: 'required', t2: 'optional' });
    expect(start).toEqual({ t1: 'required' });
    expect(applyRequirementChoice(added, 't1', '')).toEqual({ t2: 'optional' });
    expect(applyRequirementChoice(added, 't1', 'nonsense')).toEqual({ t2: 'optional' });
  });

  it('turns rows into picks and picks into the PUT items', () => {
    const choices = requirementChoices([
      { credentialTypeId: 't1', isRequired: true },
      { credentialTypeId: 't2', isRequired: false },
    ]);
    expect(choices).toEqual({ t1: 'required', t2: 'optional' });
    expect(requirementInputs(choices)).toEqual([
      { credentialTypeId: 't1', isRequired: true },
      { credentialTypeId: 't2', isRequired: false },
    ]);
  });
});

describe('CredentialRequirementPickerComponent', () => {
  function create(inputs: { value?: Record<string, 'required' | 'optional'>; disabled?: boolean; idPrefix?: string } = {}) {
    const fixture = TestBed.createComponent(CredentialRequirementPickerComponent);
    fixture.componentRef.setInput('types', TYPES);
    if (inputs.value) fixture.componentRef.setInput('value', inputs.value);
    if (inputs.disabled) fixture.componentRef.setInput('disabled', true);
    if (inputs.idPrefix) fixture.componentRef.setInput('idPrefix', inputs.idPrefix);
    fixture.detectChanges();
    return fixture;
  }

  it('lists a select per type showing the current pick, and names them with the prefix', () => {
    const el = create({ value: { t1: 'required', t2: 'optional' }, idPrefix: 'facility-req-' }).nativeElement as HTMLElement;
    const selects = Array.from(el.querySelectorAll('select'));
    expect(selects.map((s) => s.id)).toEqual(['facility-req-t1', 'facility-req-t2']);
    expect(selects.map((s) => s.value)).toEqual(['required', 'optional']);
    expect(el.querySelector('label[for="facility-req-t1"]')!.textContent).toContain('RN licence');
  });

  it('reports a change with the type and the new value', () => {
    const fixture = create();
    const changes: { typeId: string; value: string }[] = [];
    fixture.componentInstance.changed.subscribe((c) => changes.push(c));
    const select = (fixture.nativeElement as HTMLElement).querySelector<HTMLSelectElement>('#req-t2')!;
    select.value = 'required';
    select.dispatchEvent(new Event('change'));
    expect(changes).toEqual([{ typeId: 't2', value: 'required' }]);
  });

  it('disables every select when read-only', () => {
    const el = create({ disabled: true }).nativeElement as HTMLElement;
    expect(Array.from(el.querySelectorAll('select')).every((s) => s.disabled)).toBe(true);
  });
});
