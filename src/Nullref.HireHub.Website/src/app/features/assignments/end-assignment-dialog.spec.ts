import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { AssignmentCancelledByConstants } from '../../api/models/assignment-cancelled-by-constants';
import { AssignmentCancellationReasonModel } from '../../api/models/assignment-cancellation-reason-model';
import { AssignmentStatusConstants } from '../../api/models/assignment-status-constants';
import { AssignmentCancellationReasonService } from '../../api/services/assignment-cancellation-reason.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { makeAssignment } from './assignment-fixtures';
import { AssignmentService } from './assignment.service';
import { EndAssignmentDialogComponent, EndAssignmentMode } from './end-assignment-dialog';

describe('EndAssignmentDialogComponent', () => {
  const endEarly = vi.fn();
  const cancel = vi.fn();
  const reasons: AssignmentCancellationReasonModel[] = [
    { id: 'r1', name: 'Census low', defaultCancelledBy: AssignmentCancelledByConstants.Facility, isActive: true, sortOrder: 1 },
    { id: 'r2', name: 'Found another job', defaultCancelledBy: AssignmentCancelledByConstants.Clinician, isActive: true, sortOrder: 2 },
    { id: 'r3', name: 'Other', defaultCancelledBy: null, isActive: true, sortOrder: 3 },
  ];
  const listReasons = vi.fn();

  function create(mode: EndAssignmentMode) {
    TestBed.configureTestingModule({
      imports: [EndAssignmentDialogComponent],
      providers: [
        { provide: AssignmentService, useValue: { endEarly, cancel } },
        { provide: AssignmentCancellationReasonService, useValue: { apiV1AssignmentCancellationReasonsGet: listReasons } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(EndAssignmentDialogComponent);
    fixture.componentRef.setInput('assignment', makeAssignment());
    fixture.componentRef.setInput('mode', mode);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    endEarly.mockReset();
    cancel.mockReset();
    listReasons.mockReset();
    listReasons.mockReturnValue(of({ items: reasons }));
  });

  const pick = (fixture: ReturnType<typeof create>, who: AssignmentCancelledByConstants | null, reasonId: string) => {
    if (who) fixture.componentInstance.form.controls.cancelledBy.setValue(who);
    fixture.componentInstance.form.controls.cancellationReasonId.setValue(reasonId);
  };

  it('end early defaults the last day to the day before the planned end', () => {
    const fixture = create('end-early');
    expect(fixture.componentInstance.form.controls.lastDay.value).toBe('2026-12-18');
  });

  it('end early needs a reason of at least 3 characters', () => {
    const fixture = create('end-early');
    fixture.componentInstance.form.patchValue({ reason: 'ab' });
    fixture.componentInstance.submit();
    expect(endEarly).not.toHaveBeenCalled();
    expect(fixture.componentInstance.reasonError()).toBeTruthy();
  });

  it('end early rejects a last day on or after the planned end', () => {
    const fixture = create('end-early');
    fixture.componentInstance.form.patchValue({ lastDay: '2026-12-19', reason: 'Family emergency' });
    fixture.componentInstance.submit();
    expect(endEarly).not.toHaveBeenCalled();
    expect(fixture.componentInstance.lastDayError()).toBeTruthy();
  });

  it('end early sends the last day and the trimmed reason', () => {
    const updated = makeAssignment({ status: AssignmentStatusConstants.EndedEarly, endDate: '2026-12-18', plannedEndDate: '2026-12-19' });
    endEarly.mockReturnValue(of(updated));
    const fixture = create('end-early');
    const emitted = vi.fn();
    fixture.componentInstance.finished.subscribe(emitted);
    fixture.componentInstance.form.patchValue({ reason: ' Family emergency ' });
    pick(fixture, AssignmentCancelledByConstants.Clinician, 'r2');
    fixture.componentInstance.submit();
    expect(endEarly).toHaveBeenCalledWith('t1', { lastDay: '2026-12-18', reason: 'Family emergency', cancelledBy: AssignmentCancelledByConstants.Clinician, cancellationReasonId: 'r2' });
    expect(emitted).toHaveBeenCalledWith(updated);
  });

  it('cancel works without a reason and sends null', () => {
    cancel.mockReturnValue(of(makeAssignment({ status: AssignmentStatusConstants.Cancelled })));
    const fixture = create('cancel');
    pick(fixture, AssignmentCancelledByConstants.Facility, 'r1');
    fixture.componentInstance.submit();
    expect(cancel).toHaveBeenCalledWith('t1', { reason: null, cancelledBy: AssignmentCancelledByConstants.Facility, cancellationReasonId: 'r1' });
    expect(endEarly).not.toHaveBeenCalled();
  });

  it.each(['cancel', 'end-early'] as const)('%s needs who called it off and a reason, and says so', (mode) => {
    const fixture = create(mode);
    if (mode === 'end-early') fixture.componentInstance.form.patchValue({ reason: 'Family emergency' });
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect(cancel).not.toHaveBeenCalled();
    expect(endEarly).not.toHaveBeenCalled();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="end-who-error"]')?.textContent).toContain('Say who called it off.');
    expect(el.textContent).toContain('Pick a reason.');
  });

  it('offers who called it off as a real fieldset with a legend and three radios', () => {
    const el = create('cancel').nativeElement as HTMLElement;
    const set = el.querySelector('fieldset[data-testid="end-who"]');
    expect(set?.querySelector('legend')?.textContent).toContain('Who called it off?');
    expect(Array.from(set!.querySelectorAll('input[type="radio"]'))).toHaveLength(3);
    expect(Array.from(el.querySelectorAll('[data-testid="end-reason-select"] option')).map((o) => o.textContent?.trim())).toEqual(['Choose a reason', 'Census low', 'Found another job', 'Other']);
  });

  it('pre-selects the reason\'s usual party while nobody is chosen, and never overwrites a choice', () => {
    const fixture = create('cancel');
    const form = fixture.componentInstance.form.controls;
    form.cancellationReasonId.setValue('r1');
    fixture.componentInstance.onReasonPicked();
    expect(form.cancelledBy.value).toBe(AssignmentCancelledByConstants.Facility);
    form.cancellationReasonId.setValue('r2');
    fixture.componentInstance.onReasonPicked();
    expect(form.cancelledBy.value).toBe(AssignmentCancelledByConstants.Facility);
    form.cancelledBy.setValue('');
    form.cancellationReasonId.setValue('r3');
    fixture.componentInstance.onReasonPicked();
    expect(form.cancelledBy.value).toBe('');
  });
});
