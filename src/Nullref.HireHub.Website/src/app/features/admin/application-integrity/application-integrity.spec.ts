import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { SpamBlocklistEntryTypeConstants as T } from '../../../api/models/spam-blocklist-entry-type-constants';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { SpamBlocklistEntry } from '../../../shared/models/spam-blocklist';
import { ToastService } from '../../../shared/notifications/toast.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ApplicationIntegrityService } from '../../../shared/services/application-integrity.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { ApplicationIntegrityComponent } from './application-integrity';
import { ConfirmService } from '../../../shared/services/confirm.service';

describe('ApplicationIntegrityComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const e1: SpamBlocklistEntry = { id: 'e1', type: T.Email, value: 'a@spam.io', addedByUserId: 'u1' };
  const e2: SpamBlocklistEntry = { id: 'e2', type: T.EmailDomain, value: 'spam.io', addedByUserId: 'u2' };
  const svc = { list: vi.fn(), add: vi.fn(), remove: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  const lookup = { ensureLoaded: vi.fn(), userName: vi.fn() };
  const auth = { hasPermission: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<ApplicationIntegrityComponent>>;

  function create(): ApplicationIntegrityComponent {
    TestBed.configureTestingModule({
      imports: [ApplicationIntegrityComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: ApplicationIntegrityService, useValue: svc },
        { provide: ToastService, useValue: toast },
        { provide: TicketLookupService, useValue: lookup },
        { provide: AuthService, useValue: auth },
        // The page's "?" hints read HelpPreferencesService, which needs a real AuthService.currentUser.
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    fixture = TestBed.createComponent(ApplicationIntegrityComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([e1, e2]));
    svc.add.mockReset();
    svc.remove.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
    lookup.ensureLoaded.mockReset().mockReturnValue(of(undefined));
    lookup.userName.mockReset().mockReturnValue(undefined);
    auth.hasPermission.mockReset().mockReturnValue(true);
  });

  it('loads entries and warms the user lookup', () => {
    const c = create();
    expect(c.entries()).toEqual([e1, e2]);
    expect(c.loading()).toBe(false);
    expect(c.loadError()).toBe(false);
    expect(lookup.ensureLoaded).toHaveBeenCalled();
  });

  it('flags loadError and shows no entries when loading fails', () => {
    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.loadError()).toBe(true);
    expect(c.entries()).toEqual([]);
    expect(c.loading()).toBe(false);
  });

  it('offers every entry type with a friendly label and hint', () => {
    const c = create();
    expect(c.entryTypes).toEqual([T.Email, T.EmailDomain, T.IpAddress]);
    expect(c.typeLabel(T.Email)).toBe('Email address');
    expect(c.typeLabel(T.EmailDomain)).toBe('Email domain');
    expect(c.typeLabel(T.IpAddress)).toBe('IP address');
    expect(c.valueHint()).toContain('email address');
    c.form.patchValue({ type: T.IpAddress });
    expect(c.valueHint()).toContain('remote IP');
    expect(c.valueHint()).toContain('No wildcards');
  });

  it('userDisplayName resolves a name or falls back to the id', () => {
    const c = create();
    lookup.userName.mockImplementation((id: string) => (id === 'u1' ? 'Ann Lee' : undefined));
    expect(c.userDisplayName('u1')).toBe('Ann Lee');
    expect(c.userDisplayName('u9')).toBe('u9');
  });

  it('hides the add form without ManageApplicationIntegrity, shows it with', () => {
    auth.hasPermission.mockReturnValue(false);
    create();
    expect(fixture.nativeElement.querySelector('form')).toBeNull();
    expect(auth.hasPermission).toHaveBeenCalledWith(Permission.ManageApplicationIntegrity);
    TestBed.resetTestingModule();
    auth.hasPermission.mockReturnValue(true);
    create();
    expect(fixture.nativeElement.querySelector('form')).not.toBeNull();
  });

  it('submit is blocked when value is empty', () => {
    const c = create();
    c.submit();
    expect(svc.add).not.toHaveBeenCalled();
    expect(c.form.controls.value.touched).toBe(true);
  });

  it('submit sends null notes when blank, appends, toasts and resets the form', () => {
    const created: SpamBlocklistEntry = { id: 'e3', type: T.IpAddress, value: '1.2.3.4', addedByUserId: 'u1' };
    svc.add.mockReturnValue(of(created));
    const c = create();
    c.form.setValue({ type: T.IpAddress, value: '1.2.3.4', notes: '' });
    c.submit();
    expect(svc.add).toHaveBeenCalledWith({ type: T.IpAddress, value: '1.2.3.4', notes: null });
    expect(c.entries()).toEqual([e1, e2, created]);
    expect(toast.success).toHaveBeenCalledWith('Blocklist entry added.');
    expect(c.form.getRawValue()).toEqual({ type: T.Email, value: '', notes: '' });
  });

  it('submit keeps non-empty notes', () => {
    svc.add.mockReturnValue(of(e1));
    const c = create();
    c.form.setValue({ type: T.Email, value: 'x@y.z', notes: 'bot' });
    c.submit();
    expect(svc.add).toHaveBeenCalledWith({ type: T.Email, value: 'x@y.z', notes: 'bot' });
  });

  it('a 409 shows an inline duplicate message, not a toast, and clears on edit', () => {
    svc.add.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 409, error: { error: 'dup' } })),
    );
    const c = create();
    c.form.setValue({ type: T.Email, value: 'a@spam.io', notes: '' });
    c.submit();
    expect(c.duplicateError()).toBe('An entry for this type and value already exists.');
    expect(toast.error).not.toHaveBeenCalled();
    expect(c.entries()).toEqual([e1, e2]);
    c.form.patchValue({ value: 'other@spam.io' });
    expect(c.duplicateError()).toBeNull();
  });

  it('other add errors toast the server message or a fallback', () => {
    svc.add.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Bad IP' } })));
    const c = create();
    c.form.setValue({ type: T.IpAddress, value: 'x', notes: '' });
    c.submit();
    expect(toast.error).toHaveBeenCalledWith('Bad IP');

    svc.add.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    c.submit();
    expect(toast.error).toHaveBeenLastCalledWith("Couldn't add this blocklist entry. Please try again.");
    expect(c.duplicateError()).toBeNull();
  });

  it('remove is optimistic, toasts a typed message and rolls back on failure', async () => {
    svc.remove.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(e1);
    expect(svc.remove).toHaveBeenCalledWith('e1');
    expect(c.entries()).toEqual([e2]);
    expect(toast.success).toHaveBeenCalledWith('Deleted the "Email address" entry "a@spam.io".');

    svc.remove.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await c.remove(e2);
    expect(c.entries()).toEqual([e2]);
    expect(toast.error).toHaveBeenCalledWith("Couldn't delete this blocklist entry. Please try again.");
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    svc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
  });
});
