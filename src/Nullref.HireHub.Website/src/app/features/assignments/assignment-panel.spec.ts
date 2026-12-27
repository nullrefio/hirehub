import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../shared/tours/help-preferences.service';
import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { AssignmentStatusConstants } from '../../api/models/assignment-status-constants';
import { TicketService } from '../../api/services/ticket.service';
import { AuthService } from '../../core/auth/auth.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { AssignmentCancelledByConstants } from '../../api/models/assignment-cancelled-by-constants';
import { makeAssignment } from './assignment-fixtures';
import { AssignmentPanelComponent } from './assignment-panel';
import { AssignmentService } from './assignment.service';

describe('AssignmentPanelComponent', () => {
  const get = vi.fn();
  const evaluationGet = vi.fn(() => of({ ticketId: 't1', assignmentId: 'a1', canManageDoNotReturn: false, items: [] }));

  function create(canEdit = true) {
    TestBed.configureTestingModule({
      imports: [AssignmentPanelComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AssignmentService, useValue: { get } },
        { provide: TicketService, useValue: { apiV1TicketsIdAssignmentEvaluationGet: evaluationGet } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: AuthService, useValue: { hasPermission: () => false } },
      ],
    });
    const fixture = TestBed.createComponent(AssignmentPanelComponent);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('stageId', 's1');
    fixture.componentRef.setInput('canEdit', canEdit);
    fixture.detectChanges();
    return fixture;
  }

  const text = (f: { nativeElement: HTMLElement }, id: string) => f.nativeElement.querySelector(`[data-testid="${id}"]`)?.textContent ?? null;

  beforeEach(() => get.mockReset());

  it('renders nothing when there is no assignment and nothing to record', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: null, canRecord: false, suggestion: null }));
    const fixture = create();
    expect(fixture.componentInstance.empty()).toBe(true);
    expect(fixture.nativeElement.querySelector('[data-testid="assignment-panel"]')).toBeNull();
  });

  it('offers to record an assignment for a Hired ticket without one', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: null, canRecord: true, suggestion: null }));
    const fixture = create();
    expect(text(fixture, 'assignment-record')).toContain('Record assignment');
  });

  it('shows the status as words and the extension count', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ extensionCount: 1 }), canRecord: false, suggestion: null }));
    const fixture = create();
    expect(text(fixture, 'assignment-status')).toContain('Active');
    expect(text(fixture, 'assignment-extension-count')).toContain('Extended once');
  });

  it('shows the client next to the facility when the facility is a record', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ facility: 'Mercy North', facilityId: 'f1', clientName: 'Mercy Health' }), canRecord: false, suggestion: null }));
    const fixture = create();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Mercy North · Mercy Health');
  });

  it('hides the rates block when the server sent no rates', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ canViewRates: false }), canRecord: false, suggestion: null }));
    const fixture = create();
    expect(fixture.nativeElement.querySelector('[data-testid="assignment-rates"]')).toBeNull();
  });

  it('lists the rates an extension changed, as words, only when the server sent them', () => {
    const ext = { id: 'e1', previousEndDate: '2026-12-19', newEndDate: '2027-01-16', createdAt: '2026-12-01T10:00:00Z', createdByName: 'Ann', createdByUserId: 'u1', note: null };
    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ extensionCount: 1, extensions: [{ ...ext, previousPayRate: 50, previousBillRate: 70, newPayRate: 55, newBillRate: 80 }] }), canRecord: false, suggestion: null }));
    const fixture = create();
    expect(text(fixture, 'assignment-history-rates')).toContain('pay $50.00 to $55.00');
    expect(text(fixture, 'assignment-history-rates')).toContain('bill $70.00 to $80.00');
    TestBed.resetTestingModule();

    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ extensionCount: 1, extensions: [{ ...ext, previousPayRate: null, previousBillRate: null, newPayRate: null, newBillRate: null }] }), canRecord: false, suggestion: null }));
    const hidden = create();
    expect(text(hidden, 'assignment-history-rates')).toBeNull();
    expect(text(hidden, 'assignment-history')).toContain('now');
  });

  it('shows the end reason for an assignment ended early', () => {
    get.mockReturnValue(
      of({ ticketId: 't1', assignment: makeAssignment({ status: AssignmentStatusConstants.EndedEarly, endReason: 'Family emergency', endDate: '2026-11-20', plannedEndDate: '2026-12-19' }), canRecord: false, suggestion: null }),
    );
    const fixture = create();
    expect(text(fixture, 'assignment-end-reason')).toContain('Family emergency');
    expect(text(fixture, 'assignment-planned-end')).toContain('Dec 19, 2026');
    expect(text(fixture, 'assignment-planned-end')).toContain('Nov 20, 2026');
  });

  it('shows who called a closed assignment off and why, next to the free-text reason (Chunk 67a)', () => {
    get.mockReturnValue(
      of({
        ticketId: 't1',
        assignment: makeAssignment({ status: AssignmentStatusConstants.Cancelled, cancelledBy: AssignmentCancelledByConstants.Facility, cancellationReasonName: 'Census low', endReason: 'Unit closed for the winter' }),
        canRecord: false,
        suggestion: null,
      }),
    );
    const fixture = create();
    expect(text(fixture, 'assignment-called-off')).toBe('Facility · Census low');
    expect(fixture.nativeElement.textContent).toContain('Called off by');
    expect(text(fixture, 'assignment-end-reason')).toContain('Unit closed for the winter');
  });

  it('says nothing about a party for a row from before the fall-off record', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ status: AssignmentStatusConstants.Cancelled, endReason: 'Old reason' }), canRecord: false, suggestion: null }));
    const fixture = create();
    expect(fixture.nativeElement.querySelector('[data-testid="assignment-called-off"]')).toBeNull();
  });

  it('shows the "How did it go?" card for a started assignment and not for a Scheduled or Cancelled one (Chunk 67b)', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ status: AssignmentStatusConstants.Active }), canRecord: false, suggestion: null }));
    const active = create();
    active.detectChanges();
    expect(active.nativeElement.querySelector('[data-testid="evaluation-card"]')).not.toBeNull();
    expect(active.nativeElement.textContent).toContain('How did it go?');
    TestBed.resetTestingModule();

    for (const status of [AssignmentStatusConstants.Scheduled, AssignmentStatusConstants.Cancelled]) {
      get.mockReturnValue(of({ ticketId: 't1', assignment: makeAssignment({ status }), canRecord: false, suggestion: null }));
      const f = create();
      f.detectChanges();
      expect(f.nativeElement.querySelector('[data-testid="evaluation-card"]')).toBeNull();
      TestBed.resetTestingModule();
    }
  });

  it('shows an error state when loading fails', () => {
    get.mockReturnValue(throwError(() => new Error('boom')));
    const fixture = create();
    expect(fixture.nativeElement.querySelector('[data-testid="assignment-failed"]')).not.toBeNull();
  });

  it('reloads when the stage changes', () => {
    get.mockReturnValue(of({ ticketId: 't1', assignment: null, canRecord: false, suggestion: null }));
    const fixture = create();
    expect(get).toHaveBeenCalledTimes(1);
    fixture.componentRef.setInput('stageId', 's2');
    fixture.detectChanges();
    expect(get).toHaveBeenCalledTimes(2);
  });
});
