import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon/icon';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { ToastService } from '../../../shared/notifications/toast.service';
import { Role } from '../../../shared/models/role';
import { AppUser } from '../../../shared/models/user';
import { PASSWORD_HINT, passwordPolicyValidators } from '../../../shared/validators/password-policy';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { RoleService } from './role.service';
import { UserService } from './user.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { USERS_TOUR } from './users.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

@Component({
  selector: 'app-users',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, SkeletonComponent, HintComponent],
  templateUrl: './users.html',
  styleUrl: './users.scss',
})
export class UsersComponent {
  private readonly fb = inject(FormBuilder);
  private readonly userService = inject(UserService);
  private readonly roleService = inject(RoleService);
  private readonly toastService = inject(ToastService);

  readonly loading = signal(true);
  readonly users = signal<AppUser[]>([]);
  readonly roles = signal<Role[]>([]);
  readonly rolesLoading = signal(true);
  /** userId whose roles are open in the edit-roles dialog, or null. */
  readonly editingRolesFor = signal<string | null>(null);
  /** Role.Id guid, not name — RoleList on UserAccountModel is List<Guid>, but we only allow one. */
  readonly editingRole = signal<string>('');
  readonly editingFirstName = signal<string>('');
  readonly editingLastName = signal<string>('');
  readonly editingUser = computed(
    () => this.users().find((u) => u.userId === this.editingRolesFor()) ?? null,
  );
  readonly showInvite = signal(false);
  readonly passwordHint = PASSWORD_HINT;
  /** True while a create / role-update request is in flight; blocks double submit. */
  readonly saving = signal(false);

  readonly inviteForm = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    password: ['', passwordPolicyValidators],
    role: ['', Validators.required],
  });

  /** Validation message for a New user field, shown once the field is touched (an invalid
   * submit marks every field touched, so all messages appear at once). */
  fieldError(name: 'email' | 'firstName' | 'lastName' | 'password' | 'role'): string | null {
    const control = this.inviteForm.controls[name];
    if (!control.touched || control.valid) return null;
    switch (name) {
      case 'firstName':
        return 'First name is required.';
      case 'lastName':
        return 'Last name is required.';
      case 'email':
        return control.hasError('required') ? 'Email is required.' : 'Enter a valid email address.';
      case 'password':
        return control.hasError('required') ? 'Temporary password is required.' : `${PASSWORD_HINT}.`;
      case 'role':
        return 'A role is required.';
    }
  }

  constructor() {
    usePageTour(USERS_TOUR);
    this.userService
      .list()
      .pipe(catchError(() => of<AppUser[]>([])))
      .subscribe((users) => {
        this.users.set(users);
        this.loading.set(false);
      });

    this.roleService
      .list()
      .pipe(catchError(() => of<Role[]>([])))
      .subscribe((roles) => {
        this.roles.set(roles);
        this.rolesLoading.set(false);
      });
  }

  roleName(roleId: string): string {
    return this.roles().find((r) => r.id === roleId)?.name ?? roleId;
  }

  rolesLabel(user: AppUser): string {
    return user.roleList.length > 0 ? user.roleList.map((id) => this.roleName(id)).join(', ') : '\u2014';
  }

  startInvite(): void {
    this.inviteForm.reset({ email: '', firstName: '', lastName: '', password: '', role: '' });
    this.showInvite.set(true);
  }

  cancelInvite(): void {
    this.showInvite.set(false);
  }

  invite(): void {
    if (this.inviteForm.invalid) {
      this.inviteForm.markAllAsTouched();
      return;
    }

    if (this.saving()) {
      return;
    }
    this.saving.set(true);

    const { email, firstName, lastName, password, role } = this.inviteForm.getRawValue();
    const roleList = role ? [role] : [];
    this.userService.create({ email, firstName, lastName, password, roleList }).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (user) => {
        this.users.update((users) => [...users, user]);
        this.inviteForm.reset({ email: '', firstName: '', lastName: '', password: '', role: '' });
        this.showInvite.set(false);
        this.toastService.success(`Added ${user.email}.`);
      },
      error: (err) => this.toastService.error(extractServerErrorMessage(err, "Couldn't create user. Please try again.")),
    });
  }

  startEditRoles(user: AppUser): void {
    this.editingRolesFor.set(user.userId);
    // Set the first role if available, otherwise empty string
    this.editingRole.set(user.roleList.length > 0 ? user.roleList[0] : '');
    this.editingFirstName.set(user.firstName);
    this.editingLastName.set(user.lastName);
  }

  setEditingRole(roleId: string): void {
    this.editingRole.set(roleId);
  }

  /** Updates user name and role through PUT /users/{id} (UpdateUserAccountModel). */
  saveRoles(user: AppUser): void {
    if (this.saving()) {
      return;
    }
    this.saving.set(true);
    const roleList = this.editingRole() ? [this.editingRole()] : [];
    this.userService
      .update(user.userId, {
        firstName: this.editingFirstName(),
        lastName: this.editingLastName(),
        isActive: user.isActive,
        roleList,
      })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (updated) => {
          this.users.update((users) => users.map((u) => (u.userId === updated.userId ? updated : u)));
          this.editingRolesFor.set(null);
          this.toastService.success('User updated.');
        },
        error: (err) => this.toastService.error(extractServerErrorMessage(err, "Couldn't update user. Please try again.")),
      });
  }

  cancelEditRoles(): void {
    this.editingRolesFor.set(null);
  }
}
