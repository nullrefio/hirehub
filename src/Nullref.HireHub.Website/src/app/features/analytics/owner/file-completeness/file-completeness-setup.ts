import { Component, computed, inject, input, output, signal } from '@angular/core';
import { CredentialCategoryConstants } from '../../../../api/models/credential-category-constants';
import { CredentialTypeModel } from '../../../../api/models/credential-type-model';
import { CredentialTypeRoleConstants } from '../../../../api/models/credential-type-role-constants';
import { SaveCredentialTypeModel } from '../../../../api/models/save-credential-type-model';
import { CredentialTypeService } from '../../../../api/services/credential-type.service';
import { extractServerErrorMessage } from '../../../../shared/utils/http-error';

/** What a role is called on screen, and the document type the "Create the default type" button makes (the same values as the server's default catalog). */
export interface FileRoleSetting {
  role: CredentialTypeRoleConstants;
  title: string;
  defaultName: string;
  /** "a background check": for "No document type is set up as ... yet." */
  article: string;
  create: SaveCredentialTypeModel;
}

export const FILE_ROLE_SETTINGS: readonly FileRoleSetting[] = [
  {
    role: CredentialTypeRoleConstants.Competency,
    title: 'Skills checklist / competency',
    defaultName: 'Skills checklist / competency',
    article: 'a skills checklist or competency record',
    create: {
      name: 'Skills checklist / competency',
      description: 'A skills checklist or competency assessment for your discipline, renewed every year.',
      category: CredentialCategoryConstants.Certification,
      requiresExpiry: true,
      requiresNumber: false,
      requiresIssuingState: false,
      reminderDays: [60, 30, 14, 7, 0],
      isActive: true,
    },
  },
  {
    role: CredentialTypeRoleConstants.BackgroundCheck,
    title: 'Background check',
    defaultName: 'Background check',
    article: 'a background check',
    create: {
      name: 'Background check',
      description: 'The result of the pre-employment background check the agency ran.',
      category: CredentialCategoryConstants.Other,
      requiresExpiry: false,
      requiresNumber: false,
      requiresIssuingState: false,
      reminderDays: [60, 30, 14, 7, 0],
      isActive: true,
    },
  },
];

let nextSetupId = 0;

/**
 * Chunk 70: "Which documents count?" on the personnel-file completeness card, for a viewer who holds ManageCompanySettings. Two checkbox lists of the tenant's credential types (retired ones included, because a retired
 * type's valid document is still evidence): which types count as the skills checklist / competency record, and which as the background check. Saving sends one role PUT per change. A type holds one role, so a type already
 * holding the other role is shown but not offered. Shown open when either role has no type; "Create the default type" makes the catalog's type and gives it the role.
 */
@Component({
  selector: 'app-file-completeness-setup',
  standalone: true,
  templateUrl: './file-completeness-setup.html',
  styleUrl: './file-completeness-setup.scss',
})
export class FileCompletenessSetupComponent {
  private readonly api = inject(CredentialTypeService);

  /** Whether either role is empty on the report: the panel then starts open. */
  readonly needsSetup = input.required<boolean>();
  /** Emitted after any role changed, so the card reloads its report. */
  readonly changed = output<void>();

  readonly roles = FILE_ROLE_SETTINGS;
  readonly uid = `fcs-${nextSetupId++}`;

