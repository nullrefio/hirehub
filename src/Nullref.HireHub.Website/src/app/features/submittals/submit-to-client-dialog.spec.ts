import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { ClientContactModel } from '../../api/models/client-contact-model';
import { ClientContactRoleConstants } from '../../api/models/client-contact-role-constants';
import { ClientService } from '../../shared/services/client.service';
import { makeDuplicate, makeDuplicateCheck, makeTicketSubmittals } from './submittal-fixtures';
import { SubmitToClientDialogComponent } from './submit-to-client-dialog';
import { SubmittalService } from './submittal.service';

describe('SubmitToClientDialogComponent', () => {
  const get = vi.fn();
  const duplicates = vi.fn();
  const contacts = vi.fn();

  const contact = (over: Partial<ClientContactModel>): ClientContactModel => ({
    id: 'cc',
    clientId: 'cl1',
    firstName: 'Jo',
    lastName: 'Ortiz',
    isActive: true,
    isPrimary: false,
    role: ClientContactRoleConstants.Other,
    ...over,
  });

  const all = [
    contact({ id: 'cc1', firstName: 'Jo', facilityId: 'f1', isPrimary: true }),
    contact({ id: 'cc2', firstName: 'Cy', lastName: 'Adams', facilityId: null, isPrimary: true }),
    contact({ id: 'cc3', firstName: 'Rae', facilityId: 'f1', isActive: false }),
    contact({ id: 'cc4', firstName: 'Zed', facilityId: 'f2' }),
  ];

  function create(header = makeTicketSubmittals({ clientId: 'cl1', clientName: 'Cedar Grove Health', facilityId: 'f1', facilityName: 'Cedar Grove', suggestedContactId: 'cc1' })) {
    get.mockReturnValue(of(header));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [SubmitToClientDialogComponent],
      providers: [
        { provide: SubmittalService, useValue: { get, duplicates } },
        { provide: ClientService, useValue: { contacts } },
      ],
    });
    const fixture = TestBed.createComponent(SubmitToClientDialogComponent);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('candidateName', 'Ada Nurse');
    fixture.detectChanges();
    return fixture;
  }

  const q = (f: { nativeElement: HTMLElement }, id: string) => f.nativeElement.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  beforeEach(() => {
    get.mockReset();
    duplicates.mockReset();
    duplicates.mockReturnValue(of(makeDuplicateCheck()));
    contacts.mockReset();
    contacts.mockReturnValue(of(all));
  });

  it('offers this facility\'s active contacts first, then client-wide ones, never a retired or another facility\'s contact', () => {
    const fixture = create();
    const ids = fixture.componentInstance.contacts().map((c) => c.id);
    expect(ids).toEqual(['cc1', 'cc2']);
    expect(fixture.componentInstance.form.controls.clientContactId.value).toBe('cc1');
    expect(q(fixture, 'submit-contact')).not.toBeNull();
  });

  it('pre-selects the suggested contact, falling back to the first one', () => {
    const fixture = create(makeTicketSubmittals({ clientId: 'cl1', facilityId: 'f1', suggestedContactId: 'cc2' }));
    expect(fixture.componentInstance.form.controls.clientContactId.value).toBe('cc2');
    const none = create(makeTicketSubmittals({ clientId: 'cl1', facilityId: 'f1', suggestedContactId: null }));
    expect(none.componentInstance.form.controls.clientContactId.value).toBe('cc1');
  });

  it('confirms with the picked contact and note, and hides the rates without ViewRates', () => {
    const fixture = create();
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    expect(q(fixture, 'submit-bill')).toBeNull();
    fixture.componentInstance.form.patchValue({ clientContactId: 'cc2', note: '  Strong ICU background ' });

    fixture.componentInstance.submit();

    expect(confirmed).toHaveBeenCalledWith({ clientContactId: 'cc2', note: 'Strong ICU background' });
  });

  it('shows and sends the rates only when the server says the viewer may see them', () => {
    const fixture = create(makeTicketSubmittals({ canViewRates: true, clientId: 'cl1', facilityId: 'f1', suggestedContactId: 'cc1' }));
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    expect(q(fixture, 'submit-bill')).not.toBeNull();
    fixture.componentInstance.form.patchValue({ billRate: '92.5', payRate: '' });

    fixture.componentInstance.submit();

    expect(confirmed).toHaveBeenCalledWith({ clientContactId: 'cc1', note: null, billRatePresented: 92.5, payRatePresented: null });
  });

  it('refuses a negative rate and says why', () => {
    const fixture = create(makeTicketSubmittals({ canViewRates: true, clientId: 'cl1', facilityId: 'f1', suggestedContactId: 'cc1' }));
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.form.patchValue({ payRate: '-5' });

    fixture.componentInstance.submit();

    expect(confirmed).not.toHaveBeenCalled();
    expect(fixture.componentInstance.rateError('payRate')).toBe('Enter a rate of zero or more.');
  });

  it('records without a contact for a job with no facility', () => {
    const fixture = create(makeTicketSubmittals({}));
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    expect(contacts).not.toHaveBeenCalled();
    expect(q(fixture, 'submit-no-contacts')?.textContent).toContain('no facility');

    fixture.componentInstance.submit();

    expect(confirmed).toHaveBeenCalledWith({ clientContactId: null, note: null });
  });

  it('warns, in words with an icon, that the candidate was already submitted to this client, and still lets the person submit', () => {
    duplicates.mockReturnValue(of(makeDuplicateCheck({ items: [makeDuplicate()] })));
    const fixture = create();
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);

    expect(q(fixture, 'duplicate-warning')?.textContent).toContain('Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job).');
    expect(q(fixture, 'duplicate-title')?.textContent).toContain('Check before you submit');
    expect(q(fixture, 'duplicate-warning')?.querySelector('svg')).not.toBeNull();
    fixture.componentInstance.submit();

    expect(confirmed).toHaveBeenCalled();
  });

  it('shows no warning when nobody sent the candidate there', () => {
    const fixture = create();
    expect(q(fixture, 'duplicate-warning')).toBeNull();
  });

  it('turns the button off, and refuses to submit, when the company blocks duplicates', () => {
    duplicates.mockReturnValue(of(makeDuplicateCheck({ blockDuplicates: true, isBlocked: true, items: [makeDuplicate()] })));
    const fixture = create();
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.detectChanges();

    expect(q(fixture, 'duplicate-title')?.textContent).toContain('Blocked');
    expect(q(fixture, 'duplicate-hint')?.textContent).toContain('will be refused');
    expect(q(fixture, 'submit-confirm')?.querySelector('button')?.disabled).toBe(true);
    fixture.componentInstance.submit();
    expect(confirmed).not.toHaveBeenCalled();
  });

  it('works without the warning when the duplicate check cannot be loaded (the server still enforces the block)', () => {
    duplicates.mockReturnValue(throwError(() => new Error('500')));
    const fixture = create();
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.submit();
    expect(q(fixture, 'duplicate-warning')).toBeNull();
    expect(confirmed).toHaveBeenCalled();
  });

  it('still works when the contacts or the header cannot be loaded (the server falls back to the primary contact)', () => {
    contacts.mockReturnValue(throwError(() => new Error('500')));
    const fixture = create();
    expect(fixture.componentInstance.contacts()).toEqual([]);
    const confirmed = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.submit();
    expect(confirmed).toHaveBeenCalledWith({ clientContactId: null, note: null });

    get.mockReturnValue(throwError(() => new Error('500')));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [SubmitToClientDialogComponent],
      providers: [
        { provide: SubmittalService, useValue: { get, duplicates } },
        { provide: ClientService, useValue: { contacts } },
      ],
    });
    const broken = TestBed.createComponent(SubmitToClientDialogComponent);
    broken.componentRef.setInput('ticketId', 't1');
    broken.detectChanges();
    expect(broken.componentInstance.loading()).toBe(false);
  });
});
