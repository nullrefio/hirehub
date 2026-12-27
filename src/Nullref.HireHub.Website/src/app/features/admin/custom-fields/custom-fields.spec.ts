import { TestBed } from '@angular/core/testing';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { CustomField } from '../../../shared/models/custom-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CustomFieldService } from './custom-field.service';
import { CustomFieldsComponent } from './custom-fields';
import { ConfirmService } from '../../../shared/services/confirm.service';

describe('CustomFieldsComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const f1: CustomField = { id: 'f1', name: 'Salary', type: 'Numeric', isRequired: true, displayOrder: 0 };
  const f2: CustomField = { id: 'f2', name: 'Notes', type: 'Text', isRequired: false, displayOrder: 1 };
  const svc = { list: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn(), info: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<CustomFieldsComponent>>;

  function create(): CustomFieldsComponent {
    TestBed.configureTestingModule({
      imports: [CustomFieldsComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: CustomFieldService, useValue: svc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(CustomFieldsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([f1, f2]));
    svc.create.mockReset();
    svc.update.mockReset();
    svc.delete.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
    toast.info.mockReset();
  });

  afterEach(() => vi.useRealTimers());

  it('loads fields, and falls back to empty on failure', () => {
    expect(create().fields()).toEqual([f1, f2]);
    TestBed.resetTestingModule();
    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    expect(create().fields()).toEqual([]);
  });

  it('previewValueFor returns a sample per type', () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-03-04T05:06:07'));
    const c = create();
    expect(c.previewValueFor('Text')).toBe('Sample text');
    expect(c.previewValueFor('Multiline')).toBe('Sample multi-\nline text');
    expect(c.previewValueFor('Numeric')).toBe('42');
    expect(c.previewValueFor('Date')).toBe(new Date().toLocaleDateString());
    expect(c.previewValueFor('DateTime')).toBe(new Date().toLocaleString());
  });

  it('formPreviewValue follows the selected type', () => {
    const c = create();
    c.form.patchValue({ type: 'Numeric' });
    expect(c.formPreviewValue).toBe('42');
  });

  it('startCreate seeds displayOrder with the current field count', () => {
    const c = create();
    c.startCreate();
    expect(c.form.getRawValue()).toEqual({
      name: '',
      type: 'Text',
      isRequired: false,
      displayOrder: 2,
      ghostText: '',
    });
    expect(c.showForm()).toBe(true);
    expect(c.editingId()).toBeNull();
  });

  it('startEdit populates the form; cancel closes it', () => {
    const c = create();
    c.startEdit(f1);
    expect(c.editingId()).toBe('f1');
    expect(c.form.getRawValue()).toEqual({
      name: 'Salary',
      type: 'Numeric',
      isRequired: true,
      displayOrder: 0,
      ghostText: '',
    });
    c.cancel();
    expect(c.showForm()).toBe(false);
    expect(c.editingId()).toBeNull();
  });

  it('submit is blocked while the name is empty', () => {
    const c = create();
    c.startCreate();
    c.submit();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.form.controls.name.touched).toBe(true);
  });

  it('submit creates a field and appends it', () => {
    const created: CustomField = { id: 'f3', name: 'Ref', type: 'Text', isRequired: false, displayOrder: 2 };
    svc.create.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Ref' });
    c.submit();
    expect(svc.create).toHaveBeenCalledWith({
      name: 'Ref',
      type: 'Text',
      isRequired: false,
      displayOrder: 2,
      ghostText: null,
    });
    expect(c.fields()).toEqual([f1, f2, created]);
    expect(toast.success).toHaveBeenCalledWith('Field created.');
    expect(c.showForm()).toBe(false);
  });

  it('submit surfaces the server message when create fails, without adding a row', () => {
    svc.create.mockReturnValue(throwError(() => ({ error: { message: 'Name already exists' } })));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Dup' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith('Name already exists');
    expect(c.fields()).toEqual([f1, f2]);
    expect(c.showForm()).toBe(true);
    expect(toast.info).not.toHaveBeenCalled();
    expect(toast.success).not.toHaveBeenCalled();
  });

  it('submit falls back to a generic message when create fails without one', () => {
    svc.create.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Ref' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith("Couldn't create field. Please try again.");
    expect(c.fields()).toEqual([f1, f2]);
    expect(c.showForm()).toBe(true);
    expect(toast.info).not.toHaveBeenCalled();
  });

  it('submit updates by id and replaces the row', () => {
    const updated = { ...f2, name: 'Renamed' };
    svc.update.mockReturnValue(of(updated));
    const c = create();
    c.startEdit(f2);
    c.form.patchValue({ name: 'Renamed' });
    c.submit();
    expect(svc.update).toHaveBeenCalledWith({ ...updated, ghostText: null });
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.fields()).toEqual([f1, updated]);
    expect(toast.success).toHaveBeenCalledWith('Field updated.');
  });

  it('submit toasts an error and keeps the form open when update fails', () => {
    svc.update.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startEdit(f1);
    c.submit();
    expect(toast.error).toHaveBeenCalledWith("Couldn't update field. Please try again.");
    expect(c.showForm()).toBe(true);
    expect(c.fields()).toEqual([f1, f2]);
  });

  it('submit surfaces the server message when update fails', () => {
    svc.update.mockReturnValue(throwError(() => ({ error: { message: 'Name already exists' } })));
    const c = create();
    c.startEdit(f1);
    c.submit();
    expect(toast.error).toHaveBeenCalledWith('Name already exists');
    expect(c.showForm()).toBe(true);
    expect(c.fields()).toEqual([f1, f2]);
  });

  it('remove surfaces the server message and still restores the list when delete fails', async () => {
    svc.delete.mockReturnValue(throwError(() => ({ error: { message: 'Field is in use' } })));
    const c = create();
    await c.remove(f1);
    expect(toast.error).toHaveBeenCalledWith('Field is in use');
    expect(c.fields()).toEqual([f1, f2]);
    expect(toast.success).not.toHaveBeenCalled();
  });

  it('remove is optimistic and restores the list when delete fails', async () => {
    svc.delete.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(f1);
    expect(svc.delete).toHaveBeenCalledWith('f1');
    expect(c.fields()).toEqual([f2]);
    expect(toast.success).toHaveBeenCalledWith('Deleted "Salary".');

    svc.delete.mockReturnValue(throwError(() => ({ status: 500 })));
    await c.remove(f2);
    expect(c.fields()).toEqual([f2]);
    expect(toast.error).toHaveBeenCalledWith(`Couldn't delete "Notes". Please try again.`);
  });

  it('remove asks for confirmation and does nothing when the user cancels', async () => {
    confirmSvc.confirmDelete.mockResolvedValueOnce(false);
    const c = create();
    await c.remove(f1);
    expect(confirmSvc.confirmDelete).toHaveBeenCalledWith('field "Salary"');
    expect(svc.delete).not.toHaveBeenCalled();
    expect(c.fields()).toEqual([f1, f2]);
  });

  it('the row delete button opens the confirm before deleting, and has an accessible name', async () => {
    let answer!: (v: boolean) => void;
    confirmSvc.confirmDelete.mockReturnValueOnce(new Promise<boolean>((r) => (answer = r)));
    svc.delete.mockReturnValue(of(undefined));
    create();
    const btn = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button[aria-label="Delete"]')!;
    expect(btn.title).toBe('Delete');
    btn.click();
    expect(svc.delete).not.toHaveBeenCalled();
    answer(true);
    await fixture.whenStable();
    expect(svc.delete).toHaveBeenCalledWith('f1');
  });

  describe('ghost text', () => {
    const qs = <T extends Element>(sel: string) => (fixture.nativeElement as HTMLElement).querySelector<T>(sel);

    it('startEdit loads the existing ghost text and the list shows it', () => {
      svc.list.mockReturnValue(of([{ ...f2, ghostText: 'e.g. 2 weeks' }, f1]));
      const c = create();
      expect((fixture.nativeElement as HTMLElement).textContent).toContain('e.g. 2 weeks');
      c.startEdit(c.fields()[0]);
      expect(c.form.getRawValue().ghostText).toBe('e.g. 2 weeks');
    });

    it('create sends the trimmed ghost text, and blank as null', () => {
      svc.create.mockReturnValue(of({ ...f2, id: 'f3' }));
      const c = create();
      c.startCreate();
      c.form.patchValue({ name: 'Ref', ghostText: '  e.g. 2 weeks  ' });
      c.submit();
      expect(svc.create).toHaveBeenCalledWith(expect.objectContaining({ ghostText: 'e.g. 2 weeks' }));
      c.startCreate();
      c.form.patchValue({ name: 'Ref2', ghostText: '   ' });
      c.submit();
      expect(svc.create).toHaveBeenLastCalledWith(expect.objectContaining({ ghostText: null }));
    });

    it('update sends the ghost text and keeps the field confidential flag', () => {
      const confidential: CustomField = { ...f2, isConfidential: true, ghostText: 'old' };
      svc.list.mockReturnValue(of([f1, confidential]));
      svc.update.mockReturnValue(of(confidential));
      const c = create();
      c.startEdit(confidential);
      c.form.patchValue({ ghostText: 'new hint' });
      c.submit();
      expect(svc.update).toHaveBeenCalledWith(
        expect.objectContaining({ id: 'f2', ghostText: 'new hint', isConfidential: true }),
      );
    });

    it('is not sent for types without a placeholder (Date)', () => {
      svc.create.mockReturnValue(of({ ...f2, id: 'f3' }));
      const c = create();
      c.startCreate();
      c.form.patchValue({ name: 'Start', type: 'Date', ghostText: 'leftover' });
      c.submit();
      expect(svc.create).toHaveBeenCalledWith(expect.objectContaining({ type: 'Date', ghostText: null }));
    });

    it('the editor shows a Ghost text input with help text only for text-like types', () => {
      const c = create();
      c.startCreate();
      fixture.detectChanges();
      expect((fixture.nativeElement as HTMLElement).textContent).toContain('Ghost text');
      expect((fixture.nativeElement as HTMLElement).textContent).toContain('Shown greyed out in the empty field');
      expect(qs('input[formcontrolname="ghostText"]')).not.toBeNull();
      c.form.patchValue({ type: 'Date' });
      fixture.detectChanges();
      expect(qs('input[formcontrolname="ghostText"]')).toBeNull();
    });

    it('the live preview is the real control for the type with the ghost text as its placeholder', () => {
      const c = create();
      c.startCreate();
      c.form.patchValue({ type: 'Numeric', ghostText: ' Annual amount ' });
      fixture.detectChanges();
      const input = qs<HTMLInputElement>('.custom-fields-page__preview-box input')!;
      expect(input.type).toBe('number');
      expect(input.getAttribute('placeholder')).toBe('Annual amount');
      expect(input.value).toBe('');

      c.form.patchValue({ type: 'Multiline' });
      fixture.detectChanges();
      const area = qs<HTMLTextAreaElement>('.custom-fields-page__preview-box textarea')!;
      expect(area.getAttribute('placeholder')).toBe('Annual amount');

      // Clear it the way a user would (input event), which also marks the view for check.
      const ghostInput = qs<HTMLInputElement>('input[formcontrolname="ghostText"]')!;
      ghostInput.value = '';
      ghostInput.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      expect(qs<HTMLTextAreaElement>('.custom-fields-page__preview-box textarea')!.getAttribute('placeholder')).toBeNull();
    });

    it('the preview falls back to the sample value without ghost text, and for date types', () => {
      const c = create();
      c.startCreate();
      fixture.detectChanges();
      expect(qs<HTMLInputElement>('.custom-fields-page__preview-box input')!.value).toBe('Sample text');
      c.form.patchValue({ type: 'Date', ghostText: 'ignored' });
      fixture.detectChanges();
      const input = qs<HTMLInputElement>('.custom-fields-page__preview-box input')!;
      expect(input.type).toBe('date');
      expect(input.getAttribute('placeholder')).toBeNull();
      expect(input.value).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    });
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    svc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No custom fields yet.');
  });

  describe('double submit', () => {
    it('ignores a second submit while the first save is in flight, then re-enables', () => {
      const pending = new Subject<unknown>();
      svc.create.mockReturnValue(pending);
      const c = create();
      c.startCreate();
      c.form.patchValue({ name: 'Ref' });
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
