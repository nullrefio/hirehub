import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { HintComponent } from '../../../shared/components/hint/hint';
import { IconComponent } from '../../../shared/components/icon/icon';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { IntegrationClientModel } from '../../../shared/models/integration-client';
import { Pipeline } from '../../../shared/models/pipeline';
import { Role } from '../../../shared/models/role';
import { UserDirectoryEntry } from '../../../shared/models/user';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IntegrationClientService } from '../../../shared/services/integration-client.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { RoleService } from '../users/role.service';
import { UserService } from '../users/user.service';

export type FormFieldName = 'name' | 'slug' | 'sourceLabel' | 'description';

const FORM_FIELDS: readonly FormFieldName[] = ['name', 'slug', 'sourceLabel', 'description'];
const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const SLUG_MAX = 50;

export type FormTab = 'general' | 'permissions';

/** Lowercase letters/digits/hyphens suggestion for a client name ("Acme Jobs!" -> "acme-jobs"). */
export function slugify(name: string): string {
  return name
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, SLUG_MAX)
    .replace(/-+$/g, '');
}

/** Short relative time ("5 min ago") for the last week, otherwise a calendar date. */
export function relativeTime(iso: string, now: Date = new Date()): string {
  const then = new Date(iso);
  const seconds = Math.round((now.getTime() - then.getTime()) / 1000);
  if (seconds < 60) return 'Just now';
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return `${minutes} min ago`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} h ago`;
  const days = Math.floor(hours / 24);
  if (days < 7) return `${days} d ago`;
  return then.toLocaleDateString(undefined, { dateStyle: 'medium' });
}

/**
 * Admin screen for integration clients (job boards and other machine callers), gated by
 * ManageCompanySettings. Lists the clients with their tokens and last-seen time, creates and edits
 * them in a modal (the slug is immutable after creation) and activates/deactivates them.
 * Deactivating cuts off every token of the client (within about a minute, the server-side cache
 * lifetime), so it asks for confirmation.
 */
@Component({
  selector: 'app-integrations',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    DatePipe,
    IconComponent,
    ButtonComponent,
    FormFieldComponent,
    ModalComponent,
    SkeletonTableComponent,
    HintComponent,
    PageHelpComponent,
  ],
  templateUrl: './integrations.html',
  styleUrl: './integrations.scss',
})
export class IntegrationsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly clientService = inject(IntegrationClientService);
  private readonly pipelineService = inject(PipelineService);
  private readonly userService = inject(UserService);
  private readonly roleService = inject(RoleService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly auth = inject(AuthService);

  readonly clients = signal<IntegrationClientModel[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly saving = signal(false);
  /** Id of the client whose activate/deactivate request is in flight. */
  readonly busyId = signal<string | null>(null);

  readonly showForm = signal(false);
  /** Active tab of the client modal: general details, or permissions and user-sync configuration. */
  readonly formTab = signal<FormTab>('general');
  readonly formTabs: readonly { id: FormTab; label: string }[] = [
    { id: 'general', label: 'General' },
    { id: 'permissions', label: 'Permissions' },
  ];
  /** The client being edited, or null when the modal is creating a new one. */
  readonly editing = signal<IntegrationClientModel | null>(null);
  /** Server-side field messages (409 slug_taken, 400/422 field errors), cleared on edit. */
  readonly serverErrors = signal<Partial<Record<FormFieldName, string>>>({});

  readonly pipelines = signal<Pipeline[]>([]);
  readonly recruiters = signal<UserDirectoryEntry[]>([]);
  readonly roles = signal<Role[]>([]);
  private lookupsRequested = false;

  readonly canManage = computed(() => this.auth.hasPermission(Permission.ManageCompanySettings));
  readonly isEdit = computed(() => this.editing() !== null);

  /** Active pipelines, plus the client's current default even when it has since been deactivated. */
  readonly pipelineOptions = computed(() => {
    const current = this.editing()?.defaultPipelineId;
    return this.pipelines().filter((p) => p.isActive || p.id === current);
  });
  /** Roles sorted by name. Roles with administrative permissions are listed too; the server refuses them with a clear message. */
  readonly roleOptions = computed(() => [...this.roles()].sort((a, b) => a.name.localeCompare(b.name)));
  readonly recruiterOptions = computed(() =>
    [...this.recruiters()].sort((a, b) =>
      `${a.firstName} ${a.lastName}`.localeCompare(`${b.firstName} ${b.lastName}`),
    ),
  );

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(150)]],
    slug: ['', [Validators.required, Validators.maxLength(SLUG_MAX), Validators.pattern(SLUG_PATTERN)]],
    sourceLabel: ['', [Validators.required, Validators.maxLength(100)]],
    defaultPipelineId: [''],
    defaultRecruiterUserId: [''],
    description: ['', Validators.maxLength(500)],
    canReadPostings: [true],
    canManageUsers: [true],
    sendUserInvites: [true],
    linkExistingUsers: [true],
    defaultUserRoleId: [''],
    userRoleMapping: this.fb.array<ReturnType<IntegrationsComponent['newMappingRow']>>([]),
  });

  /** A blank (or prefilled) external-role to HireHub-role row of the mapping table. */
  newMappingRow(externalRole = '', roleId = '') {
    return this.fb.nonNullable.group({
      externalRole: [externalRole, [Validators.required, Validators.maxLength(100)]],
      roleId: [roleId, Validators.required],
    });
  }

  get mappingRows(): FormArray<ReturnType<IntegrationsComponent['newMappingRow']>> {
    return this.form.controls.userRoleMapping;
  }

  addMappingRow(): void {
    this.mappingRows.push(this.newMappingRow());
  }

  removeMappingRow(index: number): void {
    this.mappingRows.removeAt(index);
  }

  private setMapping(entries: { externalRole: string; roleId: string }[]): void {
    this.mappingRows.clear();
    for (const e of entries) this.mappingRows.push(this.newMappingRow(e.externalRole, e.roleId));
  }

  /** True once the admin has typed in the slug: the name no longer overwrites it. */
  private slugDirty = false;

  constructor() {
    this.form.controls.name.valueChanges.subscribe((name) => {
      if (!this.isEdit() && !this.slugDirty) {
        this.form.controls.slug.setValue(slugify(name), { emitEvent: false });
        this.clearServerError('slug');
      }
    });
    for (const field of FORM_FIELDS) {
      this.form.controls[field].valueChanges.subscribe(() => this.clearServerError(field));
    }
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);
    this.clientService
      .list()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<IntegrationClientModel[]>([]);
        }),
      )
      .subscribe((clients) => {
        this.clients.set(clients);
        this.loading.set(false);
      });
  }

  /** Loads the dropdown sources from the existing services the first time the modal opens. */
  private ensureLookups(): void {
    if (this.lookupsRequested) return;
    this.lookupsRequested = true;
    this.pipelineService
      .list()
      .pipe(catchError(() => of<Pipeline[]>([])))
      .subscribe((pipelines) => this.pipelines.set(pipelines));
    this.userService
      .listDirectory()
      .pipe(catchError(() => of<UserDirectoryEntry[]>([])))
      .subscribe((users) => this.recruiters.set(users));
    this.roleService
      .list()
      .pipe(catchError(() => of<Role[]>([])))
      .subscribe((roles) => this.roles.set(roles));
  }

  private clearServerError(field: FormFieldName): void {
    if (this.serverErrors()[field] !== undefined) {
      this.serverErrors.update((errors) => {
        const next = { ...errors };
        delete next[field];
        return next;
      });
    }
  }

  /** Called from the slug input's (input) event: a typed slug stops the name auto-suggestion. */
  onSlugInput(): void {
    this.slugDirty = true;
  }

  fieldError(name: FormFieldName): string | null {
    const server = this.serverErrors()[name];
    if (server) return server;
    const c = this.form.controls[name];
    if (!c.touched || !c.errors) return null;
    if (c.errors['required']) {
      return { name: 'Name is required.', slug: 'Slug is required.', sourceLabel: 'Source label is required.', description: '' }[name];
    }
    if (c.errors['maxlength']) {
      const max = (c.errors['maxlength'] as { requiredLength: number }).requiredLength;
      return `Use at most ${max} characters.`;
    }
    if (c.errors['pattern']) return 'Use lowercase letters, digits and single hyphens, e.g. acme-jobs.';
    return null;
  }

  startCreate(): void {
    if (!this.canManage()) return;
    this.ensureLookups();
    this.editing.set(null);
    this.slugDirty = false;
    this.serverErrors.set({});
    this.form.reset({
      name: '',
      slug: '',
      sourceLabel: '',
      defaultPipelineId: '',
      defaultRecruiterUserId: '',
      description: '',
      canReadPostings: true,
      canManageUsers: true,
      sendUserInvites: true,
      linkExistingUsers: true,
      defaultUserRoleId: '',
    });
    this.setMapping([]);
    this.formTab.set('general');
    this.showForm.set(true);
  }

  startEdit(client: IntegrationClientModel): void {
    if (!this.canManage()) return;
    this.ensureLookups();
    this.editing.set(client);
    this.slugDirty = true;
    this.serverErrors.set({});
    this.form.reset({
      name: client.name,
      slug: client.slug,
      sourceLabel: client.sourceLabel,
      defaultPipelineId: client.defaultPipelineId ?? '',
      defaultRecruiterUserId: client.defaultRecruiterUserId ?? '',
      description: client.description ?? '',
      canReadPostings: client.canReadPostings,
      canManageUsers: client.canManageUsers,
      sendUserInvites: client.sendUserInvites,
      linkExistingUsers: client.linkExistingUsers,
      defaultUserRoleId: client.defaultUserRoleId ?? '',
    });
    this.setMapping(client.userRoleMapping ?? []);
    this.formTab.set('general');
    this.showForm.set(true);
  }

  cancelForm(): void {
    this.showForm.set(false);
    this.editing.set(null);
  }

  save(): void {
    if (!this.canManage()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      // Jump to the tab that holds the problem: only the role mapping rows live on Permissions.
      const generalValid = FORM_FIELDS.every((f) => this.form.controls[f].valid);
      this.formTab.set(generalValid && this.mappingRows.invalid ? 'permissions' : 'general');
      return;
    }
    if (this.saving()) return;
    this.saving.set(true);

    const raw = this.form.getRawValue();
    const description = raw.description.trim();
    const body = {
      name: raw.name.trim(),
      sourceLabel: raw.sourceLabel.trim(),
      defaultPipelineId: raw.defaultPipelineId === '' ? null : raw.defaultPipelineId,
      defaultRecruiterUserId: raw.defaultRecruiterUserId === '' ? null : raw.defaultRecruiterUserId,
      description: description === '' ? null : description,
      canReadPostings: raw.canReadPostings,
      canManageUsers: raw.canManageUsers,
      sendUserInvites: raw.sendUserInvites,
      linkExistingUsers: raw.linkExistingUsers,
      defaultUserRoleId: raw.defaultUserRoleId === '' ? null : raw.defaultUserRoleId,
      userRoleMapping: raw.userRoleMapping.map((r) => ({ externalRole: r.externalRole.trim(), roleId: r.roleId })),
    };
    const editing = this.editing();
    const request = editing
      ? this.clientService.update(editing.id, {
          ...body,
          // A null default role means "unchanged" server-side, so removing one must say so explicitly.
          clearDefaultUserRole: body.defaultUserRoleId === null && !!editing.defaultUserRoleId,
        })
      : this.clientService.create({ ...body, slug: raw.slug.trim() });

    request.pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (saved) => {
        if (editing) {
          this.clients.update((list) => list.map((c) => (c.id === saved.id ? saved : c)));
        } else {
          this.clients.update((list) => [saved, ...list]);
        }
        this.showForm.set(false);
        this.editing.set(null);
        this.toastService.success(editing ? 'Integration client updated.' : 'Integration client created.');
      },
      error: (err) => this.handleSaveError(err, editing !== null),
    });
  }

  private handleSaveError(err: unknown, isUpdate: boolean): void {
    const status = (err as { status?: number } | null)?.status;
    const body = (err as { error?: unknown } | null)?.error as Record<string, unknown> | null | undefined;

    if (status === 409 && body?.['code'] === 'slug_taken') {
      this.serverErrors.set({ slug: 'This slug is already taken. Choose another one.' });
      this.form.controls.slug.markAsTouched();
      return;
    }

    const fieldErrors = this.fieldErrorsFrom(body);
    if (Object.keys(fieldErrors).length > 0) {
      this.serverErrors.set(fieldErrors);
      this.form.markAllAsTouched();
      return;
    }

    this.toastService.error(
      extractServerErrorMessage(
        err,
        isUpdate
          ? "Couldn't update this integration client. Please try again."
          : "Couldn't create this integration client. Please try again.",
      ),
    );
  }

  /** Maps `{ errors: { Slug: ["..."] } }` (or `[{ message }]` items) onto the form fields. */
  private fieldErrorsFrom(body: Record<string, unknown> | null | undefined): Partial<Record<FormFieldName, string>> {
    const result: Partial<Record<FormFieldName, string>> = {};
    const errors = body?.['errors'];
    if (!errors || typeof errors !== 'object') return result;
    for (const [key, value] of Object.entries(errors as Record<string, unknown>)) {
      const field = (key.charAt(0).toLowerCase() + key.slice(1)) as FormFieldName;
      if (!FORM_FIELDS.includes(field) || !Array.isArray(value)) continue;
      const first = value.find((v) => typeof v === 'string' || typeof (v as { message?: unknown } | null)?.message === 'string');
      if (first !== undefined) {
        result[field] = typeof first === 'string' ? first : ((first as { message: string }).message);
      }
    }
    return result;
  }

  /** "Never" when the client has not been seen, otherwise a relative time. */
  lastSeenLabel(client: IntegrationClientModel): string {
    return client.lastSeenAt ? relativeTime(client.lastSeenAt) : 'Never';
  }

  async deactivate(client: IntegrationClientModel): Promise<void> {
    if (!this.canManage() || this.busyId() !== null) return;
    const confirmed = await this.confirmService.confirm({
      title: `Deactivate "${client.name}"?`,
      message:
        'Every token of this client stops working immediately for new requests. The change can take up to 1 minute to reach all servers. You can activate the client again later.',
      confirmLabel: 'Deactivate',
      destructive: true,
    });
    if (!confirmed) return;
    this.applyStatusChange(client, this.clientService.deactivate(client.id), 'deactivate');
  }

  activate(client: IntegrationClientModel): void {
    if (!this.canManage() || this.busyId() !== null) return;
    this.applyStatusChange(client, this.clientService.activate(client.id), 'activate');
  }

  private applyStatusChange(
    client: IntegrationClientModel,
    request: ReturnType<IntegrationClientService['activate']>,
    verb: 'activate' | 'deactivate',
  ): void {
    this.busyId.set(client.id);
    request.pipe(finalize(() => this.busyId.set(null))).subscribe({
      next: (updated) => {
        this.clients.update((list) => list.map((c) => (c.id === updated.id ? updated : c)));
        this.toastService.success(`${verb === 'activate' ? 'Activated' : 'Deactivated'} "${client.name}".`);
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, `Couldn't ${verb} this integration client. Please try again.`),
        ),
    });
  }
}
