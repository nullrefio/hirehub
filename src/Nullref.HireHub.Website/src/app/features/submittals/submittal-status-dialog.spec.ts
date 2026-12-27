import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { ToastService } from '../../shared/notifications/toast.service';
import { makeSubmittal } from './submittal-fixtures';
import { SubmittalStatusDialogComponent } from './submittal-status-dialog';
import { SubmittalService } from './submittal.service';

describe('SubmittalStatusDialogComponent', () => {
  const updateStatus = vi.fn();
  const success = vi.fn();

  function create(submittal = makeSubmittal()) {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [SubmittalStatusDialogComponent],
      providers: [
        { provide: SubmittalService, useValue: { updateStatus } },
        { provide: ToastService, useValue: { success, error: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(SubmittalStatusDialogComponent);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('submittal', submittal);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    updateStatus.mockReset();
    success.mockReset();
  });

  it('starts from the current status and note', () => {
    const fixture = create(makeSubmittal({ status: SubmittalStatusConstants.ClientReviewing, clientResponseNote: 'looking' }));
    expect(fixture.componentInstance.form.getRawValue()).toEqual({ status: 'ClientReviewing', responseNote: 'looking' });
    expect(fixture.componentInstance.subtitle).toBe('Sent to Jo Ortiz');
  });

  it('saves the new status and a trimmed note, then reports it', () => {
    const updated = makeSubmittal({ status: SubmittalStatusConstants.InterviewRequested });
    updateStatus.mockReturnValue(of(updated));
    const fixture = create();
    const saved = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);
    fixture.componentInstance.form.patchValue({ status: SubmittalStatusConstants.InterviewRequested, responseNote: ' Wed 10am ' });

    fixture.componentInstance.submit();

    expect(updateStatus).toHaveBeenCalledWith('t1', 's1', { status: 'InterviewRequested', responseNote: 'Wed 10am' });
    expect(success).toHaveBeenCalledWith('Marked interview requested.');
    expect(saved).toHaveBeenCalledWith(updated);
  });

  it('sends a null note when it is left empty', () => {
    updateStatus.mockReturnValue(of(makeSubmittal()));
    const fixture = create();
    fixture.componentInstance.submit();
    expect(updateStatus).toHaveBeenCalledWith('t1', 's1', { status: 'Sent', responseNote: null });
  });

  it('shows the server\'s message and stays open when the save fails', () => {
    updateStatus.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404, error: { detail: 'Not found.' } })));
    const fixture = create();
    const saved = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);

    fixture.componentInstance.submit();

    expect(saved).not.toHaveBeenCalled();
    expect(fixture.componentInstance.error()).toBeTruthy();
    expect(fixture.componentInstance.saving()).toBe(false);
  });
});
