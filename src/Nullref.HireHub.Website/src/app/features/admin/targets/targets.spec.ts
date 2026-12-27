import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { RecruiterTargetMetricConstants as M } from '../../../api/models/recruiter-target-metric-constants';
import { RecruiterTargetModel } from '../../../api/models/recruiter-target-model';
import { RecruiterTargetStatusConstants as S } from '../../../api/models/recruiter-target-status-constants';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { UserService } from '../users/user.service';
import { TargetsComponent } from './targets';
import { TargetsService } from './targets.service';

const team: RecruiterTargetModel = { id: 't1', userId: null, userName: null, metric: M.Submittals, perWeek: 10, effectiveFrom: '2026-08-03', status: S.InForce };
const old: RecruiterTargetModel = { id: 't0', userId: null, userName: null, metric: M.Submittals, perWeek: 8, effectiveFrom: '2026-01-05', status: S.Replaced };
const mara: RecruiterTargetModel = { id: 't2', userId: 'u1', userName: 'Mara Ellison', metric: M.Submittals, perWeek: 14, effectiveFrom: '2026-09-07', status: S.InForce };

describe('TargetsComponent (Chunk 62b)', () => {
  const targets = { list: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn() };
  const users = { list: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  const confirm = { confirmDelete: vi.fn() };
  const auth = { hasPermission: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<TargetsComponent>>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  function create(): TargetsComponent {
    TestBed.configureTestingModule({
      imports: [TargetsComponent],
      providers: [
        { provide: TargetsService, useValue: targets },
        { provide: UserService, useValue: users },
        { provide: AuthService, useValue: auth },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: ToastService, useValue: toast },
        { provide: ConfirmService, useValue: confirm },
      ],
    });
    fixture = TestBed.createComponent(TargetsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    targets.list.mockReset().mockReturnValue(of([team, old, mara]));
    targets.create.mockReset().mockReturnValue(of(team));
    targets.update.mockReset().mockReturnValue(of(team));
    targets.delete.mockReset().mockReturnValue(of(undefined));
    users.list.mockReset().mockReturnValue(of([
      { userId: 'u1', email: 'm@x.test', firstName: 'Mara', lastName: 'Ellison', isActive: true, roleList: [] },
      { userId: 'u2', email: 'g@x.test', firstName: 'Gone', lastName: 'Away', isActive: false, roleList: [] },
    ]));
    toast.success.mockReset();
    toast.error.mockReset();
    confirm.confirmDelete.mockReset().mockResolvedValue(true);
    auth.hasPermission.mockReset().mockReturnValue(false);
  });

  it('lists every row with the person, the number, the target in words and the status in words', () => {
    create();
    const rows = el().querySelectorAll('[data-testid="targets-table"] tbody tr');
    expect(rows).toHaveLength(3);
    expect(q('target-row-t1')?.textContent).toContain('Team default');
    expect(q('target-row-t1')?.textContent).toContain('10 a week');
    expect(q('target-row-t1')?.textContent).toContain('3 Aug 2026');
    expect(q('target-row-t1')?.textContent).toContain('In force');
    expect(q('target-row-t0')?.textContent).toContain('Replaced');
    expect(q('target-row-t2')?.textContent).toContain('Mara Ellison');
  });

  it('says what the page is for when there are no targets', () => {
    targets.list.mockReturnValue(of([]));
    create();
    expect(q('targets-empty')?.textContent).toContain('No targets yet');
  });

  it('explains a refusal in words when the caller lacks Manage Users', () => {
    targets.list.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 403 })));
    create();
    expect(q('targets-error')?.textContent).toContain('Manage Users');
  });

  it('does not offer Spread without View Rates, and does with it', () => {
    const without = create();
    expect(without.choices.map((c) => c.value)).not.toContain(M.Spread);
    TestBed.resetTestingModule();
    auth.hasPermission.mockReturnValue(true);
    const withRates = create();
    expect(withRates.choices.map((c) => c.value)).toContain(M.Spread);
    expect(el().textContent).toContain('only shown to people who can view rates');
  });

  it('adds a team default from the form, starting on this week\'s Monday, and reloads', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    expect(q('target-form')).not.toBeNull();
    expect(c.formFrom()).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    c.formPerWeek.set(12);
    c.submit();

    expect(targets.create).toHaveBeenCalledWith({ userId: null, metric: M.Submittals, perWeek: 12, effectiveFrom: c.formFrom() });
    expect(toast.success).toHaveBeenCalledWith('Target added.');
    expect(targets.list).toHaveBeenCalledTimes(2);
    expect(c.showForm()).toBe(false);
  });

  it('adds a personal target for the chosen person', () => {
    const c = create();
    c.startCreate();
    c.formWho.set('u1');
    c.formMetric.set(M.Interviews);
    c.formPerWeek.set(6);
    c.formFrom.set('2026-10-12');
    c.submit();

    expect(targets.create).toHaveBeenCalledWith({ userId: 'u1', metric: M.Interviews, perWeek: 6, effectiveFrom: '2026-10-12' });
  });

  it('lists only active people in the Who choices', () => {
    const c = create();
    expect(c.activePeople().map((p) => p.userId)).toEqual(['u1']);
  });

  it('shows the form problem in words and does not call the server for a bad amount', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    c.submit();
    fixture.detectChanges();

    expect(targets.create).not.toHaveBeenCalled();
    expect(q('target-form-error')?.textContent).toContain('Enter the weekly target');
  });

  it('shows the server refusal (a duplicate) inside the form, keeping it open', () => {
    targets.create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { detail: 'There is already a target for that person, metric and date. Edit it instead.' } })));
    const c = create();
    c.startCreate();
    c.formPerWeek.set(10);
    c.submit();
    fixture.detectChanges();

    expect(c.showForm()).toBe(true);
    expect(c.formError()).toBeTruthy();
    expect(q('target-form-error')).not.toBeNull();
  });

  it('edits the amount and date of a row, but not its person or number', () => {
    const c = create();
    c.startEdit(mara);
    fixture.detectChanges();
    expect((q('target-who') as HTMLSelectElement).disabled).toBe(true);
    expect((q('target-metric') as HTMLSelectElement).disabled).toBe(true);
    c.formPerWeek.set(15);
    c.submit();

    expect(targets.update).toHaveBeenCalledWith('t2', { perWeek: 15, effectiveFrom: '2026-09-07' });
    expect(toast.success).toHaveBeenCalledWith('Target updated.');
  });

  it('removes a row after confirming, and does nothing when declined', async () => {
    const c = create();
    await c.remove(old);
    expect(confirm.confirmDelete).toHaveBeenCalledWith('submittals target for Team default from 5 Jan 2026');
    expect(targets.delete).toHaveBeenCalledWith('t0');
    expect(toast.success).toHaveBeenCalledWith('Target removed.');

    targets.delete.mockClear();
    confirm.confirmDelete.mockResolvedValue(false);
    await c.remove(old);
    expect(targets.delete).not.toHaveBeenCalled();
  });
});
