import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { JobCredentialRequirementService } from '../jobs/job-credential-requirement.service';
import { ClientCredentialsComponent } from './client-credentials';

const TYPES = [
  { id: 't1', name: 'Consent', isActive: true },
  { id: 't2', name: 'Orientation', isActive: true },
];

const ROWS = [
  { credentialTypeId: 't1', typeName: 'Consent', category: 'Other', isRequired: true },
  { credentialTypeId: 't2', typeName: 'Orientation', category: 'Other', isRequired: false, facilityId: 'f1', facilityName: 'Mercy North' },
];

describe('ClientCredentialsComponent', () => {
  const credentialRequirements = vi.fn();
  const replaceCredentialRequirements = vi.fn();
  const types = vi.fn();
  const toast = { success: vi.fn(), error: vi.fn() };

  function create(canManage: boolean) {
    TestBed.configureTestingModule({
      providers: [
        { provide: ClientService, useValue: { credentialRequirements, replaceCredentialRequirements } },
        { provide: JobCredentialRequirementService, useValue: { types } },
        { provide: ToastService, useValue: toast },
      ],
    });
    const fixture = TestBed.createComponent(ClientCredentialsComponent);
    fixture.componentRef.setInput('clientId', 'c1');
    fixture.componentRef.setInput('canManage', canManage);
    fixture.detectChanges();
    return fixture;
  }

  const el = (fixture: { nativeElement: unknown }) => fixture.nativeElement as HTMLElement;

  beforeEach(() => {
    [credentialRequirements, replaceCredentialRequirements, types, toast.success, toast.error].forEach((f) => f.mockReset());
    credentialRequirements.mockReturnValue(of(ROWS));
    types.mockReturnValue(of(TYPES));
  });

  it('shows a reader the client-wide list and, apart from it, what each facility asks for', () => {
    const fixture = create(false);
    expect(credentialRequirements).toHaveBeenCalledWith('c1');
    expect(el(fixture).querySelector('[data-testid="client-credentials-list"]')!.textContent).toContain('Consent');
    expect(el(fixture).querySelector('[data-testid="client-credentials-list"]')!.textContent).toContain('Required');
    expect(el(fixture).querySelector('select')).toBeNull();
    const table = el(fixture).querySelector('[data-testid="client-credentials-facility-table"]')!;
    expect(table.textContent).toContain('Mercy North');
    expect(table.textContent).toContain('Orientation');
    expect(table.textContent).toContain('Nice to have');
  });

  it('says so when the client and its facilities ask for nothing', () => {
    credentialRequirements.mockReturnValue(of([]));
    const fixture = create(false);
    expect(el(fixture).querySelector('[data-testid="client-credentials-empty"]')).not.toBeNull();
    expect(el(fixture).querySelector('[data-testid="client-credentials-no-facility-rows"]')).not.toBeNull();
  });

  it('gives a manager a picker starting from the saved picks, and saves only the client-wide scope', () => {
    const fixture = create(true);
    const c = fixture.componentInstance;
    const select = el(fixture).querySelector<HTMLSelectElement>('#client-req-t1')!;
    expect(select.value).toBe('required');
    expect(c.dirty()).toBe(false);

    const saved: unknown[] = [];
    c.saved.subscribe(() => saved.push(true));
    replaceCredentialRequirements.mockReturnValue(of([{ credentialTypeId: 't2', typeName: 'Orientation', category: 'Other', isRequired: true }]));
    c.choose('t1', '');
    c.choose('t2', 'required');
    expect(c.dirty()).toBe(true);
    c.save();

    expect(replaceCredentialRequirements).toHaveBeenCalledWith('c1', null, [{ credentialTypeId: 't2', isRequired: true }]);
    expect(toast.success).toHaveBeenCalled();
    expect(saved).toEqual([true]);
    expect(c.dirty()).toBe(false);
  });

  it('does not call the server when nothing changed', () => {
    const c = create(true).componentInstance;
    c.save();
    expect(replaceCredentialRequirements).not.toHaveBeenCalled();
  });

  it('keeps the picks and says why when the save fails', () => {
    replaceCredentialRequirements.mockReturnValue(throwError(() => ({ error: { message: 'Too many.' } })));
    const c = create(true).componentInstance;
    c.choose('t2', 'required');
    c.save();
    expect(toast.error).toHaveBeenCalled();
    expect(c.dirty()).toBe(true);
    expect(c.saving()).toBe(false);
  });

  it('says the list could not be loaded', () => {
    credentialRequirements.mockReturnValue(throwError(() => new Error('down')));
    const fixture = create(true);
    expect(el(fixture).querySelector('[data-testid="client-credentials-error"]')).not.toBeNull();
  });
});
