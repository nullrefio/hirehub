import { TestBed } from '@angular/core/testing';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { ToastService } from '../../../shared/notifications/toast.service';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { OutcomeReasonService } from '../../../shared/services/outcome-reason.service';
import { OutcomeReasonsComponent } from './outcome-reasons';
import { ConfirmService } from '../../../shared/services/confirm.service';

describe('OutcomeReasonsComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const r1 = {
    id: 'r1',
    name: 'Not a fit',
    stageKind: StageKindConstants.Rejected,
    defaultEmailTemplateId: 'e1',
  };
  const r2 = {
    id: 'r2',
    name: 'Took another job',
    stageKind: StageKindConstants.Withdrawn,
    defaultEmailTemplateId: null,
  };
  const reasonSvc = { list: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn() };
  const templateSvc = { list: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<OutcomeReasonsComponent>>;

  function create(): OutcomeReasonsComponent {
    TestBed.configureTestingModule({
      imports: [OutcomeReasonsComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: OutcomeReasonService, useValue: reasonSvc },
        { provide: EmailTemplateService, useValue: templateSvc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(OutcomeReasonsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    reasonSvc.list.mockReset().mockReturnValue(of([r1, r2]));
    reasonSvc.create.mockReset();
    reasonSvc.update.mockReset();
    reasonSvc.delete.mockReset();
    templateSvc.list.mockReset().mockReturnValue(of([{ id: 'e1', name: 'Rejection email' }]));
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads reasons and email templates', () => {
    const c = create();
    expect(c.reasons()).toEqual([r1, r2]);
    expect(c.emailTemplates().length).toBe(1);
    expect(c.stageKinds).toEqual([StageKindConstants.Rejected, StageKindConstants.Withdrawn]);
  });

  it('degrades to empty lists when either load fails', () => {
    reasonSvc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    templateSvc.list.mockReturnValue(throwError(() => ({ status: 403 })));
    const c = create();
    expect(c.reasons()).toEqual([]);
    expect(c.emailTemplates()).toEqual([]);
  });

  it('templateName resolves a name or falls back to an em dash', () => {
    const c = create();
    expect(c.templateName('e1')).toBe('Rejection email');
    expect(c.templateName('missing')).toBe('—');
    expect(c.templateName(null)).toBe('—');
    expect(c.templateName(undefined)).toBe('—');
  });

  it('startCreate defaults stageKind to Rejected', () => {
    const c = create();
    c.startCreate();
    expect(c.form.getRawValue()).toEqual({
      name: '',
      stageKind: StageKindConstants.Rejected,
      defaultEmailTemplateId: '',
    });
    expect(c.editingId()).toBeNull();
  });

  it('startEdit maps a null template id to an empty string', () => {
    const c = create();
    c.startEdit(r2);
    expect(c.editingId()).toBe('r2');
    expect(c.form.getRawValue()).toEqual({
      name: 'Took another job',
      stageKind: StageKindConstants.Withdrawn,
      defaultEmailTemplateId: '',
    });
  });

  it('submit is blocked when name is empty', () => {
    const c = create();
    c.startCreate();
    c.submit();
    expect(reasonSvc.create).not.toHaveBeenCalled();
    expect(c.form.controls.name.touched).toBe(true);
  });

  it('submit creates, sending a null template id when none is chosen', () => {
    const created = { ...r2, id: 'r3' };
    reasonSvc.create.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'New', stageKind: StageKindConstants.Withdrawn });
    c.submit();
    expect(reasonSvc.create).toHaveBeenCalledWith({
      name: 'New',
      stageKind: StageKindConstants.Withdrawn,
      defaultEmailTemplateId: null,
    });
    expect(c.reasons()).toEqual([r1, r2, created]);
    expect(toast.success).toHaveBeenCalledWith('Reason created.');
    expect(c.showForm()).toBe(false);
  });

  it('submit sends the chosen template id', () => {
    reasonSvc.create.mockReturnValue(of(r1));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'New', defaultEmailTemplateId: 'e1' });
    c.submit();
    expect(reasonSvc.create).toHaveBeenCalledWith(
      expect.objectContaining({ defaultEmailTemplateId: 'e1' }),
    );
  });

  it('submit surfaces create errors and keeps the form open', () => {
    reasonSvc.create.mockReturnValue(throwError(() => ({ error: { message: 'Nope' } })));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'New' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith('Nope');
    expect(c.showForm()).toBe(true);
  });

  it('submit updates the edited reason in place', () => {
    const updated = { ...r1, name: 'Renamed' };
    reasonSvc.update.mockReturnValue(of(updated));
    const c = create();
    c.startEdit(r1);
    c.form.patchValue({ name: 'Renamed' });
    c.submit();
    expect(reasonSvc.update).toHaveBeenCalledWith('r1', {
      name: 'Renamed',
      stageKind: StageKindConstants.Rejected,
      defaultEmailTemplateId: 'e1',
    });
    expect(c.reasons()).toEqual([updated, r2]);
    expect(toast.success).toHaveBeenCalledWith('Reason updated.');
  });

  it('submit uses the fallback message when update fails', () => {
    reasonSvc.update.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startEdit(r1);
    c.submit();
    expect(toast.error).toHaveBeenCalledWith("Couldn't update reason. Please try again.");
  });

  it('remove is optimistic, and rolls back on failure', async () => {
    reasonSvc.delete.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(r1);
    expect(c.reasons()).toEqual([r2]);
    expect(toast.success).toHaveBeenCalledWith('Deleted "Not a fit".');

    reasonSvc.delete.mockReturnValue(throwError(() => ({ status: 500 })));
    await c.remove(r2);
    expect(c.reasons()).toEqual([r2]);
    expect(toast.error).toHaveBeenCalledWith(`Couldn't delete "Took another job". Please try again.`);
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    reasonSvc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No outcome reasons yet.');
  });

  describe('double submit', () => {
    it('ignores a second submit while the first save is in flight, then re-enables', () => {
      const pending = new Subject<unknown>();
      reasonSvc.create.mockReturnValue(pending);
      const c = create();
      c.startCreate();
      c.form.patchValue({ name: 'New' });
      c.submit();
      c.submit();
      expect(reasonSvc.create).toHaveBeenCalledTimes(1);
      expect(c.saving()).toBe(true);
      fixture.detectChanges();
      const submitBtn = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('form button[type="submit"]');
      expect(submitBtn?.disabled).toBe(true);
      pending.error({ status: 500 });
      expect(c.saving()).toBe(false);
    });
  });
});
