import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { ClientContactRoleConstants } from '../../api/models/client-contact-role-constants';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { ClientModel } from '../../api/models/client-model';
import { FacilityModel } from '../../api/models/facility-model';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { JobCredentialRequirementService } from '../jobs/job-credential-requirement.service';
import { ClientFormDialogComponent } from './client-form-dialog';
import { ContactFormDialogComponent } from './contact-form-dialog';
import { FacilityFormDialogComponent } from './facility-form-dialog';

describe('client dialogs', () => {
  const service = {
    create: vi.fn(),
    update: vi.fn(),
    createFacility: vi.fn(),
    updateFacility: vi.fn(),
    createContact: vi.fn(),
    updateContact: vi.fn(),
    credentialRequirements: vi.fn(),
    replaceCredentialRequirements: vi.fn(),
  };
  const typeService = { types: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  beforeEach(() => {
    Object.values(service).forEach((f) => f.mockReset());
    service.credentialRequirements.mockReturnValue(of([]));
    service.replaceCredentialRequirements.mockReturnValue(of([]));
    typeService.types.mockReset();
    typeService.types.mockReturnValue(of([]));
    TestBed.configureTestingModule({
      providers: [
        { provide: ClientService, useValue: service },
        { provide: JobCredentialRequirementService, useValue: typeService },
        { provide: ToastService, useValue: toast },
      ],
    });
  });

  describe('ClientFormDialogComponent', () => {
    function create(client: ClientModel | null = null) {
      const fixture = TestBed.createComponent(ClientFormDialogComponent);
      fixture.componentInstance.client = client;
      fixture.detectChanges();
      return fixture.componentInstance;
    }

    it('does not save without a name', () => {
      const c = create();
      c.submit();
      expect(service.create).not.toHaveBeenCalled();
      expect(c.nameError()).toBe('Enter the client name.');
    });

    it('creates a client with blank optionals as null', () => {
      service.create.mockReturnValue(of({ id: 'c1' }));
      const c = create();
      const saved: unknown[] = [];
      c.saved.subscribe((x) => saved.push(x));
      c.form.patchValue({ name: ' Mercy ', kind: ClientKindConstants.Hospital, website: ' ', phone: '555' });
      c.submit();
      expect(service.create).toHaveBeenCalledWith({ name: 'Mercy', kind: 'Hospital', website: null, phone: '555', notes: null, isActive: true, externalId: null });
      expect(saved).toEqual([{ id: 'c1' }]);
    });

    it('edits a client, keeping its external id, and can retire it', () => {
      service.update.mockReturnValue(of({ id: 'c1' }));
      const c = create({ id: 'c1', name: 'Mercy', kind: ClientKindConstants.HealthSystem, isActive: true, externalId: 'EXT-1' } as ClientModel);
      expect(c.form.controls.name.value).toBe('Mercy');
      c.form.patchValue({ isActive: false });
      c.submit();
      expect(service.update).toHaveBeenCalledWith('c1', expect.objectContaining({ externalId: 'EXT-1', isActive: false }));
    });

    it('shows the server message and stays open when the save fails', () => {
      service.create.mockReturnValue(throwError(() => ({ error: { message: 'A client with that name already exists.' } })));
      const c = create();
      c.form.patchValue({ name: 'Mercy' });
      c.submit();
      expect(c.saving()).toBe(false);
      expect(c.error()).toContain('already exists');
    });
  });

  describe('FacilityFormDialogComponent', () => {
    function create(facility: FacilityModel | null = null) {
      const fixture = TestBed.createComponent(FacilityFormDialogComponent);
      fixture.componentInstance.clientId = 'c1';
      fixture.componentInstance.facility = facility;
      fixture.detectChanges();
      return fixture.componentInstance;
    }

    it('does not save without a name', () => {
      const c = create();
      c.submit();
      expect(service.createFacility).not.toHaveBeenCalled();
      expect(c.nameError()).toBe('Enter the facility name.');
    });

    it('adds a facility with the state in capitals', () => {
      service.createFacility.mockReturnValue(of({ id: 'f1' }));
      const c = create();
      c.form.patchValue({ name: 'North', city: 'Austin', state: 'tx' });
      c.submit();
      expect(service.createFacility).toHaveBeenCalledWith('c1', expect.objectContaining({ name: 'North', city: 'Austin', state: 'TX', addressLine1: null, isActive: true }));
    });

    it('retires a facility through the edit', () => {
      service.updateFacility.mockReturnValue(of({ id: 'f1' }));
      const c = create({ id: 'f1', name: 'North', isActive: true, externalId: 'X' } as FacilityModel);
      c.form.patchValue({ isActive: false });
      c.submit();
      expect(service.updateFacility).toHaveBeenCalledWith('c1', 'f1', expect.objectContaining({ isActive: false, externalId: 'X' }));
    });

    describe('map point hint (Chunk 68a)', () => {
      const saved = (over: Partial<FacilityModel>) => ({ id: 'f1', name: 'North', isActive: true, postalCode: '97030', hasPoint: true, ...over }) as FacilityModel;
      const hint = (c: FacilityFormDialogComponent) => c.pointHint();

      it('says a map point was found for the saved ZIP', () => {
        expect(hint(create(saved({})))).toBe('Map point found');
      });

      it('says there is no map point for a ZIP that was not found', () => {
        expect(hint(create(saved({ hasPoint: false })))).toBe('No map point for this ZIP');
      });

      it('says nothing for a new facility, a facility with no ZIP, or once the ZIP box was changed', () => {
        expect(hint(create())).toBeNull();
        expect(hint(create(saved({ postalCode: null, hasPoint: false })))).toBeNull();
        const c = create(saved({}));
        c.form.patchValue({ postalCode: '98104' });
        expect(hint(c)).toBeNull();
      });

      it('renders the hint under the ZIP field', () => {
        const fixture = TestBed.createComponent(FacilityFormDialogComponent);
        fixture.componentInstance.clientId = 'c1';
        fixture.componentInstance.facility = saved({ hasPoint: false });
        fixture.detectChanges();
        expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="facility-point-hint"]')?.textContent).toContain('No map point for this ZIP');
      });
    });

    describe('credential requirements (Chunk 57c)', () => {
      const types = [
        { id: 't1', name: 'Orientation', isActive: true },
        { id: 't2', name: 'TB form', isActive: true },
      ];
      const rows = [
        { credentialTypeId: 'c1', typeName: 'Consent', isRequired: true },
        { credentialTypeId: 't1', typeName: 'Orientation', isRequired: true, facilityId: 'f1', facilityName: 'North' },
        { credentialTypeId: 't2', typeName: 'TB form', isRequired: false, facilityId: 'other', facilityName: 'Elsewhere' },
      ];

      beforeEach(() => {
        typeService.types.mockReturnValue(of(types));
        service.credentialRequirements.mockReturnValue(of(rows));
      });

      it('loads this facility\'s picks only, and shows the client-wide ones for information', () => {
        const c = create({ id: 'f1', name: 'North', isActive: true } as FacilityModel);
        expect(c.choices()).toEqual({ t1: 'required' });
        expect(c.clientWideText()).toBe('Consent');
      });

      it('saves the picks against the facility after the facility itself, only when they changed', () => {
        service.updateFacility.mockReturnValue(of({ id: 'f1' }));
        const c = create({ id: 'f1', name: 'North', isActive: true } as FacilityModel);
        c.submit();
        expect(service.replaceCredentialRequirements).not.toHaveBeenCalled();

        c.choose('t2', 'optional');
        c.submit();
        expect(service.replaceCredentialRequirements).toHaveBeenCalledWith('c1', 'f1', [
          { credentialTypeId: 't1', isRequired: true },
          { credentialTypeId: 't2', isRequired: false },
        ]);
      });

      it('saves the picks of a new facility against the id it was given', () => {
        service.createFacility.mockReturnValue(of({ id: 'new1' }));
        const c = create();
        c.choose('t1', 'required');
        c.form.patchValue({ name: 'South' });
        c.submit();
        expect(service.replaceCredentialRequirements).toHaveBeenCalledWith('c1', 'new1', [{ credentialTypeId: 't1', isRequired: true }]);
      });

      it('keeps the facility and warns when only the requirements fail to save', () => {
        service.updateFacility.mockReturnValue(of({ id: 'f1' }));
        service.replaceCredentialRequirements.mockReturnValue(throwError(() => ({ error: { message: 'boom' } })));
        const c = create({ id: 'f1', name: 'North', isActive: true } as FacilityModel);
        const saved: unknown[] = [];
        c.saved.subscribe((x) => saved.push(x));
        c.choose('t2', 'required');
        c.submit();
        expect(toast.error).toHaveBeenCalled();
        expect(saved).toEqual([{ id: 'f1' }]);
        expect(c.error()).toBeNull();
      });

      it('never replaces a set it could not read', () => {
        service.credentialRequirements.mockReturnValue(throwError(() => new Error('down')));
        service.updateFacility.mockReturnValue(of({ id: 'f1' }));
        const c = create({ id: 'f1', name: 'North', isActive: true } as FacilityModel);
        c.choose('t2', 'required');
        c.submit();
        expect(service.replaceCredentialRequirements).not.toHaveBeenCalled();
      });
    });

    it('shows the server message when the name is already used by the client', () => {
      service.createFacility.mockReturnValue(throwError(() => ({ error: { message: 'That client already has a facility with that name.' } })));
      const c = create();
      c.form.patchValue({ name: 'North' });
      c.submit();
      expect(c.error()).toContain('already has a facility');
    });
  });

  describe('ContactFormDialogComponent', () => {
    function create(contact: Record<string, unknown> | null = null) {
      const fixture = TestBed.createComponent(ContactFormDialogComponent);
      fixture.componentInstance.clientId = 'c1';
      fixture.componentInstance.contact = contact as never;
      fixture.detectChanges();
      return fixture.componentInstance;
    }

    it('needs both names', () => {
      const c = create();
      c.submit();
      expect(service.createContact).not.toHaveBeenCalled();
      expect(c.nameError('firstName')).toBe('Enter the first name.');
      expect(c.nameError('lastName')).toBe('Enter the last name.');
    });

    it('adds a contact for the whole client', () => {
      service.createContact.mockReturnValue(of({ id: 'k1' }));
      const c = create();
      c.form.patchValue({ firstName: ' Ann ', lastName: 'Lee', role: ClientContactRoleConstants.Credentialing, isPrimary: true, email: ' ann@mercy.test ' });
      c.submit();
      expect(service.createContact).toHaveBeenCalledWith(
        'c1',
        expect.objectContaining({ firstName: 'Ann', lastName: 'Lee', role: 'Credentialing', facilityId: null, email: 'ann@mercy.test', isPrimary: true, isActive: true }),
      );
    });

    it('fills the form from the contact it edits', () => {
      service.updateContact.mockReturnValue(of({ id: 'k1' }));
      const c = create({ id: 'k1', firstName: 'Ann', lastName: 'Lee', role: ClientContactRoleConstants.Billing, facilityId: 'f1', isPrimary: false, isActive: true });
      expect(c.form.controls.facilityId.value).toBe('f1');
      c.form.patchValue({ isActive: false });
      c.submit();
      expect(service.updateContact).toHaveBeenCalledWith('c1', 'k1', expect.objectContaining({ facilityId: 'f1', isActive: false }));
    });

    it('shows the server message when the save fails', () => {
      service.createContact.mockReturnValue(throwError(() => ({ error: { message: 'That e-mail address is not valid.' } })));
      const c = create();
      c.form.patchValue({ firstName: 'Ann', lastName: 'Lee' });
      c.submit();
      expect(c.error()).toContain('not valid');
    });
  });
});
