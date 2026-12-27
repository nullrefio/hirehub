import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ClientService } from '../../shared/services/client.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { makeAssignment } from './assignment-fixtures';
import { AssignmentFormDialogComponent } from './assignment-form-dialog';
import { AssignmentService } from './assignment.service';

describe('AssignmentFormDialogComponent', () => {
  const create$ = vi.fn();
  const update$ = vi.fn();

  function create(hasViewRates: boolean, assignment: ReturnType<typeof makeAssignment> | null = null) {
    TestBed.configureTestingModule({
      imports: [AssignmentFormDialogComponent],
      providers: [
        { provide: AssignmentService, useValue: { create: create$, update: update$ } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: ClientService, useValue: { allFacilities: () => of([]), list: () => of({ items: [] }) } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => hasViewRates && p === Permission.ViewRates } },
      ],
    });
    const fixture = TestBed.createComponent(AssignmentFormDialogComponent);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('assignment', assignment);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    create$.mockReset();
    update$.mockReset();
  });

  it('sends no rate fields without ViewRates', () => {
    create$.mockReturnValue(of(makeAssignment()));
    const fixture = create(false);
    fixture.componentInstance.form.patchValue({ startDate: '2026-10-05', endDate: '2027-01-04', payRate: 50, billRate: 70, ratePeriod: 'Hourly' });
    fixture.componentInstance.submit();
    expect(create$).toHaveBeenCalledTimes(1);
    const sent = create$.mock.calls[0][1];
    expect(sent.payRate).toBeUndefined();
    expect(sent.billRate).toBeUndefined();
    expect(sent.startDate).toBe('2026-10-05');
    expect(sent.endDate).toBe('2027-01-04');
  });

  it('sends the rates with ViewRates', () => {
    create$.mockReturnValue(of(makeAssignment()));
    const fixture = create(true);
    fixture.componentInstance.form.patchValue({ startDate: '2026-10-05', endDate: '2027-01-04', payRate: 50, billRate: 70, ratePeriod: 'Hourly' });
    fixture.componentInstance.submit();
    const sent = create$.mock.calls[0][1];
    expect(sent.payRate).toBe(50);
    expect(sent.billRate).toBe(70);
  });

  it('does not submit without dates', () => {
    const fixture = create(false);
    fixture.componentInstance.submit();
    expect(create$).not.toHaveBeenCalled();
  });

  it('pre-fills the facility record from the job\'s suggestion and sends it with the name', () => {
    create$.mockReturnValue(of(makeAssignment()));
    const fixture = create(false);
    fixture.componentInstance.suggestion = { facility: 'Mercy North', facilityId: 'f1' } as never;
    fixture.componentInstance.ngOnInit();
    fixture.componentInstance.form.patchValue({ startDate: '2026-10-05', endDate: '2027-01-04' });
    fixture.componentInstance.submit();
    const sent = create$.mock.calls[0][1];
    expect(sent.facilityId).toBe('f1');
    expect(sent.facility).toBe('Mercy North');
  });

  it('keeps an older text facility when none is picked, and replaces both when one is', () => {
    update$.mockReturnValue(of(makeAssignment()));
    const fixture = create(false, makeAssignment({ facility: 'Old General', facilityId: null }));
    const c = fixture.componentInstance;
    expect(c.facilityId()).toBeNull();
    expect(c.facilityName()).toBe('Old General');
    c.submit();
    expect(update$.mock.calls[0][1]).toEqual(expect.objectContaining({ facility: 'Old General', facilityId: null }));

    c.onFacilityPicked({ id: 'f2', name: 'Mercy South', clientId: 'c1', clientName: 'Mercy Health' } as never);
    c.submit();
    expect(update$.mock.calls[1][1]).toEqual(expect.objectContaining({ facility: 'Mercy South', facilityId: 'f2' }));
  });

  it('clears both when the facility is removed', () => {
    update$.mockReturnValue(of(makeAssignment()));
    const fixture = create(false, makeAssignment({ facility: 'Mercy North', facilityId: 'f1' }));
    const c = fixture.componentInstance;
    c.onFacilityPicked(null);
    c.submit();
    expect(update$.mock.calls[0][1]).toEqual(expect.objectContaining({ facility: null, facilityId: null }));
  });
});
