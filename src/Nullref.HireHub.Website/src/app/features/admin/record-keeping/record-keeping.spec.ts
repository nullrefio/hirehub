import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { LegalHoldScopeConstants } from '../../../api/models/legal-hold-scope-constants';
import { RecordClassConstants } from '../../../api/models/record-class-constants';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { LegalHold, RetentionPolicy } from '../../../shared/models/record-keeping';
import { ToastService } from '../../../shared/notifications/toast.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { RecordKeepingService } from '../../../shared/services/record-keeping.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { RecordKeepingComponent } from './record-keeping';

describe('RecordKeepingComponent (admin)', () => {
  const RC = RecordClassConstants.TicketApplicationRecord;
  const policy = (id: string, validFrom: string) => ({ id, validFrom }) as unknown as RetentionPolicy;
  const open: LegalHold = {
    id: 'h1',
    scope: LegalHoldScopeConstants.Ticket,
    scopeId: 't1',
    matterRef: 'M-1',
    openedAt: '2026-01-01T00:00:00Z',
    openedByUserId: 'u1',
    closedAt: null,
  };
  const closed: LegalHold = { ...open, id: 'h2', closedAt: '2026-02-01T00:00:00Z', closedByUserId: 'u1' };

  const svc = {
    getCurrentRetentionPolicy: vi.fn(),
    getRetentionPolicyHistory: vi.fn(),
    listHolds: vi.fn(),
    setRetentionPolicy: vi.fn(),
    openHold: vi.fn(),
    closeHold: vi.fn(),
  };
  const toast = { success: vi.fn(), error: vi.fn() };
  const lookup = { ensureLoaded: vi.fn(), userName: vi.fn() };
  const auth = { hasPermission: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<RecordKeepingComponent>>;

  function create(): RecordKeepingComponent {
    TestBed.configureTestingModule({
      imports: [RecordKeepingComponent],
      providers: [
        { provide: RecordKeepingService, useValue: svc },
        { provide: ToastService, useValue: toast },
        { provide: TicketLookupService, useValue: lookup },
        { provide: AuthService, useValue: auth },
        // The page's "?" hints read HelpPreferencesService, which needs a real AuthService.currentUser.
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    fixture = TestBed.createComponent(RecordKeepingComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.getCurrentRetentionPolicy.mockReset().mockReturnValue(of(policy('p1', '2026-01-01')));
    svc.getRetentionPolicyHistory
      .mockReset()
      .mockReturnValue(of([policy('old', '2025-01-01'), policy('new', '2026-06-01')]));
    svc.listHolds.mockReset().mockReturnValue(of([closed, open]));
    svc.setRetentionPolicy.mockReset();
    svc.openHold.mockReset();
    svc.closeHold.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
    lookup.ensureLoaded.mockReset().mockReturnValue(of(undefined));
    lookup.userName.mockReset().mockReturnValue(undefined);
    auth.hasPermission.mockReset().mockReturnValue(true);
  });

  it('loads the current policy, history and holds for TicketApplicationRecord', () => {
    const c = create();
    expect(svc.getCurrentRetentionPolicy).toHaveBeenCalledWith(RC);
    expect(svc.getRetentionPolicyHistory).toHaveBeenCalledWith(RC);
    expect(svc.listHolds).toHaveBeenCalledWith();
    expect(c.currentPolicy()?.id).toBe('p1');
    expect(c.policyLoading()).toBe(false);
    expect(c.historyLoading()).toBe(false);
    expect(c.holdsLoading()).toBe(false);
    expect(lookup.ensureLoaded).toHaveBeenCalled();
  });

  it('sortedPolicyHistory is newest-first and sortedHolds lists open holds first', () => {
    const c = create();
    expect(c.sortedPolicyHistory().map((p) => p.id)).toEqual(['new', 'old']);
    expect(c.sortedHolds().map((h) => h.id)).toEqual(['h1', 'h2']);
  });

  it('each load failure sets only its own error flag', () => {
    svc.getCurrentRetentionPolicy.mockReturnValue(throwError(() => ({ status: 500 })));
    svc.getRetentionPolicyHistory.mockReturnValue(throwError(() => ({ status: 500 })));
    svc.listHolds.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.policyLoadError()).toBe(true);
    expect(c.historyLoadError()).toBe(true);
    expect(c.holdsLoadError()).toBe(true);
    expect(c.currentPolicy()).toBeNull();
    expect(c.policyHistory()).toEqual([]);
    expect(c.holds()).toEqual([]);
  });

  it('a null current policy (none set) is not an error', () => {
    svc.getCurrentRetentionPolicy.mockReturnValue(of(null));
    const c = create();
    expect(c.currentPolicy()).toBeNull();
    expect(c.policyLoadError()).toBe(false);
  });

  it('policyForm validates duration >= 1 and a basis', () => {
    const c = create();
    c.policyForm.setValue({ durationDays: 0, basis: 'law', jurisdiction: '' });
    c.submitPolicy();
    c.policyForm.setValue({ durationDays: 30, basis: '', jurisdiction: '' });
    c.submitPolicy();
    expect(svc.setRetentionPolicy).not.toHaveBeenCalled();
    expect(c.policyForm.touched).toBe(true);
  });

  it('submitPolicy sends null for a blank jurisdiction, resets, and reloads', () => {
    svc.setRetentionPolicy.mockReturnValue(of(policy('p2', '2026-07-01')));
    const c = create();
    c.policyForm.setValue({ durationDays: 90, basis: 'GDPR', jurisdiction: '' });
    svc.getCurrentRetentionPolicy.mockClear();
    svc.getRetentionPolicyHistory.mockClear();
    c.submitPolicy();
    expect(svc.setRetentionPolicy).toHaveBeenCalledWith({
      recordClass: RC,
      durationDays: 90,
      basis: 'GDPR',
      jurisdiction: null,
    });
    expect(toast.success).toHaveBeenCalledWith('Retention policy replaced.');
    expect(c.policyForm.getRawValue()).toEqual({ durationDays: 365, basis: '', jurisdiction: '' });
    expect(svc.getCurrentRetentionPolicy).toHaveBeenCalledTimes(1);
    expect(svc.getRetentionPolicyHistory).toHaveBeenCalledTimes(1);
  });

  it('submitPolicy passes a jurisdiction through and surfaces server errors', () => {
    svc.setRetentionPolicy.mockReturnValue(throwError(() => ({ error: { message: 'Too short' } })));
    const c = create();
    c.policyForm.setValue({ durationDays: 1, basis: 'x', jurisdiction: 'EU' });
    c.submitPolicy();
    expect(svc.setRetentionPolicy).toHaveBeenCalledWith(expect.objectContaining({ jurisdiction: 'EU' }));
    expect(toast.error).toHaveBeenCalledWith('Too short');
  });

  it('submitPolicy falls back to a generic message', () => {
    svc.setRetentionPolicy.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.policyForm.patchValue({ basis: 'x' });
    c.submitPolicy();
    expect(toast.error).toHaveBeenCalledWith("Couldn't set the retention policy. Please try again.");
  });

  it('toggleHoldForm opens a blank form and closes it again', () => {
    const c = create();
    c.holdForm.patchValue({ scopeId: 'stale' });
    c.toggleHoldForm();
    expect(c.showHoldForm()).toBe(true);
    expect(c.holdForm.getRawValue()).toEqual({
      scope: LegalHoldScopeConstants.Ticket,
      scopeId: '',
      matterRef: '',
    });
    c.toggleHoldForm();
    expect(c.showHoldForm()).toBe(false);
  });

  it('scopeIdLabel follows the selected scope', () => {
    const c = create();
    expect(c.scopeIdLabel()).toBe('Ticket ID');
    c.holdForm.patchValue({ scope: LegalHoldScopeConstants.Job });
    expect(c.scopeIdLabel()).toBe('Job ID');
  });

  it('submitHold is blocked without scopeId and matterRef', () => {
    const c = create();
    c.toggleHoldForm();
    c.submitHold();
    expect(svc.openHold).not.toHaveBeenCalled();
    expect(c.holdForm.touched).toBe(true);
  });

  it('submitHold opens the hold, closes the form and reloads holds', () => {
    svc.openHold.mockReturnValue(of(open));
    const c = create();
    c.toggleHoldForm();
    c.holdForm.setValue({ scope: LegalHoldScopeConstants.Job, scopeId: 'j1', matterRef: 'M-9' });
    svc.listHolds.mockClear();
    c.submitHold();
    expect(svc.openHold).toHaveBeenCalledWith({
      scope: LegalHoldScopeConstants.Job,
      scopeId: 'j1',
      matterRef: 'M-9',
    });
    expect(toast.success).toHaveBeenCalledWith('Legal hold opened.');
    expect(c.showHoldForm()).toBe(false);
    expect(svc.listHolds).toHaveBeenCalledTimes(1);
  });

  it('submitHold error keeps the form open', () => {
    svc.openHold.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.toggleHoldForm();
    c.holdForm.patchValue({ scopeId: 'a', matterRef: 'b' });
    c.submitHold();
    expect(toast.error).toHaveBeenCalledWith("Couldn't open the legal hold. Please try again.");
    expect(c.showHoldForm()).toBe(true);
  });

  it('closeHold closes then reloads; failure toasts without reloading', () => {
    svc.closeHold.mockReturnValue(of(closed));
    const c = create();
    svc.listHolds.mockClear();
    c.closeHold(open);
    expect(svc.closeHold).toHaveBeenCalledWith('h1');
    expect(toast.success).toHaveBeenCalledWith('Legal hold closed.');
    expect(svc.listHolds).toHaveBeenCalledTimes(1);

    svc.closeHold.mockReturnValue(throwError(() => ({ status: 409 })));
    c.closeHold(open);
    expect(toast.error).toHaveBeenCalledWith("Couldn't close the legal hold. Please try again.");
    expect(svc.listHolds).toHaveBeenCalledTimes(1);
  });

  it('userDisplayName handles empty ids, resolved names and unknown ids', () => {
    const c = create();
    lookup.userName.mockImplementation((id: string) => (id === 'u1' ? 'Ann' : undefined));
    expect(c.userDisplayName(null)).toBe('—');
    expect(c.userDisplayName(undefined)).toBe('—');
    expect(c.userDisplayName('u1')).toBe('Ann');
    expect(c.userDisplayName('u2')).toBe('u2');
  });

  it('hides write affordances without ManageRecordRetention', () => {
    auth.hasPermission.mockReturnValue(false);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(auth.hasPermission).toHaveBeenCalledWith(Permission.ManageRecordRetention);
    expect(el.querySelector('form')).toBeNull();
    expect(el.textContent).not.toContain('Open a new hold');
    expect(el.textContent).not.toContain('Replace current policy');
  });

  it('shows write affordances with ManageRecordRetention', () => {
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.textContent).toContain('Open a new hold');
    expect(el.textContent).toContain('Replace current policy');
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    svc.getCurrentRetentionPolicy.mockReturnValue(NEVER);
    svc.getRetentionPolicyHistory.mockReturnValue(NEVER);
    svc.listHolds.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No legal holds have been opened.');
  });
});