  readonly types = signal<CredentialTypeModel[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly saved = signal(false);
  /** The edited choice for each role: the ids of the types that should hold it. */
  readonly selection = signal<Record<string, ReadonlySet<string>>>({});

  readonly dirty = computed(() => {
    const sel = this.selection();
    return this.roles.some((r) => this.differences(r.role, sel[r.role] ?? new Set()).length > 0);
  });

  private loadId = 0;

  constructor() {
    this.load();
  }

  load(): void {
    const id = ++this.loadId;
    this.loading.set(true);
    this.error.set(null);
    this.api.apiV1CredentialTypesGet({ includeInactive: true }).subscribe({
      next: (res) => {
        if (id !== this.loadId) return;
        this.adopt(res.items);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.loadId) return;
        this.error.set('The document types could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  private adopt(items: CredentialTypeModel[]): void {
    this.types.set(items);
    const sel: Record<string, ReadonlySet<string>> = {};
    for (const r of this.roles) sel[r.role] = new Set(items.filter((t) => t.role === r.role).map((t) => t.id));
    this.selection.set(sel);
  }

  /** The types that can be picked for a role: not one that already holds the other role. */
  options(role: CredentialTypeRoleConstants): CredentialTypeModel[] {
    return this.types().filter((t) => !t.role || t.role === role);
  }

  /** The types that hold the other role, so the panel can say why they are not offered. */
  heldElsewhere(role: CredentialTypeRoleConstants): CredentialTypeModel[] {
    return this.types().filter((t) => t.role && t.role !== role);
  }

  /** The names of the types that hold the other role, for the note under a list. */
  heldNames(role: CredentialTypeRoleConstants): string {
    return this.heldElsewhere(role).map((t) => t.name).join(', ');
  }

  isChecked(role: CredentialTypeRoleConstants, id: string): boolean {
    return this.selection()[role]?.has(id) ?? false;
  }

  hasNone(role: CredentialTypeRoleConstants): boolean {
    return !this.types().some((t) => t.role === role);
  }

  toggle(role: CredentialTypeRoleConstants, id: string, on: boolean): void {
    const next = new Set(this.selection()[role] ?? []);
    if (on) next.add(id);
    else next.delete(id);
    this.selection.set({ ...this.selection(), [role]: next });
    this.saved.set(false);
  }

  /** The role changes a selection implies: `{ id, role }` with role null to clear. */
  private differences(role: CredentialTypeRoleConstants, wanted: ReadonlySet<string>): { id: string; role: CredentialTypeRoleConstants | null }[] {
    const out: { id: string; role: CredentialTypeRoleConstants | null }[] = [];
    for (const t of this.types()) {
      const has = t.role === role;
      const want = wanted.has(t.id);
      if (want && !has) out.push({ id: t.id, role });
      else if (!want && has) out.push({ id: t.id, role: null });
    }
    return out;
  }

  async save(): Promise<void> {
    if (this.saving() || !this.dirty()) return;
    const changes = this.roles.flatMap((r) => this.differences(r.role, this.selection()[r.role] ?? new Set()));
    this.saving.set(true);
    this.error.set(null);
    try {
      for (const c of changes) await this.put(c.id, c.role);
      this.saved.set(true);
      this.changed.emit();
    } catch (err) {
      this.error.set(extractServerErrorMessage(err, "The document types could not be saved. Try again."));
    } finally {
      this.saving.set(false);
      this.refreshQuietly();
    }
  }

  /** Makes the default type of a role (POST the catalog's values, then the role PUT). */
  async createDefault(setting: FileRoleSetting): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      const created = await new Promise<CredentialTypeModel>((resolve, reject) => this.api.apiV1CredentialTypesPost({ body: setting.create }).subscribe({ next: resolve, error: reject }));
      await this.put(created.id, setting.role);
      this.saved.set(true);
      this.changed.emit();
    } catch (err) {
      this.error.set(extractServerErrorMessage(err, `The "${setting.defaultName}" type could not be created. Try again.`));
    } finally {
      this.saving.set(false);
      this.refreshQuietly();
    }
  }

  private put(id: string, role: CredentialTypeRoleConstants | null): Promise<CredentialTypeModel> {
    return new Promise((resolve, reject) => this.api.apiV1CredentialTypesIdRolePut({ id, body: { role } }).subscribe({ next: resolve, error: reject }));
  }

  /** Re-reads the types after a save (also after a half-done one), without the loading skeleton. */
  private refreshQuietly(): void {
    const id = ++this.loadId;
    this.api.apiV1CredentialTypesGet({ includeInactive: true }).subscribe({
      next: (res) => {
        if (id === this.loadId) this.adopt(res.items);
      },
      error: () => undefined,
    });
  }
}
