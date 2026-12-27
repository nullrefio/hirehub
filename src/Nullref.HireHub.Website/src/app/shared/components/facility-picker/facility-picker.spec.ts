import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { FacilityModel } from '../../../api/models/facility-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ClientService } from '../../services/client.service';
import { FacilityPickerComponent, groupFacilities } from './facility-picker';

const facility = (id: string, name: string, clientId: string, clientName: string, extra: Partial<FacilityModel> = {}): FacilityModel => ({
  id,
  clientId,
  clientName,
  clientIsActive: true,
  name,
  isActive: true,
  hasPoint: false,
  createdAt: '2026-10-01T00:00:00Z',
  updatedAt: '2026-10-01T00:00:00Z',
  ...extra,
});

const FACILITIES = [
  facility('f3', 'Mercy South', 'c1', 'Mercy Health', { city: 'Dallas' }),
  facility('f1', 'Aspen Clinic', 'c2', 'Aspen Group'),
  facility('f2', 'Mercy North', 'c1', 'Mercy Health', { city: 'Austin', state: 'TX' }),
];

describe('groupFacilities', () => {
  it('groups by client name and sorts the facilities inside each group', () => {
    const groups = groupFacilities(FACILITIES, '');
    expect(groups.map((g) => g.clientName)).toEqual(['Aspen Group', 'Mercy Health']);
    expect(groups[1].facilities.map((f) => f.name)).toEqual(['Mercy North', 'Mercy South']);
  });

  it('filters by facility name, client name or city, ignoring case', () => {
    expect(groupFacilities(FACILITIES, 'north').flatMap((g) => g.facilities.map((f) => f.id))).toEqual(['f2']);
    expect(groupFacilities(FACILITIES, 'ASPEN').flatMap((g) => g.facilities.map((f) => f.id))).toEqual(['f1']);
    expect(groupFacilities(FACILITIES, 'dallas').flatMap((g) => g.facilities.map((f) => f.id))).toEqual(['f3']);
    expect(groupFacilities(FACILITIES, 'zzz')).toEqual([]);
  });
});

