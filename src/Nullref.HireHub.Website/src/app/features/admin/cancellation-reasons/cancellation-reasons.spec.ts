import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { AssignmentCancelledByConstants } from '../../../api/models/assignment-cancelled-by-constants';
import { AssignmentCancellationReasonModel } from '../../../api/models/assignment-cancellation-reason-model';
import { AssignmentCancellationReasonService } from '../../../api/services/assignment-cancellation-reason.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { CancellationReasonsComponent } from './cancellation-reasons';
import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';

describe('CancellationReasonsComponent', () => {
  const census: AssignmentCancellationReasonModel = { id: 'r1', name: 'Census low', defaultCancelledBy: AssignmentCancelledByConstants.Facility, isActive: true, sortOrder: 20 };
  const found: AssignmentCancellationReasonModel = { id: 'r2', name: 'Found another job', defaultCancelledBy: AssignmentCancelledByConstants.Clinician, isActive: true, sortOrder: 10 };
  const old: AssignmentCancellationReasonModel = { id: 'r3', name: 'Old reason', defaultCancelledBy: null, isActive: false, sortOrder: 5 };
  const api = { apiV1AssignmentCancellationReasonsGet: vi.fn(), apiV1AssignmentCancellationReasonsPost: vi.fn(), apiV1AssignmentCancellationReasonsIdPut: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  const confirmSvc = { confirm: vi.fn().mockResolvedValue(true), confirmDelete: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<CancellationReasonsComponent>>;

  function create(): CancellationReasonsComponent {
    TestBed.configureTestingModule({
      imports: [CancellationReasonsComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AssignmentCancellationReasonService, useValue: api },
        { provide: ToastService, useValue: toast },
        { provide: ConfirmService, useValue: confirmSvc },
      ],
    });
    fixture = TestBed.createComponent(CancellationReasonsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const rows = () => Array.from(fixture.nativeElement.querySelectorAll('tbody tr')) as HTMLElement[];

  beforeEach(() => {
    api.apiV1AssignmentCancellationReasonsGet.mockReset().mockReturnValue(of({ items: [old, census, found] }));
    api.apiV1AssignmentCancellationReasonsPost.mockReset();
    api.apiV1AssignmentCancellationReasonsIdPut.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
    confirmSvc.confirm.mockReset().mockResolvedValue(true);
  });

  it('asks for retired reasons too and lists the offered ones first, by sort order', () => {
    create();
    expect(api.apiV1AssignmentCancellationReasonsGet).toHaveBeenCalledWith({ includeInactive: true });
    expect(rows().map((r) => r.querySelector('th')?.textContent?.trim())).toEqual(['Found another job', 'Census low', 'Old reason']);
    expect(rows()[0].textContent).toContain('Clinician');
    expect(rows()[2].textContent).toContain('Retired');
    expect(rows()[2].textContent).toContain('No usual party');
  });

  it('says why when the list cannot be loaded, with a retry', () => {
    api.apiV1AssignmentCancellationReasonsGet.mockReturnValue(throwError(() => ({ status: 403 })));
    create();
    expect(fixture.nativeElement.querySelector('[data-testid="reasons-error"]')?.textContent).toContain('Manage Outcome Reasons');
    expect(fixture.nativeElement.querySelector('table')).toBeNull();
  });

  it('adds a reason with a trimmed name, the usual party and the next sort order', () => {
    const created: AssignmentCancellationReasonModel = { id: 'r4', name: 'Weather', defaultCancelledBy: AssignmentCancelledByConstants.Facility, isActive: true, sortOrder: 30 };
    api.apiV1AssignmentCancellationReasonsPost.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    expect(c.form.controls.sortOrder.value).toBe(30);
    c.form.patchValue({ name: '  Weather ', defaultCancelledBy: AssignmentCancelledByConstants.Facility });
    c.submit();
    expect(api.apiV1AssignmentCancellationReasonsPost).toHaveBeenCalledWith({ body: { name: 'Weather', defaultCancelledBy: AssignmentCancelledByConstants.Facility, sortOrder: 30, isActive: true } });
    expect(c.reasons()).toContainEqual(created);
    expect(c.showForm()).toBe(false);
  });

  it('will not save without a name', () => {
    const c = create();
    c.startCreate();
    c.submit();
    expect(api.apiV1AssignmentCancellationReasonsPost).not.toHaveBeenCalled();
    expect(c.showForm()).toBe(true);
  });

  it('renames a reason with a PUT of the whole record', () => {
    api.apiV1AssignmentCancellationReasonsIdPut.mockReturnValue(of({ ...census, name: 'Census too low' }));
    const c = create();
    c.startEdit(census);
    c.form.patchValue({ name: 'Census too low', sortOrder: 1 });
    c.submit();
    expect(api.apiV1AssignmentCancellationReasonsIdPut).toHaveBeenCalledWith({ id: 'r1', body: { name: 'Census too low', defaultCancelledBy: AssignmentCancelledByConstants.Facility, sortOrder: 1, isActive: true } });
    expect(c.reasons().find((r) => r.id === 'r1')?.name).toBe('Census too low');
  });

  it('shows the server message when a duplicate name is refused', () => {
    api.apiV1AssignmentCancellationReasonsPost.mockReturnValue(throwError(() => ({ status: 409, error: { detail: 'That name is taken.' } })));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Census low' });
    c.submit();
    expect(toast.error).toHaveBeenCalled();
    expect(c.saving()).toBe(false);
  });

  it('retires a reason after a confirmation and keeps the rest of the record', async () => {
    api.apiV1AssignmentCancellationReasonsIdPut.mockReturnValue(of({ ...census, isActive: false }));
    const c = create();
    await c.setActive(census, false);
    expect(confirmSvc.confirm).toHaveBeenCalled();
    expect(api.apiV1AssignmentCancellationReasonsIdPut).toHaveBeenCalledWith({ id: 'r1', body: { name: 'Census low', defaultCancelledBy: AssignmentCancelledByConstants.Facility, sortOrder: 20, isActive: false } });
    expect(c.reasons().find((r) => r.id === 'r1')?.isActive).toBe(false);
  });

  it('does nothing when the retire confirmation is declined, and brings a reason back without asking', async () => {
    const c = create();
    confirmSvc.confirm.mockResolvedValue(false);
    await c.setActive(census, false);
    expect(api.apiV1AssignmentCancellationReasonsIdPut).not.toHaveBeenCalled();
    api.apiV1AssignmentCancellationReasonsIdPut.mockReturnValue(of({ ...old, isActive: true }));
    confirmSvc.confirm.mockClear();
    await c.setActive(old, true);
    expect(confirmSvc.confirm).not.toHaveBeenCalled();
    expect(api.apiV1AssignmentCancellationReasonsIdPut).toHaveBeenCalledWith({ id: 'r3', body: { name: 'Old reason', defaultCancelledBy: null, sortOrder: 5, isActive: true } });
  });
});
