import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { IntegrationClientModel } from '../../../shared/models/integration-client';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IntegrationClientService } from '../../../shared/services/integration-client.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { RoleService } from '../users/role.service';
import { UserService } from '../users/user.service';
import { IntegrationsComponent, relativeTime, slugify } from './integrations';

describe('IntegrationsComponent', () => {
  const c1: IntegrationClientModel = {
    id: 'c1',
    name: 'Acme Jobs',
    slug: 'acme-jobs',
    sourceLabel: 'Acme',
    isActive: true,
    defaultPipelineId: 'p2',
    defaultPipelineName: 'Engineering',
    defaultRecruiterUserId: 'u1',
    defaultRecruiterName: 'Zoe Adams',
    description: 'Main board',
    canReadPostings: true,
    canManageUsers: true,
    sendUserInvites: false,
    linkExistingUsers: false,
    defaultUserRoleId: 'r1',
    defaultUserRoleName: 'Interviewer',
    userRoleMapping: [{ externalRole: 'editor', roleId: 'r2', roleName: 'Recruiter' }],
    createdAt: '2026-01-05T10:00:00Z',
    lastSeenAt: new Date(Date.now() - 5 * 60_000).toISOString(),
    tokens: [
      { id: 't1', name: 'Prod key', expiresAt: '2030-01-01T00:00:00Z', lastUsedAt: null, isExpired: false },
      { id: 't2', name: 'Old key', expiresAt: '2024-01-01T00:00:00Z', lastUsedAt: null, isExpired: true },
    ],
  };
  const c2: IntegrationClientModel = {
    id: 'c2',
    name: 'Retired Board',
    slug: 'retired',
    sourceLabel: 'Retired',
    isActive: false,
    canReadPostings: false,
    canManageUsers: false,
    sendUserInvites: true,
    linkExistingUsers: false,
    createdAt: '2025-01-05T10:00:00Z',
    lastSeenAt: null,
    tokens: [],
  };

  const pipelines = [
    { id: 'p1', name: 'Default', isDefault: true, isActive: true, stages: [] },
    { id: 'p2', name: 'Engineering', isDefault: false, isActive: true, stages: [] },
    { id: 'p3', name: 'Archived', isDefault: false, isActive: false, stages: [] },
  ];
  const users = [
    { userId: 'u2', firstName: 'Zed', lastName: 'Young' },
    { userId: 'u1', firstName: 'Ann', lastName: 'Lee' },
  ];

  const confirmSvc = { confirm: vi.fn(), confirmDelete: vi.fn() };
  const svc = { list: vi.fn(), create: vi.fn(), update: vi.fn(), deactivate: vi.fn(), activate: vi.fn() };
  const pipelineSvc = { list: vi.fn() };
  const userSvc = { listDirectory: vi.fn() };
  const roleSvc = { list: vi.fn() };
  const roles = [
    { id: 'r2', name: 'Recruiter', permissions: [], isEditable: true },
    { id: 'r1', name: 'Interviewer', permissions: [], isEditable: true },
  ];
  const toast = { success: vi.fn(), error: vi.fn() };
  const auth = { hasPermission: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<IntegrationsComponent>>;

  const el = () => fixture.nativeElement as HTMLElement;

  function create(): IntegrationsComponent {
    TestBed.configureTestingModule({
      imports: [IntegrationsComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: IntegrationClientService, useValue: svc },
        { provide: PipelineService, useValue: pipelineSvc },
        { provide: UserService, useValue: userSvc },
        { provide: RoleService, useValue: roleSvc },
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: auth },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    fixture = TestBed.createComponent(IntegrationsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  function type(selector: string, value: string): void {
    const input = el().querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([c1, c2]));
    svc.create.mockReset();
    svc.update.mockReset();
    svc.deactivate.mockReset();
    svc.activate.mockReset();
    pipelineSvc.list.mockReset().mockReturnValue(of(pipelines));
    userSvc.listDirectory.mockReset().mockReturnValue(of(users));
    roleSvc.list.mockReset().mockReturnValue(of(roles));
    toast.success.mockReset();
    toast.error.mockReset();
    confirmSvc.confirm.mockReset().mockResolvedValue(true);
    auth.hasPermission.mockReset().mockReturnValue(true);
  });

  it('slugify produces lowercase letters, digits and single hyphens', () => {
    expect(slugify('Acme Jobs!')).toBe('acme-jobs');
    expect(slugify('  Café -- Board 2  ')).toBe('cafe-board-2');
    expect(slugify('!!!')).toBe('');
    expect(slugify('a'.repeat(60))).toHaveLength(50);
  });

  it('relativeTime uses relative wording for a week and a date after that', () => {
    const now = new Date('2026-06-10T12:00:00Z');
    expect(relativeTime('2026-06-10T11:59:40Z', now)).toBe('Just now');
    expect(relativeTime('2026-06-10T11:55:00Z', now)).toBe('5 min ago');
    expect(relativeTime('2026-06-10T09:00:00Z', now)).toBe('3 h ago');
    expect(relativeTime('2026-06-08T12:00:00Z', now)).toBe('2 d ago');
    expect(relativeTime('2026-05-01T12:00:00Z', now)).not.toContain('ago');
  });

  it('renders the clients with badges, last seen and token chips', () => {
    create();
    const rows = el().querySelectorAll('tbody tr');
    expect(rows).toHaveLength(2);
    expect(rows[0].textContent).toContain('Acme Jobs');
    expect(rows[0].textContent).toContain('acme-jobs');
    expect(rows[0].textContent).toContain('Main board');
    expect(rows[0].querySelector('.badge--success')?.textContent?.trim()).toBe('Active');
    expect(rows[0].textContent).toContain('5 min ago');
    const chips = rows[0].querySelectorAll('.integrations-page__token');
    expect(chips).toHaveLength(2);
    expect(chips[0].textContent).toContain('Prod key');
    expect(chips[0].querySelector('.badge--danger')).toBeNull();
    expect(chips[1].querySelector('.badge--danger')?.textContent?.trim()).toBe('Expired');
    expect(rows[1].textContent).toContain('Inactive');
    expect(rows[1].textContent).toContain('Never');
    expect(rows[1].textContent).toContain('No tokens');
    expect(auth.hasPermission).toHaveBeenCalledWith(Permission.ManageCompanySettings);
  });

  it('shows the empty state', () => {
    svc.list.mockReturnValue(of([]));
    create();
    expect(el().textContent).toContain('No integration clients yet.');
  });

  it('shows a skeleton while loading and flags a load error', () => {
    svc.list.mockReturnValue(NEVER);
    create();
    expect(el().querySelector('app-skeleton-table')).not.toBeNull();

    TestBed.resetTestingModule();
    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.loadError()).toBe(true);
    expect(el().textContent).toContain("Couldn't load integration clients.");
  });

  it('does not touch the pipeline and user services until the modal opens', () => {
    const c = create();
    expect(pipelineSvc.list).not.toHaveBeenCalled();
    expect(userSvc.listDirectory).not.toHaveBeenCalled();
    c.startCreate();
    c.startEdit(c1);
    expect(pipelineSvc.list).toHaveBeenCalledTimes(1);
    expect(userSvc.listDirectory).toHaveBeenCalledTimes(1);
  });

  it('feeds the dropdowns from the pipeline and user services with Tenant default / None options', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    const pipelineOptions = Array.from(el().querySelectorAll<HTMLOptionElement>('select[formcontrolname="defaultPipelineId"] option'));
    expect(pipelineOptions.map((o) => o.textContent?.trim())).toEqual(['Tenant default', 'Default', 'Engineering']); // inactive pipeline hidden
    const recruiterOptions = Array.from(el().querySelectorAll<HTMLOptionElement>('select[formcontrolname="defaultRecruiterUserId"] option'));
    expect(recruiterOptions.map((o) => o.textContent?.trim())).toEqual(['None', 'Ann Lee', 'Zed Young']); // sorted by name
  });

  it('keeps an inactive default pipeline selectable when editing a client that uses it', () => {
    const c = create();
    c.startEdit({ ...c1, defaultPipelineId: 'p3' });
    fixture.detectChanges();
    const names = Array.from(el().querySelectorAll<HTMLOptionElement>('select[formcontrolname="defaultPipelineId"] option')).map((o) => o.textContent?.trim());
    expect(names).toContain('Archived');
  });

  it('empty dropdown sources do not break the modal', () => {
    pipelineSvc.list.mockReturnValue(throwError(() => ({ status: 403 })));
    userSvc.listDirectory.mockReturnValue(throwError(() => ({ status: 403 })));
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    expect(el().querySelectorAll('select[formcontrolname="defaultPipelineId"] option')).toHaveLength(1);
    expect(el().querySelectorAll('select[formcontrolname="defaultRecruiterUserId"] option')).toHaveLength(1);
  });

  it('suggests the slug from the name until the admin edits the slug', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    type('input[formcontrolname="name"]', 'Acme Job Board');
    expect(c.form.controls.slug.value).toBe('acme-job-board');
    type('input[formcontrolname="slug"]', 'my-slug');
    type('input[formcontrolname="name"]', 'Another Name');
    expect(c.form.controls.slug.value).toBe('my-slug');
    // a fresh create starts suggesting again
    c.startCreate();
    fixture.detectChanges();
    type('input[formcontrolname="name"]', 'Fresh One');
    expect(c.form.controls.slug.value).toBe('fresh-one');
  });

  it('validates required fields and the slug pattern', () => {
    const c = create();
    c.startCreate();
    c.save();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.fieldError('name')).toBe('Name is required.');
    expect(c.fieldError('slug')).toBe('Slug is required.');
    expect(c.fieldError('sourceLabel')).toBe('Source label is required.');
    c.form.patchValue({ name: 'A', sourceLabel: 'A', slug: 'Bad Slug' });
    expect(c.fieldError('slug')).toContain('lowercase letters');
    c.form.patchValue({ slug: 'a'.repeat(51) });
    expect(c.fieldError('slug')).toBe('Use at most 50 characters.');
  });

  it('creates a client: trims, sends nulls for unset defaults, prepends it and toasts', () => {
    const created: IntegrationClientModel = { ...c2, id: 'c3', name: 'New Board', slug: 'new-board' };
    svc.create.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: ' New Board ', slug: 'new-board', sourceLabel: ' New ', description: '  ' });
    c.save();
    expect(svc.create).toHaveBeenCalledWith({
      name: 'New Board',
      slug: 'new-board',
      sourceLabel: 'New',
      defaultPipelineId: null,
      defaultRecruiterUserId: null,
      description: null,
      canReadPostings: true,
      canManageUsers: true,
      sendUserInvites: true,
      linkExistingUsers: true,
      defaultUserRoleId: null,
      userRoleMapping: [],
    });
    expect(c.clients()[0]).toEqual(created);
    expect(c.showForm()).toBe(false);
    expect(c.saving()).toBe(false);
    expect(toast.success).toHaveBeenCalledWith('Integration client created.');
  });

  it('sends the chosen default pipeline and recruiter', () => {
    svc.create.mockReturnValue(of(c1));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'a', sourceLabel: 'A', defaultPipelineId: 'p2', defaultRecruiterUserId: 'u1', description: 'd' });
    c.save();
    expect(svc.create).toHaveBeenCalledWith(
      expect.objectContaining({ defaultPipelineId: 'p2', defaultRecruiterUserId: 'u1', description: 'd' }),
    );
  });

  it('sends canReadPostings when the admin ticks the box, and shows it in the table', () => {
    svc.create.mockReturnValue(of(c1));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'a', sourceLabel: 'A', canReadPostings: true });
    c.save();
    expect(svc.create).toHaveBeenCalledWith(expect.objectContaining({ canReadPostings: true }));
    expect(el().textContent).toContain('Can read postings');
  });

  it('opens the edit form with the current canReadPostings value', () => {
    const c = create();
    c.startEdit(c1);
    expect(c.form.controls.canReadPostings.value).toBe(true);
    c.startEdit(c2);
    expect(c.form.controls.canReadPostings.value).toBe(false);
  });

  it('blocks double submit while a create is in flight', () => {
    svc.create.mockReturnValue(NEVER);
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'a', sourceLabel: 'A' });
    c.save();
    c.save();
    expect(svc.create).toHaveBeenCalledTimes(1);
    expect(c.saving()).toBe(true);
  });

  it('shows a 409 slug_taken inline on the slug field, keeps the modal open and clears it on edit', () => {
    svc.create.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'slug_taken', title: 'Slug taken' } })),
    );
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'taken', sourceLabel: 'A' });
    c.save();
    fixture.detectChanges();
    expect(c.showForm()).toBe(true);
    expect(c.saving()).toBe(false);
    expect(toast.error).not.toHaveBeenCalled();
    expect(c.fieldError('slug')).toBe('This slug is already taken. Choose another one.');
    expect(el().querySelector('.form-field__error')?.textContent).toContain('already taken');

    c.form.controls.slug.setValue('taken-2');
    expect(c.fieldError('slug')).toBeNull();
  });

  it('maps 400/422 field errors onto the fields, in either message shape', () => {
    svc.create.mockReturnValue(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 422,
            error: { errors: { Name: ['Name is too long'], sourceLabel: [{ message: 'Bad label' }] } },
          }),
      ),
    );
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'a', sourceLabel: 'A' });
    c.save();
    expect(c.fieldError('name')).toBe('Name is too long');
    expect(c.fieldError('sourceLabel')).toBe('Bad label');
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('falls back to a toast for errors that are not field errors', () => {
    svc.create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'a', sourceLabel: 'A' });
    c.save();
    expect(toast.error).toHaveBeenCalledWith("Couldn't create this integration client. Please try again.");
    expect(c.showForm()).toBe(true);
  });

  it('edit shows the slug read-only, does not send it and replaces the row', () => {
    const updated: IntegrationClientModel = { ...c1, name: 'Acme Renamed' };
    svc.update.mockReturnValue(of(updated));
    const c = create();
    c.startEdit(c1);
    fixture.detectChanges();
    const slug = el().querySelector<HTMLInputElement>('input[formcontrolname="slug"]')!;
    expect(slug.readOnly).toBe(true);
    expect(slug.value).toBe('acme-jobs');
    expect(el().textContent).toContain("can't be changed");
    // typing in the name never touches the slug when editing
    type('input[formcontrolname="name"]', 'Acme Renamed');
    expect(c.form.controls.slug.value).toBe('acme-jobs');
    expect(c.form.controls.defaultPipelineId.value).toBe('p2');
    expect(c.form.controls.defaultRecruiterUserId.value).toBe('u1');

    c.save();
    expect(svc.update).toHaveBeenCalledWith('c1', {
      name: 'Acme Renamed',
      sourceLabel: 'Acme',
      defaultPipelineId: 'p2',
      defaultRecruiterUserId: 'u1',
      description: 'Main board',
      canReadPostings: true,
      canManageUsers: true,
      sendUserInvites: false,
      linkExistingUsers: false,
      defaultUserRoleId: 'r1',
      clearDefaultUserRole: false,
      userRoleMapping: [{ externalRole: 'editor', roleId: 'r2' }],
    });
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.clients()).toEqual([updated, c2]);
    expect(c.showForm()).toBe(false);
    expect(toast.success).toHaveBeenCalledWith('Integration client updated.');
  });

  it('shows the user-sync settings (on by default) only while "manage users" is ticked', () => {
    const c = create();
    c.startCreate();
    c.formTab.set('permissions');
    fixture.detectChanges();
    expect(el().querySelector('.integrations-page__users')).not.toBeNull();
    c.form.patchValue({ canManageUsers: false });
    fixture.detectChanges();
    expect(el().querySelector('.integrations-page__users')).toBeNull();
  });

  it('sends the user-sync flags, default role and trimmed role mapping on create', () => {
    svc.create.mockReturnValue(of(c1));
    const c = create();
    c.startCreate();
    c.form.patchValue({
      name: 'A', slug: 'a', sourceLabel: 'A',
      canManageUsers: true, sendUserInvites: false, linkExistingUsers: true, defaultUserRoleId: 'r1',
    });
    c.addMappingRow();
    c.mappingRows.at(0).setValue({ externalRole: ' admin ', roleId: 'r2' });
    c.save();
    expect(svc.create).toHaveBeenCalledWith(
      expect.objectContaining({
        canManageUsers: true,
        sendUserInvites: false,
        linkExistingUsers: true,
        defaultUserRoleId: 'r1',
        userRoleMapping: [{ externalRole: 'admin', roleId: 'r2' }],
      }),
    );
  });

  it('splits the modal into General and Permissions tabs, opening on General', () => {
    const c = create();
    c.startCreate();
    fixture.detectChanges();
    expect(c.formTab()).toBe('general');
    expect(el().querySelector('input[formcontrolname="name"]')).not.toBeNull();
    expect(el().querySelector('input[formcontrolname="canReadPostings"]')).toBeNull();
    el().querySelector<HTMLButtonElement>('#integration-tab-permissions')!.click();
    fixture.detectChanges();
    expect(el().querySelector('input[formcontrolname="name"]')).toBeNull();
    expect(el().querySelector('input[formcontrolname="canReadPostings"]')).not.toBeNull();
    expect(el().querySelector('input[formcontrolname="canManageUsers"]')).not.toBeNull();
    c.startEdit(c1);
    expect(c.formTab()).toBe('general');
  });

  it('does not save while a mapping row is incomplete, and shows the Permissions tab', () => {
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'A', slug: 'a', sourceLabel: 'A', canManageUsers: true });
    c.addMappingRow();
    c.save();
    expect(svc.create).not.toHaveBeenCalled();
    expect(c.formTab()).toBe('permissions');
    c.removeMappingRow(0);
    expect(c.mappingRows.length).toBe(0);
  });

  it('asks the server to clear the default role when the admin removes it', () => {
    svc.update.mockReturnValue(of(c1));
    const c = create();
    c.startEdit(c1);
    c.form.patchValue({ defaultUserRoleId: '' });
    c.save();
    expect(svc.update).toHaveBeenCalledWith(
      'c1',
      expect.objectContaining({ defaultUserRoleId: null, clearDefaultUserRole: true }),
    );
  });

  it('loads the existing user-sync settings into the edit form', () => {
    const c = create();
    c.startEdit(c1);
    expect(c.form.controls.canManageUsers.value).toBe(true);
    expect(c.form.controls.defaultUserRoleId.value).toBe('r1');
    expect(c.mappingRows.value).toEqual([{ externalRole: 'editor', roleId: 'r2' }]);
    c.startEdit(c2);
    expect(c.form.controls.canManageUsers.value).toBe(false);
    expect(c.mappingRows.length).toBe(0);
  });

  it('cancel closes the modal without saving', () => {
    const c = create();
    c.startCreate();
    c.cancelForm();
    expect(c.showForm()).toBe(false);
    expect(svc.create).not.toHaveBeenCalled();
  });

  it('deactivate asks for confirmation that mentions the 1 minute delay, then updates the row', async () => {
    const off = { ...c1, isActive: false };
    svc.deactivate.mockReturnValue(of(off));
    const c = create();
    await c.deactivate(c1);
    const options = confirmSvc.confirm.mock.calls[0][0];
    expect(options.title).toContain('Acme Jobs');
    expect(options.message).toContain('1 minute');
    expect(options.destructive).toBe(true);
    expect(svc.deactivate).toHaveBeenCalledWith('c1');
    expect(c.clients()[0].isActive).toBe(false);
    expect(toast.success).toHaveBeenCalledWith('Deactivated "Acme Jobs".');
    expect(c.busyId()).toBeNull();
  });

  it('cancelling the deactivate confirm changes nothing', async () => {
    confirmSvc.confirm.mockResolvedValue(false);
    const c = create();
    await c.deactivate(c1);
    expect(svc.deactivate).not.toHaveBeenCalled();
    expect(c.clients()).toEqual([c1, c2]);
  });

  it('a failed deactivate toasts and keeps the client active', async () => {
    svc.deactivate.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const c = create();
    await c.deactivate(c1);
    expect(toast.error).toHaveBeenCalledWith("Couldn't deactivate this integration client. Please try again.");
    expect(c.clients()[0].isActive).toBe(true);
    expect(c.busyId()).toBeNull();
  });

  it('activate needs no confirmation', () => {
    svc.activate.mockReturnValue(of({ ...c2, isActive: true }));
    const c = create();
    c.activate(c2);
    expect(confirmSvc.confirm).not.toHaveBeenCalled();
    expect(svc.activate).toHaveBeenCalledWith('c2');
    expect(c.clients()[1].isActive).toBe(true);
    expect(toast.success).toHaveBeenCalledWith('Activated "Retired Board".');
  });

  it('row buttons: Deactivate on active clients, Activate on inactive ones', () => {
    create();
    const labels = Array.from(el().querySelectorAll('tbody button')).map((b) => b.getAttribute('aria-label'));
    expect(labels).toEqual(['Edit Acme Jobs', 'Deactivate Acme Jobs', 'Edit Retired Board', 'Activate Retired Board']);
  });

  it('is read-only without ManageCompanySettings', async () => {
    auth.hasPermission.mockReturnValue(false);
    const c = create();
    expect(el().textContent).not.toContain('New client');
    expect(el().querySelector('tbody button')).toBeNull();
    c.startCreate();
    c.startEdit(c1);
    expect(c.showForm()).toBe(false);
    await c.deactivate(c1);
    c.activate(c2);
    expect(confirmSvc.confirm).not.toHaveBeenCalled();
    expect(svc.activate).not.toHaveBeenCalled();
  });
});