describe('FacilityPickerComponent', () => {
  const allFacilities = vi.fn();
  const clientList = vi.fn();
  const createClient = vi.fn();
  const createFacility = vi.fn();

  function create(options: { canManage?: boolean; value?: string | null; legacyName?: string | null; disabled?: boolean } = {}) {
    TestBed.configureTestingModule({
      imports: [FacilityPickerComponent],
      providers: [
        { provide: ClientService, useValue: { allFacilities, list: clientList, create: createClient, createFacility } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => !!options.canManage && p === Permission.ManageClients } },
      ],
    });
    const fixture = TestBed.createComponent(FacilityPickerComponent);
    fixture.componentRef.setInput('value', options.value ?? null);
    fixture.componentRef.setInput('legacyName', options.legacyName ?? null);
    fixture.componentRef.setInput('disabled', options.disabled ?? false);
    fixture.detectChanges();
    return fixture;
  }

  const el = (fixture: { nativeElement: unknown }) => fixture.nativeElement as HTMLElement;

  beforeEach(() => {
    [allFacilities, clientList, createClient, createFacility].forEach((f) => f.mockReset());
    allFacilities.mockReturnValue(of(FACILITIES));
    clientList.mockReturnValue(of({ items: [{ id: 'c1', name: 'Mercy Health' }] }));
  });

  it('lists the facilities grouped by client when the box is opened', () => {
    const fixture = create();
    fixture.componentInstance.openList();
    fixture.detectChanges();
    const groups = [...el(fixture).querySelectorAll('[role="group"]')].map((g) => g.getAttribute('aria-label'));
    expect(groups).toEqual(['Aspen Group', 'Mercy Health']);
    expect(el(fixture).querySelectorAll('[data-testid="facility-picker-option"]').length).toBe(3);
  });

  it('filters while typing and chooses the highlighted option with Enter', () => {
    const fixture = create();
    const c = fixture.componentInstance;
    const emitted: unknown[] = [];
    c.facilityChange.subscribe((f) => emitted.push(f));
    c.onInput('north');
    fixture.detectChanges();
    expect(el(fixture).querySelectorAll('[data-testid="facility-picker-option"]').length).toBe(1);
    c.onKeydown(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect(emitted).toEqual([FACILITIES[2]]);
    expect(c.open()).toBe(false);
  });

  it('moves with the arrow keys and closes on Escape', () => {
    const fixture = create();
    const c = fixture.componentInstance;
    c.openList();
    c.onKeydown(new KeyboardEvent('keydown', { key: 'ArrowDown' }));
    expect(c.activeIndex()).toBe(0);
    c.onKeydown(new KeyboardEvent('keydown', { key: 'ArrowDown' }));
    expect(c.activeIndex()).toBe(1);
    c.onKeydown(new KeyboardEvent('keydown', { key: 'ArrowUp' }));
    expect(c.activeIndex()).toBe(0);
    c.onKeydown(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(c.open()).toBe(false);
  });

  it('shows the chosen facility with its client, and offers "No facility" to clear it', () => {
    const fixture = create({ value: 'f2' });
    const input = el(fixture).querySelector('input') as HTMLInputElement;
    expect(input.value).toBe('Mercy North (Mercy Health)');
    const emitted: unknown[] = [];
    fixture.componentInstance.facilityChange.subscribe((f) => emitted.push(f));
    fixture.componentInstance.openList();
    fixture.detectChanges();
    (el(fixture).querySelector('[data-testid="facility-picker-clear"]') as HTMLElement).click();
    expect(emitted).toEqual([null]);
  });

  it('shows an older text facility with a note that it is not linked yet', () => {
    const fixture = create({ legacyName: 'Old General' });
    expect((el(fixture).querySelector('input') as HTMLInputElement).value).toBe('Old General');
    expect(el(fixture).querySelector('[data-testid="facility-picker-unlinked"]')?.textContent).toContain('isn\'t linked to a client yet');
  });

  it('keeps a chosen facility that is retired (not in the list) shown by its name', () => {
    const fixture = create({ value: 'gone', legacyName: 'Retired Site' });
    expect((el(fixture).querySelector('input') as HTMLInputElement).value).toBe('Retired Site');
  });

  it('does not open when disabled', () => {
    const fixture = create({ disabled: true });
    fixture.componentInstance.openList();
    expect(fixture.componentInstance.open()).toBe(false);
  });

  it('says so when the facilities could not be loaded', () => {
    allFacilities.mockReturnValue(throwError(() => new Error('x')));
    const fixture = create();
    fixture.componentInstance.openList();
    fixture.detectChanges();
    expect(el(fixture).textContent).toContain("Couldn't load the facilities.");
  });

  it('offers "+ New facility" only with ManageClients', () => {
    const without = create();
    without.componentInstance.openList();
    without.detectChanges();
    expect(el(without).querySelector('[data-testid="facility-picker-new"]')).toBeNull();

    TestBed.resetTestingModule();
    const withPermission = create({ canManage: true });
    withPermission.componentInstance.openList();
    withPermission.detectChanges();
    expect(el(withPermission).querySelector('[data-testid="facility-picker-new"]')).not.toBeNull();
  });

  it('creates a facility under an existing client and chooses it', () => {
    const created = facility('f9', 'Mercy East', 'c1', 'Mercy Health');
    createFacility.mockReturnValue(of(created));
    const fixture = create({ canManage: true });
    const c = fixture.componentInstance;
    const emitted: unknown[] = [];
    c.facilityChange.subscribe((f) => emitted.push(f));
    c.startCreate();
    expect(c.createClientId()).toBe('c1');
    expect(c.createValid()).toBe(false);
    c.createFacilityName.set(' Mercy East ');
    expect(c.createValid()).toBe(true);
    c.saveCreate();
    expect(createClient).not.toHaveBeenCalled();
    expect(createFacility).toHaveBeenCalledWith('c1', { name: 'Mercy East', isActive: true });
    expect(emitted).toEqual([created]);
    expect(c.creating()).toBe(false);
    expect(c.facilities().some((f) => f.id === 'f9')).toBe(true);
  });

  it('creates a new client first when a new client name is given', () => {
    createClient.mockReturnValue(of({ id: 'c9', name: 'Pine MSP' }));
    createFacility.mockReturnValue(of(facility('f9', 'Pine Hub', 'c9', 'Pine MSP')));
    const fixture = create({ canManage: true });
    const c = fixture.componentInstance;
    c.startCreate();
    c.createClientId.set('__new__');
    c.createFacilityName.set('Pine Hub');
    expect(c.createValid()).toBe(false);
    c.createClientName.set('Pine MSP');
    c.saveCreate();
    expect(createClient).toHaveBeenCalledWith({ name: 'Pine MSP', kind: 'Other', isActive: true });
    expect(createFacility).toHaveBeenCalledWith('c9', { name: 'Pine Hub', isActive: true });
  });

  it('shows the server message when the facility cannot be added', () => {
    createFacility.mockReturnValue(throwError(() => ({ error: { message: 'That client already has a facility called Mercy East.' } })));
    const fixture = create({ canManage: true });
    const c = fixture.componentInstance;
    c.startCreate();
    c.createFacilityName.set('Mercy East');
    c.saveCreate();
    fixture.detectChanges();
    expect(c.createSaving()).toBe(false);
    expect(c.createError()).toContain('already has a facility');
    expect(el(fixture).querySelector('[data-testid="facility-picker-error"]')).not.toBeNull();
  });
});
