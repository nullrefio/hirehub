import { TestBed } from '@angular/core/testing';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { ToastService } from '../../../shared/notifications/toast.service';
import { OfferLetterTemplateService } from '../../../shared/services/offer-letter-template.service';
import { OfferLetterTemplatesComponent } from './offer-letter-templates';
import { ConfirmService } from '../../../shared/services/confirm.service';

describe('OfferLetterTemplatesComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const t1 = { id: 't1', name: 'One', subject: 'S1', body: 'B1', version: 1 };
  const t2 = { id: 't2', name: 'Two', subject: 'S2', body: 'B2', version: 1 };
  const svc = {
    list: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn(),
  };
  const toast = { success: vi.fn(), error: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<OfferLetterTemplatesComponent>>;

  function create(): OfferLetterTemplatesComponent {
    TestBed.configureTestingModule({
      imports: [OfferLetterTemplatesComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: OfferLetterTemplateService, useValue: svc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(OfferLetterTemplatesComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([t1, t2]));
    svc.create.mockReset();
    svc.update.mockReset();
    svc.delete.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads the list on construction', () => {
    const c = create();
    expect(c.templates()).toEqual([t1, t2]);
    expect(c.showForm()).toBe(false);
  });

  it('falls back to an empty list when loading fails', () => {
    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    expect(create().templates()).toEqual([]);
  });

  it('bodyPreview collapses whitespace and truncates past 80 chars', () => {
    const c = create();
    expect(c.bodyPreview('  a \n\n b\tc ')).toBe('a b c');
    expect(c.bodyPreview('x'.repeat(80))).toBe('x'.repeat(80));
    expect(c.bodyPreview('x'.repeat(81))).toBe('x'.repeat(80) + '…');
  });

  it('startCreate opens a blank form with no editing id', () => {
    const c = create();
    c.startEdit(t1);
    c.startCreate();
    expect(c.showForm()).toBe(true);
    expect(c.editingId()).toBeNull();
    expect(c.form.getRawValue()).toEqual({ name: '', subject: '', body: '' });
  });

  it('startEdit populates the form and cancel resets state', () => {
    const c = create();
    c.startEdit(t1);
    expect(c.editingId()).toBe('t1');
    expect(c.form.getRawValue()).toEqual({ name: 'One', subject: 'S1', body: 'B1' });
    c.cancel();
    expect(c.showForm()).toBe(false);
    expect(c.editingId()).toBeNull();
  });

  it('submit does not call the service when the form is invalid', () => {
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'x', subject: 'y' });
    c.submit();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.form.controls.body.touched).toBe(true);
    expect(c.showForm()).toBe(true);
  });

  it('submit creates, appends, toasts and closes the form', () => {
    const created = { id: 't3', name: 'N', subject: 'S', body: 'B' };
    svc.create.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    c.form.setValue({ name: 'N', subject: 'S', body: 'B' });
    c.submit();
    expect(svc.create).toHaveBeenCalledWith({ name: 'N', subject: 'S', body: 'B' });
    expect(c.templates()).toEqual([t1, t2, created]);
    expect(toast.success).toHaveBeenCalledWith('Template created.');
    expect(c.showForm()).toBe(false);
  });

  it('submit shows the server message and keeps the form open when create fails', () => {
    svc.create.mockReturnValue(throwError(() => ({ error: { message: 'Name taken' } })));
    const c = create();
    c.startCreate();
    c.form.setValue({ name: 'N', subject: 'S', body: 'B' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith('Name taken');
    expect(c.showForm()).toBe(true);
    expect(c.templates()).toEqual([t1, t2]);
  });

  it('submit uses the fallback create message when the error has no body', () => {
    svc.create.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startCreate();
    c.form.setValue({ name: 'N', subject: 'S', body: 'B' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith("Couldn't create template. Please try again.");
  });

  it('submit updates the edited row in place', () => {
    const updated = { ...t1, name: 'Renamed' };
    svc.update.mockReturnValue(of(updated));
    const c = create();
    c.startEdit(t1);
    c.form.patchValue({ name: 'Renamed' });
    c.submit();
    expect(svc.update).toHaveBeenCalledWith('t1', { name: 'Renamed', subject: 'S1', body: 'B1' });
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.templates()).toEqual([updated, t2]);
    expect(toast.success).toHaveBeenCalledWith('Template updated.');
    expect(c.showForm()).toBe(false);
  });

  it('submit shows a fallback and keeps the form open when update fails', () => {
    svc.update.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startEdit(t1);
    c.submit();
    expect(toast.error).toHaveBeenCalledWith("Couldn't update template. Please try again.");
    expect(c.showForm()).toBe(true);
    expect(c.templates()).toEqual([t1, t2]);
  });

  it('remove drops the row optimistically and toasts on success', async () => {
    svc.delete.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(t1);
    expect(svc.delete).toHaveBeenCalledWith('t1');
    expect(c.templates()).toEqual([t2]);
    expect(toast.success).toHaveBeenCalledWith('Deleted "One".');
  });

  it('remove restores the list and toasts when delete fails', async () => {
    svc.delete.mockReturnValue(throwError(() => ({ error: 'In use' })));
    const c = create();
    await c.remove(t1);
    expect(c.templates()).toEqual([t1, t2]);
    expect(toast.error).toHaveBeenCalledWith('In use');
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    svc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No offer letter templates yet.');
  });

  describe('double submit', () => {
    it('ignores a second submit while the first save is in flight, then re-enables', () => {
      const pending = new Subject<unknown>();
      svc.create.mockReturnValue(pending);
      const c = create();
      c.startCreate();
      c.form.patchValue({ name: 'n', subject: 's', body: 'b' });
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

  describe('row actions', () => {
    it('renders Edit and Delete icon buttons on every row; Edit opens the dialog, Delete confirms first', async () => {
      svc.delete.mockReturnValue(of(undefined));
      const c = create();
      const el = fixture.nativeElement as HTMLElement;
      const rows = el.querySelectorAll('tbody tr');
      expect(rows.length).toBe(2);
      rows.forEach((row) => {
        expect(row.querySelector('button.icon-btn[aria-label="Edit"]')).not.toBeNull();
        expect(row.querySelector('button.icon-btn[aria-label="Delete"]')).not.toBeNull();
      });
      rows[0].querySelector<HTMLButtonElement>('button[aria-label="Edit"]')!.click();
      expect(c.showForm()).toBe(true);
      expect(c.editingId()).toBe('t1');
      rows[1].querySelector<HTMLButtonElement>('button[aria-label="Delete"]')!.click();
      await fixture.whenStable();
      expect(confirmSvc.confirmDelete).toHaveBeenCalled();
      expect(svc.delete).toHaveBeenCalledWith('t2');
    });
  });
});
