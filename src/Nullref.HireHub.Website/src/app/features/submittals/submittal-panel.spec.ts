import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { of, throwError } from 'rxjs';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { ClientService } from '../../shared/services/client.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { HelpPreferencesService } from '../../shared/tours/help-preferences.service';
import { makeDuplicate, makeDuplicateCheck, makeSubmittal, makeTicketSubmittals } from './submittal-fixtures';
import { SubmittalPanelComponent } from './submittal-panel';
import { SubmittalService } from './submittal.service';

describe('SubmittalPanelComponent', () => {
  const get = vi.fn();
  const duplicates = vi.fn();
  const create = vi.fn();
  const success = vi.fn();
  const error = vi.fn();

  function render(inputs: { canEdit?: boolean; showWhenEmpty?: boolean } = {}) {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [SubmittalPanelComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: SubmittalService, useValue: { get, create, duplicates, updateStatus: vi.fn() } },
        { provide: ClientService, useValue: { contacts: () => of([]) } },
        { provide: ToastService, useValue: { success, error } },
      ],
    });
    const fixture = TestBed.createComponent(SubmittalPanelComponent);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('stageId', 's1');
    fixture.componentRef.setInput('candidateName', 'Ada Nurse');
    fixture.componentRef.setInput('canEdit', inputs.canEdit ?? true);
    fixture.componentRef.setInput('showWhenEmpty', inputs.showWhenEmpty ?? false);
    fixture.detectChanges();
    return fixture;
  }

  const q = (f: { nativeElement: HTMLElement }, id: string) => f.nativeElement.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  beforeEach(() => {
    get.mockReset();
    duplicates.mockReset();
    duplicates.mockReturnValue(of(makeDuplicateCheck()));
    create.mockReset();
    success.mockReset();
    error.mockReset();
  });

  it('renders nothing for an application that was never submitted', () => {
    get.mockReturnValue(of(makeTicketSubmittals()));
    const fixture = render();
    expect(fixture.componentInstance.empty()).toBe(true);
    expect(q(fixture, 'submittal-panel')).toBeNull();
  });

  it('shows the section with a record button in a Submitted-to-client stage even with none yet', () => {
    get.mockReturnValue(of(makeTicketSubmittals()));
    const fixture = render({ showWhenEmpty: true });
    expect(q(fixture, 'submittal-none')?.textContent).toContain('Not sent to the client yet');
    expect(q(fixture, 'submittal-record')).not.toBeNull();
  });

  it('warns about a submittal of the same candidate to the same client on another card, even before this card has one', () => {
    get.mockReturnValue(of(makeTicketSubmittals()));
    duplicates.mockReturnValue(of(makeDuplicateCheck({ items: [makeDuplicate()] })));
    const fixture = render();

    expect(fixture.componentInstance.empty()).toBe(false);
    expect(q(fixture, 'submittal-panel')).not.toBeNull();
    expect(q(fixture, 'duplicate-warning')?.textContent).toContain('Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job).');
    expect(q(fixture, 'submittal-none')?.textContent).toContain('Not sent to the client yet');
    expect(q(fixture, 'submittal-record')).not.toBeNull();
  });

  it('does not warn about the card\'s own earlier submittal, which the list already shows', () => {
    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal()] })));
    duplicates.mockReturnValue(of(makeDuplicateCheck({ items: [makeDuplicate({ isThisTicket: true })] })));
    const fixture = render();

    expect(q(fixture, 'duplicate-warning')).toBeNull();
    expect(q(fixture, 'submittal-list')).not.toBeNull();
  });

  it('stays hidden for a never-submitted card when the duplicate check fails', () => {
    get.mockReturnValue(of(makeTicketSubmittals()));
    duplicates.mockReturnValue(throwError(() => new Error('500')));
    const fixture = render();

    expect(fixture.componentInstance.empty()).toBe(true);
    expect(q(fixture, 'duplicate-warning')).toBeNull();
  });

  it('lists each submittal with its status as words, the contact and the notes', () => {
    get.mockReturnValue(
      of(
        makeTicketSubmittals({
          items: [
            makeSubmittal({ id: 's2', status: SubmittalStatusConstants.InterviewRequested, note: 'Strong ICU', clientResponseNote: 'Wed 10am', clientRespondedAt: '2026-10-06T10:00:00Z' }),
            makeSubmittal({ id: 's1', contactName: null, contactTitle: null }),
          ],
        }),
      ),
    );
    const fixture = render();
    const rows = fixture.nativeElement.querySelectorAll('[data-testid="submittal-item"]');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Interview requested');
    expect(rows[0].textContent).toContain('Jo Ortiz');
    expect(rows[0].textContent).toContain('Strong ICU');
    expect(rows[0].textContent).toContain('Wed 10am');
    expect(rows[1].textContent).toContain('No contact recorded');
  });

  it('shows the presented rates only when the server sent them', () => {
    get.mockReturnValue(of(makeTicketSubmittals({ canViewRates: true, items: [makeSubmittal({ canViewRates: true, billRatePresented: 92.5, payRatePresented: 61 })] })));
    expect(q(render(), 'submittal-rates')?.textContent).toContain('$92.50 bill, $61.00 pay');

    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal({ canViewRates: false, billRatePresented: null, payRatePresented: null })] })));
    expect(q(render(), 'submittal-rates')).toBeNull();
  });

  it('offers the record actions only to someone who may move the card', () => {
    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal()] })));
    const fixture = render({ canEdit: false });
    expect(q(fixture, 'submittal-record')).toBeNull();
    expect(q(fixture, 'submittal-answer')).toBeNull();
  });

  it('puts a hand-recorded submittal at the top of the list', () => {
    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal({ id: 'old' })] })));
    const fixture = render();
    create.mockReturnValue(of(makeSubmittal({ id: 'new', note: 'fresh' })));

    fixture.componentInstance.record({ clientContactId: 'cc1', note: 'fresh' });

    expect(create).toHaveBeenCalledWith('t1', { clientContactId: 'cc1', note: 'fresh' });
    expect(fixture.componentInstance.items().map((s) => s.id)).toEqual(['new', 'old']);
    expect(success).toHaveBeenCalledWith('Submittal recorded.');
  });

  it('shows the server message and keeps the list when a submit is refused as Do Not Return (422 do_not_return)', () => {
    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal({ id: 'old' })] })));
    const fixture = render();
    const message = "Do Not Return at St. Mary's (facility), set 2026-09-12.";
    create.mockReturnValue(throwError(() => ({ status: 422, error: { code: 'do_not_return', message } })));

    fixture.componentInstance.record({ clientContactId: 'cc1', note: null });

    expect(error).toHaveBeenCalledWith(message);
    expect(success).not.toHaveBeenCalled();
    expect(fixture.componentInstance.items().map((s) => s.id)).toEqual(['old']);
    expect(fixture.componentInstance.recording()).toBe(false);
  });

  it('replaces a row with the client\'s answer', () => {
    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal({ id: 's1' })] })));
    const fixture = render();
    fixture.componentInstance.answering.set(fixture.componentInstance.items()[0]);

    fixture.componentInstance.onAnswered(makeSubmittal({ id: 's1', status: SubmittalStatusConstants.Accepted }));

    expect(fixture.componentInstance.items()[0].status).toBe(SubmittalStatusConstants.Accepted);
    expect(fixture.componentInstance.answering()).toBeNull();
  });

  it('says so, and can retry, when the submittals cannot be loaded', () => {
    get.mockReturnValue(throwError(() => new Error('500')));
    const fixture = render();
    expect(q(fixture, 'submittals-failed')).not.toBeNull();
    get.mockReturnValue(of(makeTicketSubmittals({ items: [makeSubmittal()] })));
    fixture.componentInstance.load();
    expect(fixture.componentInstance.failed()).toBe(false);
    expect(fixture.componentInstance.items().length).toBe(1);
  });
});
