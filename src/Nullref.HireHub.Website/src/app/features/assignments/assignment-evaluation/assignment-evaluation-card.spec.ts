import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { AssignmentEvaluationModel } from '../../../api/models/assignment-evaluation-model';
import { AssignmentEvaluationSourceConstants } from '../../../api/models/assignment-evaluation-source-constants';
import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { DoNotReturnScopeConstants } from '../../../api/models/do-not-return-scope-constants';
import { TicketService } from '../../../api/services/ticket.service';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { makeAssignment } from '../assignment-fixtures';
import { AssignmentEvaluationCardComponent } from './assignment-evaluation-card';

const evaluation = (over: Partial<AssignmentEvaluationModel> = {}): AssignmentEvaluationModel => ({
  id: 'e1',
  assignmentId: 'a1',
  source: AssignmentEvaluationSourceConstants.Staff,
  doNotReturn: false,
  isDoNotReturnActive: false,
  recordedAt: '2026-10-01T10:00:00Z',
  recordedByUserId: 'u1',
  recordedByName: 'Maya Recruiter',
  ...over,
});

describe('AssignmentEvaluationCardComponent (Chunk 67b)', () => {
  let fixture: ComponentFixture<AssignmentEvaluationCardComponent>;
  let get: ReturnType<typeof vi.fn>;
  let put: ReturnType<typeof vi.fn>;
  let clear: ReturnType<typeof vi.fn>;
  let toast: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };
  const el = () => fixture.nativeElement as HTMLElement;
  const q = <T extends HTMLElement = HTMLElement>(id: string) => el().querySelector(`[data-testid="${id}"]`) as T | null;

  function create(opts: { items?: AssignmentEvaluationModel[]; manage?: boolean; canEdit?: boolean; assignment?: Parameters<typeof makeAssignment>[0] } = {}) {
    get = vi.fn(() => of({ ticketId: 't1', assignmentId: 'a1', canManageDoNotReturn: !!opts.manage, items: opts.items ?? [] }));
    put = vi.fn((p: { body: object }) => of(evaluation({ ...(p.body as object), isDoNotReturnActive: (p.body as { doNotReturn: boolean }).doNotReturn } as Partial<AssignmentEvaluationModel>)));
    clear = vi.fn(() => of(evaluation({ doNotReturnClearedAt: '2026-10-20T00:00:00Z', doNotReturnClearedReason: 'Resolved with the unit' })));
    toast = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [AssignmentEvaluationCardComponent],
      providers: [
        { provide: TicketService, useValue: { apiV1TicketsIdAssignmentEvaluationGet: get, apiV1TicketsIdAssignmentEvaluationPut: put, apiV1TicketsIdAssignmentEvaluationEvaluationIdClearDoNotReturnPost: clear } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => !!opts.manage && p === Permission.ManageDoNotReturn } },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(AssignmentEvaluationCardComponent);
    fixture.componentRef.setInput('ticketId', 't1');
    fixture.componentRef.setInput('assignment', makeAssignment({ facility: "St. Mary's", facilityId: 'f1', clientName: 'Mercy Health', ...opts.assignment }));
    fixture.componentRef.setInput('canEdit', opts.canEdit ?? true);
    fixture.detectChanges();
    return fixture.componentInstance;
  }
  const click = (id: string) => {
    const target = q(id)!;
    (target.tagName === 'APP-BUTTON' ? (target.querySelector('button') as HTMLElement) : target).click();
    fixture.detectChanges();
  };
  const submit = () => {
    q('evaluation-form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
  };

  it('asks "How did it go?" with five labelled rating radios and Yes / No / Not asked', () => {
    create();
    expect(q('evaluation-card')?.textContent).toContain('How did it go?');
    const ratings = Array.from(el().querySelectorAll('[data-testid="evaluation-rating"] label')).map((l) => l.textContent?.trim());
    expect(ratings).toEqual(['1 Poor', '2 Fair', '3 Good', '4 Very good', '5 Excellent']);
    expect(q('evaluation-rating')?.tagName).toBe('FIELDSET');
    expect(q('evaluation-rehire')?.querySelector('legend')?.textContent).toBe('Would the facility take them back?');
    expect(Array.from(el().querySelectorAll('[data-testid="evaluation-rehire"] label')).map((l) => l.textContent?.trim())).toEqual(['Yes', 'No', 'Not asked']);
  });

  it('is hidden for a Scheduled assignment and loads nothing', () => {
    create({ assignment: { status: AssignmentStatusConstants.Scheduled } });
    expect(q('evaluation-card')).toBeNull();
    expect(get).not.toHaveBeenCalled();
  });

  it('shows no Do Not Return fieldset without ManageDoNotReturn, and the active one read-only', () => {
    create({ items: [evaluation({ doNotReturn: true, isDoNotReturnActive: true, doNotReturnScope: DoNotReturnScopeConstants.Facility, doNotReturnSetAt: '2026-09-12T00:00:00Z' })] });
    expect(q('evaluation-dnr')).toBeNull();
    expect(q('evaluation-dnr-checkbox')).toBeNull();
    expect(q('evaluation-clear')).toBeNull();
    expect(q('evaluation-dnr-readonly')?.textContent).toContain("Do Not Return at St. Mary's");
  });

  it('saves a rating-only evaluation without a permission, sending the stored Do Not Return unchanged', () => {
    create({ items: [evaluation({ doNotReturn: true, isDoNotReturnActive: true, doNotReturnScope: DoNotReturnScopeConstants.Client })] });
    click('evaluation-rating-4');
    click('evaluation-rehire-yes');
    submit();
    expect(put).toHaveBeenCalledWith({ id: 't1', body: { rating: 4, wouldRehire: true, note: null, doNotReturn: true, doNotReturnScope: DoNotReturnScopeConstants.Client } });
    expect(toast.success).toHaveBeenCalledWith('Evaluation saved.');
  });

  it('needs at least one answer before it asks the server', () => {
    create();
    submit();
    expect(put).not.toHaveBeenCalled();
    expect(q('evaluation-error')?.textContent).toContain('Give a rating');
  });

  it('shows the Do Not Return fieldset with ManageDoNotReturn: checkbox, then scope radios "This facility" / "Every facility of {client}"', () => {
    create({ manage: true });
    expect(q('evaluation-dnr')?.tagName).toBe('FIELDSET');
    expect(q('evaluation-scope')).toBeNull();
    click('evaluation-dnr-checkbox');
    expect(q('evaluation-scope')?.textContent).toContain('This facility');
    expect(q('evaluation-scope')?.textContent).toContain('Every facility of Mercy Health');
    click('evaluation-scope-client');
    click('evaluation-rating-2');
    submit();
    expect(put.mock.calls[0][0].body).toMatchObject({ doNotReturn: true, doNotReturnScope: DoNotReturnScopeConstants.Client, rating: 2 });
  });

  it('explains that a placement without a facility record cannot be marked Do Not Return', () => {
    create({ manage: true, assignment: { facility: null, facilityId: null, clientName: null } });
    expect(q('evaluation-no-facility')).not.toBeNull();
    expect(q('evaluation-dnr-checkbox')).toBeNull();
  });

  it('clears an active Do Not Return only with a reason, through the clear route', () => {
    create({ manage: true, items: [evaluation({ doNotReturn: true, isDoNotReturnActive: true, doNotReturnScope: DoNotReturnScopeConstants.Facility })] });
    expect(q('evaluation-dnr-checkbox')).toBeNull();
    expect(q('evaluation-dnr-active')).not.toBeNull();
    click('evaluation-clear');
    click('evaluation-clear-confirm');
    expect(clear).not.toHaveBeenCalled();
    expect(q('evaluation-clear-error')?.textContent).toContain('3 to 500');
    const reason = q<HTMLTextAreaElement>('evaluation-clear-reason')!;
    reason.value = 'Resolved with the unit';
    reason.dispatchEvent(new Event('input'));
    click('evaluation-clear-confirm');
    expect(clear).toHaveBeenCalledWith({ id: 't1', evaluationId: 'e1', body: { reason: 'Resolved with the unit' } });
    expect(q('evaluation-dnr-active')).toBeNull();
    expect(q('evaluation-dnr-cleared')?.textContent).toContain('Resolved with the unit');
  });

  it('shows the server message when a save is refused (not_started, facility_required, 403, 422)', () => {
    create();
    put.mockReturnValue(throwError(() => ({ status: 422, error: { code: 'facility_required', message: 'The assignment has no facility record.' } })));
    click('evaluation-rating-3');
    submit();
    expect(q('evaluation-error')?.textContent).toContain('The assignment has no facility record.');
    expect(toast.success).not.toHaveBeenCalled();
  });

  it('shows a read-only line, not a form, without EditCandidates', () => {
    create({ canEdit: false, items: [evaluation({ rating: 5, wouldRehire: true })] });
    expect(q('evaluation-form')).toBeNull();
    expect(q('evaluation-readonly')?.textContent).toContain('5 of 5, Excellent');
  });

  it('says it could not load and tries again', () => {
    create();
    get.mockReturnValueOnce(throwError(() => new Error('boom')));
    fixture.componentInstance.load();
    fixture.detectChanges();
    expect(q('evaluation-failed')).not.toBeNull();
    q('evaluation-failed')!.querySelector('button')!.click();
    fixture.detectChanges();
    expect(q('evaluation-failed')).toBeNull();
  });
});
