import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ApiTokenModel } from '../../../shared/models/api-token';
import { IntegrationClientModel } from '../../../shared/models/integration-client';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ApiTokenService } from '../../../shared/services/api-token.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IntegrationClientService } from '../../../shared/services/integration-client.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ApiTokensComponent, expiryToIso, localDateInput } from './api-tokens';

describe('ApiTokensComponent', () => {
  const SECRET = 'hh_secret_TOKEN_value_123';
  const t1: ApiTokenModel = {
    id: 't1',
    name: 'Acme Board',
    description: 'Feeds candidates',
    createdAt: '2026-01-05T10:00:00Z',
    expiresAt: '2027-01-05T23:59:59Z',
    lastUsedAt: '2026-02-01T08:30:00Z',
    isExpired: false,
    integrationClientId: 'k1',
    integrationClientName: 'Acme Jobs',
  };
  const t2: ApiTokenModel = {
    id: 't2',
    name: 'Old Board',
    createdAt: '2024-01-05T10:00:00Z',
    expiresAt: '2025-01-05T23:59:59Z',
    lastUsedAt: null,
    isExpired: true,
  };
  const t3: ApiTokenModel = { id: 't3', name: 'Forever', createdAt: '2026-03-01T00:00:00Z', expiresAt: null, isExpired: false };

  const activeClient: IntegrationClientModel = {
    id: 'k1',
    name: 'Acme Jobs',
    slug: 'acme-jobs',
    sourceLabel: 'Acme',
    isActive: true,
    canReadPostings: false,
    canManageUsers: false,
    sendUserInvites: true,
    linkExistingUsers: false,
    createdAt: '2026-01-01T00:00:00Z',
    tokens: [],
  };
  const inactiveClient: IntegrationClientModel = { ...activeClient, id: 'k2', name: 'Retired Board', slug: 'retired', isActive: false };

  const confirmSvc = { confirmDelete: vi.fn(), confirm: vi.fn() };
  const svc = { list: vi.fn(), create: vi.fn(), delete: vi.fn() };
  const clientSvc = { list: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  const auth = { hasPermission: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<ApiTokensComponent>>;

  const el = () => fixture.nativeElement as HTMLElement;

  function create(): ApiTokensComponent {
    TestBed.configureTestingModule({
      imports: [ApiTokensComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        provideRouter([]),
        { provide: ApiTokenService, useValue: svc },
        { provide: IntegrationClientService, useValue: clientSvc },
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: auth },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    fixture = TestBed.createComponent(ApiTokensComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  function fillName(value: string): void {
    const input = el().querySelector<HTMLInputElement>('input[formcontrolname="name"]')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([t1, t2, t3]));
    svc.create.mockReset();
    svc.delete.mockReset();
    clientSvc.list.mockReset().mockReturnValue(of([activeClient, inactiveClient]));
    toast.success.mockReset();
    toast.error.mockReset();
    confirmSvc.confirmDelete.mockReset().mockResolvedValue(true);
    auth.hasPermission.mockReset().mockReturnValue(true);
  });

  it('renders the token list with Never, Active and Expired states', () => {
    create();
    const rows = el().querySelectorAll('tbody tr');
    expect(rows).toHaveLength(3);
    expect(rows[0].textContent).toContain('Acme Board');
    expect(rows[0].textContent).toContain('Feeds candidates');
    expect(rows[0].querySelector('.badge--success')?.textContent?.trim()).toBe('Active');
    expect(rows[1].querySelector('.badge--danger')?.textContent?.trim()).toBe('Expired');
    expect(rows[1].textContent).toContain('Never'); // last used
    expect(rows[2].textContent).toContain('Never'); // expires
    expect(auth.hasPermission).toHaveBeenCalledWith(Permission.ManageCompanySettings);
  });

  it('shows the integration client name, or "Not bound" with an explanation for legacy tokens', () => {
    create();
    const rows = el().querySelectorAll('tbody tr');
    expect(rows[0].textContent).toContain('Acme Jobs');
    expect(rows[0].textContent).not.toContain('Not bound');
    expect(rows[2].textContent).toContain('Not bound');
    expect(rows[2].textContent).toContain('recreate it with a client');
    expect(rows[2].querySelector('.badge')?.getAttribute('title')).toContain('only call /ping');
  });

  it('offers only active clients in the required dropdown', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    const options = Array.from(el().querySelectorAll<HTMLOptionElement>('select[formcontrolname="integrationClientId"] option'));
    expect(options.map((o) => o.textContent?.trim())).toEqual(['Choose a client', 'Acme Jobs']);
  });

  it('requires an integration client before creating', () => {
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Board' });
    c.create();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.fieldError('integrationClientId')).toBe('Choose an integration client.');
  });

  it('with no active client shows a link to Integrations and disables Create', () => {
    clientSvc.list.mockReturnValue(of([inactiveClient]));
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    expect(el().querySelector('select[formcontrolname="integrationClientId"]')).toBeNull();
    const link = el().querySelector<HTMLAnchorElement>('.api-tokens-page__no-clients a')!;
    expect(link.getAttribute('href')).toBe('/admin/integrations');
    const submit = el().querySelector<HTMLButtonElement>('app-modal .modal-actions button[type="submit"]')!;
    expect(submit.disabled).toBe(true);
  });

  it('still lists tokens when the clients request fails', () => {
    clientSvc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.activeClients()).toEqual([]);
    expect(el().querySelectorAll('tbody tr')).toHaveLength(3);
  });

  it('shows the empty state', () => {
    svc.list.mockReturnValue(of([]));
    create();
    expect(el().textContent).toContain('No API tokens yet.');
  });

  it('shows a skeleton while loading', () => {
    svc.list.mockReturnValue(NEVER);
    create();
    expect(el().querySelector('app-skeleton-table')).not.toBeNull();
  });

  it('flags a load error', () => {
    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.loadError()).toBe(true);
    expect(el().textContent).toContain("Couldn't load API tokens.");
  });

  it('opens the create modal defaulting expiry to one year from today', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    expect(el().querySelector('app-modal')).not.toBeNull();
    const value = c.form.getRawValue().expiresOn;
    expect(value).toBe(localDateInput(365));
    const days = (new Date(value).getTime() - new Date(localDateInput(0)).getTime()) / 86_400_000;
    expect(days).toBe(365);
    expect(el().querySelector<HTMLInputElement>('input[type="date"]')!.min).toBe(localDateInput(1));
  });

  it('requires a name', () => {
    const c = create();
    c.startCreate();
    c.create();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.fieldError('name')).toBe('Name is required.');
  });

  it('rejects an expiry that is not in the future', () => {
    const c = create();
    c.startCreate();
    c.form.patchValue({ integrationClientId: 'k1', name: 'x', expiresOn: localDateInput(0) });
    c.form.markAllAsTouched();
    c.create();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.fieldError('expiresOn')).toBe('The expiry date must be in the future.');
  });

  it('sends the chosen date as end-of-day UTC', () => {
    svc.create.mockReturnValue(of({ token: SECRET, apiToken: t1 }));
    const c = create();
    c.startCreate();
    c.form.patchValue({ integrationClientId: 'k1', name: '  Acme Board ', description: ' ', expiresOn: '2030-05-06' });
    c.create();
    expect(svc.create).toHaveBeenCalledWith({
      name: 'Acme Board',
      description: null,
      expiresAt: '2030-05-06T23:59:59Z',
      neverExpires: false,
      integrationClientId: 'k1',
    });
    expect(expiryToIso('2030-05-06')).toBe('2030-05-06T23:59:59Z');
  });

  it('never-expires disables the date field and sends neverExpires:true', () => {
    svc.create.mockReturnValue(of({ token: SECRET, apiToken: t3 }));
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    const checkbox = el().querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    checkbox.click();
    fixture.detectChanges();
    expect(el().querySelector<HTMLInputElement>('input[type="date"]')!.disabled).toBe(true);
    c.form.patchValue({ integrationClientId: 'k1', name: 'Forever', description: 'd' });
    c.create();
    expect(svc.create).toHaveBeenCalledWith({
      name: 'Forever',
      description: 'd',
      expiresAt: null,
      neverExpires: true,
      integrationClientId: 'k1',
    });
    // unticking re-enables the date
    c.startCreate();
    expect(c.form.controls.expiresOn.enabled).toBe(true);
  });

  it('shows the token once after create, then clears it everywhere on acknowledge', () => {
    svc.create.mockReturnValue(of({ token: SECRET, apiToken: t1 }));
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    fillName('Acme Board');
    c.form.patchValue({ integrationClientId: 'k1' });
    el().querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    expect(c.createdToken()).toBe(SECRET);
    expect(c.showCreate()).toBe(false);
    expect(c.tokens()[0]).toEqual(t1);
    expect(toast.success).toHaveBeenCalledWith('API token created.');
    const shown = el().querySelector<HTMLInputElement>('input[readonly]')!;
    expect(shown.value).toBe(SECRET);
    expect(el().textContent).toContain('never be shown again');
    // Nothing but the metadata is kept in the list.
    expect(JSON.stringify(c.tokens())).not.toContain(SECRET);

    c.acknowledgeToken();
    fixture.detectChanges();
    expect(c.createdToken()).toBeNull();
    expect(el().querySelector('input[readonly]')).toBeNull();
    expect(el().innerHTML).not.toContain(SECRET);
    expect(JSON.stringify(c.tokens())).not.toContain(SECRET);
  });

  it('closing the show-once modal (Escape/close) acknowledges it', () => {
    svc.create.mockReturnValue(of({ token: SECRET, apiToken: t1 }));
    const c = create();
    c.startCreate();
    c.form.patchValue({ integrationClientId: 'k1', name: 'A' });
    c.create();
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(c.createdToken()).toBeNull();
    expect(el().innerHTML).not.toContain(SECRET);
  });

  it('the primary button acknowledges the token', () => {
    svc.create.mockReturnValue(of({ token: SECRET, apiToken: t1 }));
    const c = create();
    c.startCreate();
    c.form.patchValue({ integrationClientId: 'k1', name: 'A' });
    c.create();
    fixture.detectChanges();
    const buttons = Array.from(el().querySelectorAll('app-modal .modal-actions button'));
    (buttons.find((b) => b.textContent?.includes("I've copied it")) as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(c.createdToken()).toBeNull();
  });

  it('copy writes the token to the clipboard and toasts', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    vi.stubGlobal('navigator', { clipboard: { writeText } });
    try {
      svc.create.mockReturnValue(of({ token: SECRET, apiToken: t1 }));
      const c = create();
      c.startCreate();
      c.form.patchValue({ integrationClientId: 'k1', name: 'A' });
      c.create();
      await c.copyToken();
      expect(writeText).toHaveBeenCalledWith(SECRET);
      expect(toast.success).toHaveBeenCalledWith('Token copied');
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('copy falls back to an error toast when the clipboard fails or is missing', async () => {
    svc.create.mockReturnValue(of({ token: SECRET, apiToken: t1 }));
    const c = create();
    c.startCreate();
    c.form.patchValue({ integrationClientId: 'k1', name: 'A' });
    c.create();
    vi.stubGlobal('navigator', { clipboard: { writeText: vi.fn().mockRejectedValue(new Error('denied')) } });
    try {
      await c.copyToken();
      expect(toast.error).toHaveBeenCalledTimes(1);
      vi.stubGlobal('navigator', {});
      await c.copyToken();
      expect(toast.error).toHaveBeenCalledTimes(2);
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('surfaces a 422 validation error and a bare { error } body via toast, keeping the modal open', () => {
    svc.create.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 422, error: { errors: { name: [{ message: 'Name too long' }] } } })),
    );
    const c = create();
    c.startCreate();
    c.form.patchValue({ integrationClientId: 'k1', name: 'A' });
    c.create();
    expect(toast.error).toHaveBeenLastCalledWith('Name too long');
    expect(c.showCreate()).toBe(true);
    expect(c.createdToken()).toBeNull();
    expect(c.saving()).toBe(false);

    svc.create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { error: 'Expiry must be in the future.' } })));
    c.create();
    expect(toast.error).toHaveBeenLastCalledWith('Expiry must be in the future.');

    svc.create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    c.create();
    expect(toast.error).toHaveBeenLastCalledWith("Couldn't create this API token. Please try again.");
  });

  it('delete confirms, removes optimistically and toasts', async () => {
    svc.delete.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(t1);
    expect(confirmSvc.confirmDelete).toHaveBeenCalledWith('API token "Acme Board"');
    expect(svc.delete).toHaveBeenCalledWith('t1');
    expect(c.tokens()).toEqual([t2, t3]);
    expect(toast.success).toHaveBeenCalledWith('Deleted the API token "Acme Board".');
  });

  it('an expired token can be deleted', async () => {
    svc.delete.mockReturnValue(of(undefined));
    const c = create();
    await c.remove(t2);
    expect(confirmSvc.confirmDelete).toHaveBeenCalledWith('expired API token "Old Board"');
    expect(c.tokens()).toEqual([t1, t3]);
  });

  it('cancelling the confirm leaves everything untouched', async () => {
    confirmSvc.confirmDelete.mockResolvedValue(false);
    const c = create();
    await c.remove(t1);
    expect(svc.delete).not.toHaveBeenCalled();
    expect(c.tokens()).toEqual([t1, t2, t3]);
  });

  it('rolls back a failed delete and toasts the error', async () => {
    svc.delete.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
    const c = create();
    await c.remove(t1);
    expect(c.tokens()).toEqual([t1, t2, t3]);
    expect(toast.error).toHaveBeenCalledWith("Couldn't delete this API token. Please try again.");
  });

  it('is read-only without ManageCompanySettings', async () => {
    auth.hasPermission.mockReturnValue(false);
    const c = create();
    expect(el().textContent).not.toContain('New token');
    expect(el().querySelector('.icon-btn--danger')).toBeNull();
    c.startCreate();
    expect(c.showCreate()).toBe(false);
    await c.remove(t1);
    expect(confirmSvc.confirmDelete).not.toHaveBeenCalled();
  });

  it('shows the write UI with the permission', () => {
    create();
    expect(el().textContent).toContain('New token');
    expect(el().querySelectorAll('.icon-btn--danger')).toHaveLength(3);
  });
});
