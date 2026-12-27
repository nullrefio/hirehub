import { TestBed } from '@angular/core/testing';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { ToastService } from '../../../shared/notifications/toast.service';
import { OfferDeclineReasonService } from '../../../shared/services/offer-decline-reason.service';
import { OfferDeclineReasonsComponent } from './offer-decline-reasons';
import { ConfirmService } from '../../../shared/services/confirm.service';

describe('OfferDeclineReasonsComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const r1 = { id: 'r1', name: 'Salary' };
  const r2 = { id: 'r2', name: 'Location' };
  const svc = { list: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<OfferDeclineReasonsComponent>>;

  function create(): OfferDeclineReasonsComponent {
    TestBed.configureTestingModule({
      imports: [OfferDeclineReasonsComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: OfferDeclineReasonService, useValue: svc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(OfferDeclineReasonsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([r1, r2]));
    svc.create.mockReset();
    svc.update.mockReset();
    svc.delete.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads and renders the reasons', () => {
    const c = create();
    expect(c.reasons()).toEqual([r1, r2]);
    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Salary');
  });

  it('renders the empty state when the list is empty or fails to load', () => {
    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.reasons()).toEqual([]);
    expect(fixture.nativeElement.textContent).toContain('No offer decline reasons yet.');
  });

  it('startCreate / startEdit / cancel manage form state', () => {
    const c = create();
    c.startEdit(r1);
    expect(c.editingId()).toBe('r1');
    expect(c.form.getRawValue()).toEqual({ name: 'Salary' });
    expect(c.showForm()).toBe(true);
    c.startCreate();
    expect(c.editingId()).toBeNull();
    expect(c.form.getRawValue()).toEqual({ name: '' });
    c.cancel();
    expect(c.showForm()).toBe(false);
  });

  it('submit is blocked when the name is empty', () => {
    const c = create();
    c.startCreate();
    c.submit();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.form.controls.name.touched).toBe(true);
  });

  it('submit creates a reason', () => {
    const created = { id: 'r3', name: 'Other' };
    svc.create.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    c.form.setValue({ name: 'Other' });
    c.submit();
    expect(svc.create).toHaveBeenCalledWith({ name: 'Other' });
    expect(c.reasons()).toEqual([r1, r2, created]);
    expect(toast.success).toHaveBeenCalledWith('Reason created.');
    expect(c.showForm()).toBe(false);
  });

  it('submit surfaces create errors and keeps the form open', () => {
    svc.create.mockReturnValue(throwError(() => ({ error: { message: 'Duplicate' } })));
    const c = create();
    c.startCreate();
    c.form.setValue({ name: 'Other' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith('Duplicate');
    expect(c.showForm()).toBe(true);
  });

  it('submit updates an existing reason', () => {
    svc.update.mockReturnValue(of({ id: 'r1', name: 'Pay' }));
    const c = create();
    c.startEdit(r1);
    c.form.setValue({ name: 'Pay' });
    c.submit();
    expect(svc.update).toHaveBeenCalledWith('r1', { name: 'Pay' });
    expect(c.reasons()).toEqual([{ id: 'r1', name: 'Pay' }, r2]);
    expect(toast.success).toHaveBeenCalledWith('Reason updated.');
  });

  it('submit uses the fallback message when update fails', () => {
    svc.update.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startEdit(r1);
    c.submit();
    expect(toast.error).toHaveBeenCalledWith("Couldn't update reason. Please try again.");
    expect(c.showForm()).toBe(true);
  });

  it('remove is optimistic and rolls back on failure', async () => {
    svc.delete.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    await c.remove(r1);
    expect(c.reasons()).toEqual([r1, r2]);
    expect(toast.error).toHaveBeenCalledWith(`Couldn't delete "Salary". Please try again.`);
  });

  it('remove drops the row and toasts on success', async () => {
    svc.delete.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(r1);
    expect(c.reasons()).toEqual([r2]);
    expect(toast.success).toHaveBeenCalledWith('Deleted "Salary".');
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    svc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No offer decline reasons yet.');
  });

  describe('double submit', () => {
    it('ignores a second submit while the first save is in flight, then re-enables', () => {
      const pending = new Subject<unknown>();
      svc.create.mockReturnValue(pending);
      const c = create();
      c.startCreate();
      c.form.patchValue({ name: 'Other' });
      c.submit();
      c.submit();
      expect(svc.create).toHaveBeenCalledTimes(1);
      expect(c.saving()).toBe(true);
      fixture.detectChanges();
      const submitBtn = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('form button[type="submit"]');
      expect(submitBtn?.disabled).toBe(true);
      pending.error({ status: 500 });
      expect(c.saving()).toBe(false);
    });
  });
});
