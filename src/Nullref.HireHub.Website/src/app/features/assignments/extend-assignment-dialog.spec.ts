import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { Permission } from '../../core/auth/auth.models';
import { ToastService } from '../../shared/notifications/toast.service';
import { makeAssignment } from './assignment-fixtures';
import { AssignmentService } from './assignment.service';
import { ExtendAssignmentDialogComponent } from './extend-assignment-dialog';

describe('ExtendAssignmentDialogComponent', () => {
  const extend = vi.fn();
  const success = vi.fn();

  let viewRates = false;

  function create(inputs: { proposedEndDate?: string | null } = {}) {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [ExtendAssignmentDialogComponent],
      providers: [
        { provide: AssignmentService, useValue: { extend } },
        { provide: ToastService, useValue: { success, error: vi.fn() } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => viewRates && p === Permission.ViewRates } },
      ],
    });
    const fixture = TestBed.createComponent(ExtendAssignmentDialogComponent);
    fixture.componentRef.setInput('assignment', makeAssignment());
    if (inputs.proposedEndDate !== undefined) fixture.componentRef.setInput('proposedEndDate', inputs.proposedEndDate);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    viewRates = false;
    extend.mockReset();
    success.mockReset();
  });

  it('suggests four weeks past the current end', () => {
    const fixture = create();
    expect(fixture.componentInstance.form.controls.newEndDate.value).toBe('2027-01-16');
  });

  it('pre-fills a proposed end date (from the timeline drag) without saving, and ignores one that is not after the current end', () => {
    const fixture = create({ proposedEndDate: '2027-01-10' });
    expect(fixture.componentInstance.form.controls.newEndDate.value).toBe('2027-01-10');
    expect(extend).not.toHaveBeenCalled();

    const stale = create({ proposedEndDate: '2026-12-01' });
    expect(stale.componentInstance.form.controls.newEndDate.value).toBe('2027-01-16');
  });

  it('works with the few fields a timeline bar carries', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [ExtendAssignmentDialogComponent],
      providers: [
        { provide: AssignmentService, useValue: { extend } },
        { provide: ToastService, useValue: { success, error: vi.fn() } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => viewRates && p === Permission.ViewRates } },
      ],
    });
    const fixture = TestBed.createComponent(ExtendAssignmentDialogComponent);
    fixture.componentRef.setInput('assignment', { ticketId: 't9', candidateName: 'Bea Cole', jobTitle: 'ER RN', endDate: '2027-02-01' });
    fixture.detectChanges();
    expect(fixture.componentInstance.form.controls.newEndDate.value).toBe('2027-03-01');
  });

  it('refuses a date that is not after the current end, without calling the server', () => {
    const fixture = create();
    fixture.componentInstance.form.patchValue({ newEndDate: '2026-12-19' });
    fixture.componentInstance.submit();
    expect(extend).not.toHaveBeenCalled();
    expect(fixture.componentInstance.dateError()).toContain('must be after');
  });

  it('sends the new end date and emits the updated assignment', () => {
    const updated = makeAssignment({ endDate: '2027-01-16', extensionCount: 1 });
    extend.mockReturnValue(of(updated));
    const fixture = create();
    const emitted = vi.fn();
    fixture.componentInstance.extended.subscribe(emitted);
    fixture.componentInstance.form.patchValue({ note: '  Unit needs cover  ' });
    fixture.componentInstance.submit();
    expect(extend).toHaveBeenCalledWith('t1', { newEndDate: '2027-01-16', note: 'Unit needs cover' });
    expect(emitted).toHaveBeenCalledWith(updated);
    expect(success).toHaveBeenCalled();
  });

  it('shows the server message when the extension is refused', () => {
    extend.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 422, error: { message: 'Pick a later date.' } })));
    const fixture = create();
    fixture.componentInstance.submit();
    expect(fixture.componentInstance.error()).toBeTruthy();
    expect(fixture.componentInstance.saving()).toBe(false);
  });

  it('offers no rate fields without ViewRates', () => {
    const fixture = create();
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="extend-rates"]')).toBeNull();
  });

  it('sends a new pay and bill rate with ViewRates, and only the ones typed', () => {
    viewRates = true;
    extend.mockReturnValue(of(makeAssignment({ endDate: '2027-01-16', extensionCount: 1 })));
    const fixture = create();
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="extend-rates"]')).not.toBeNull();

    fixture.componentInstance.form.patchValue({ newBillRate: 82.5 });
    fixture.componentInstance.submit();

    expect(extend).toHaveBeenCalledWith('t1', { newEndDate: '2027-01-16', note: null, newBillRate: 82.5 });
  });

  it('sends no rate keys when none was typed, even with ViewRates', () => {
    viewRates = true;
    extend.mockReturnValue(of(makeAssignment()));
    const fixture = create();
    fixture.componentInstance.submit();
    expect(extend).toHaveBeenCalledWith('t1', { newEndDate: '2027-01-16', note: null });
  });

  it('refuses a negative rate without calling the server', () => {
    viewRates = true;
    const fixture = create();
    fixture.componentInstance.form.patchValue({ newPayRate: -1 });
    fixture.componentInstance.submit();
    expect(extend).not.toHaveBeenCalled();
  });
});
