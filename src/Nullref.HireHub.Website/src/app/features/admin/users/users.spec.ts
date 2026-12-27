import { TestBed } from '@angular/core/testing';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { AppUser } from '../../../shared/models/user';
import { ToastService } from '../../../shared/notifications/toast.service';
import { RoleService } from './role.service';
import { UserService } from './user.service';
import { UsersComponent } from './users';

describe('UsersComponent', () => {
  const u1: AppUser = {
    userId: 'u1',
    email: 'a@x.io',
    firstName: 'Ann',
    lastName: 'Lee',
    isActive: true,
    roleList: ['r1'],
  };
  const u2: AppUser = { ...u1, userId: 'u2', email: 'b@x.io', roleList: [] };
  const roles = [
    { id: 'r1', name: 'Admin' },
    { id: 'r2', name: 'Recruiter' },
  ];
  const userSvc = { list: vi.fn(), create: vi.fn(), update: vi.fn() };
  const roleSvc = { list: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<UsersComponent>>;

  function create(): UsersComponent {
    TestBed.configureTestingModule({
      imports: [UsersComponent],
      providers: [
        { provide: UserService, useValue: userSvc },
        { provide: RoleService, useValue: roleSvc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(UsersComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const fillValid = (c: UsersComponent) =>
    c.inviteForm.setValue({ email: 'n@x.io', firstName: 'New', lastName: 'User', password: 'password123', role: 'r1' });

  beforeEach(() => {
    userSvc.list.mockReset().mockReturnValue(of([u1, u2]));
    userSvc.create.mockReset();
    userSvc.update.mockReset();
    roleSvc.list.mockReset().mockReturnValue(of(roles));
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads users and roles', () => {
    const c = create();
    expect(c.users()).toEqual([u1, u2]);
    expect(c.roles()).toEqual(roles);
  });

  it('degrades to empty lists on load failures', () => {
    userSvc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    roleSvc.list.mockReturnValue(throwError(() => ({ status: 403 })));
    const c = create();
    expect(c.users()).toEqual([]);
    expect(c.roles()).toEqual([]);
  });

  it('roleName falls back to the id, and rolesLabel joins names or shows an em dash', () => {
    const c = create();
    expect(c.roleName('r1')).toBe('Admin');
    expect(c.roleName('zzz')).toBe('zzz');
    expect(c.rolesLabel({ ...u1, roleList: ['r1', 'r2'] })).toBe('Admin, Recruiter');
    expect(c.rolesLabel(u2)).toBe('—');
  });

  it('setEditingRole keeps a single role', () => {
    const c = create();
    c.setEditingRole('r1');
    c.setEditingRole('r2');
    expect(c.editingRole()).toBe('r2');
  });

  it('invite validates email, required names and a password of 10+ characters with a letter and a number', () => {
    const c = create();
    c.inviteForm.setValue({ email: 'nope', firstName: 'A', lastName: 'B', password: 'password123', role: 'r1' });
    c.invite();
    c.inviteForm.setValue({ email: 'a@b.io', firstName: 'A', lastName: 'B', password: 'short', role: 'r1' });
    c.invite();
    c.inviteForm.setValue({ email: 'a@b.io', firstName: 'A', lastName: 'B', password: 'passwordonly', role: 'r1' });
    c.invite();
    c.inviteForm.setValue({ email: 'a@b.io', firstName: '', lastName: 'B', password: 'password123', role: 'r1' });
    c.invite();
    expect(userSvc.create).not.toHaveBeenCalled();
    expect(c.inviteForm.touched).toBe(true);
  });

  it('invite creates the user with selected roles, then resets the form', () => {
    const created: AppUser = { ...u1, userId: 'u3', email: 'n@x.io' };
    userSvc.create.mockReturnValue(of(created));
    const c = create();
    fillValid(c);
    c.inviteForm.controls.role.setValue('r2');
    c.invite();
    expect(userSvc.create).toHaveBeenCalledWith({
      email: 'n@x.io',
      firstName: 'New',
      lastName: 'User',
      password: 'password123',
      roleList: ['r2'],
    });
    expect(c.users()).toEqual([u1, u2, created]);
    expect(c.inviteForm.getRawValue()).toEqual({ email: '', firstName: '', lastName: '', password: '', role: '' });
    expect(toast.success).toHaveBeenCalledWith('Added n@x.io.');
  });

  it('invite keeps the form and roles when creation fails', () => {
    userSvc.create.mockReturnValue(throwError(() => ({ status: 409 })));
    const c = create();
    fillValid(c);
    c.inviteForm.controls.role.setValue('r1');
    c.invite();
    expect(toast.error).toHaveBeenCalledWith("Couldn't create user. Please try again.");
    expect(c.users()).toEqual([u1, u2]);
    expect(c.inviteForm.getRawValue().email).toBe('n@x.io');
    expect(c.inviteForm.getRawValue().role).toBe('r1');
  });

  it('startEditRoles seeds from the user, and edits do not mutate the user', () => {
    const c = create();
    c.startEditRoles(u1);
    expect(c.editingRolesFor()).toBe('u1');
    expect(c.editingRole()).toBe('r1');
    c.setEditingRole('r2');
    expect(c.editingRole()).toBe('r2');
    expect(u1.roleList).toEqual(['r1']);
  });

  it('cancelEditRoles clears the editing user', () => {
    const c = create();
    c.startEditRoles(u1);
    c.cancelEditRoles();
    expect(c.editingRolesFor()).toBeNull();
  });

  it('saveRoles sends the existing profile fields plus the new roles', () => {
    const updated = { ...u1, roleList: ['r2'] };
    userSvc.update.mockReturnValue(of(updated));
    const c = create();
    c.startEditRoles(u1);
    c.setEditingRole('r2');
    c.saveRoles(u1);
    expect(userSvc.update).toHaveBeenCalledWith('u1', {
      firstName: 'Ann',
      lastName: 'Lee',
      isActive: true,
      roleList: ['r2'],
    });
    expect(c.users()).toEqual([updated, u2]);
    expect(c.editingRolesFor()).toBeNull();
    expect(toast.success).toHaveBeenCalledWith('User updated.');
  });

  it('saveRoles keeps edit mode open when the update fails', () => {
    userSvc.update.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.startEditRoles(u1);
    c.saveRoles(u1);
    expect(toast.error).toHaveBeenCalledWith("Couldn't update user. Please try again.");
    expect(c.editingRolesFor()).toBe('u1');
    expect(c.users()).toEqual([u1, u2]);
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    userSvc.list.mockReturnValue(NEVER);
    roleSvc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-table')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No users yet.');
  });

  describe('double submit', () => {
    it('invite ignores a second submit while the first is in flight', () => {
      const pending = new Subject<unknown>();
      userSvc.create.mockReturnValue(pending);
      const c = create();
      c.startInvite();
      fillValid(c);
      c.invite();
      c.invite();
      expect(userSvc.create).toHaveBeenCalledTimes(1);
      expect(c.saving()).toBe(true);
      fixture.detectChanges();
      const btn = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('form button[type="submit"]');
      expect(btn?.disabled).toBe(true);
      pending.error({ status: 500 });
      expect(c.saving()).toBe(false);
    });

    it('saveRoles ignores a second save while the first is in flight', () => {
      const pending = new Subject<unknown>();
      userSvc.update.mockReturnValue(pending);
      const c = create();
      c.saveRoles(u1);
      c.saveRoles(u1);
      expect(userSvc.update).toHaveBeenCalledTimes(1);
      pending.error({ status: 500 });
      expect(c.saving()).toBe(false);
    });
  });

  describe('error feedback', () => {
    it('invite surfaces the server message when creation fails', () => {
      userSvc.create.mockReturnValue(
        throwError(() => ({ status: 409, error: { message: 'A user with this email already exists.' } })),
      );
      const c = create();
      fillValid(c);
      c.invite();
      expect(toast.error).toHaveBeenCalledWith('A user with this email already exists.');
    });

    it('saveRoles surfaces the server message when the update fails', () => {
      userSvc.update.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Role not found.' } })));
      const c = create();
      c.startEditRoles(u1);
      c.saveRoles(u1);
      expect(toast.error).toHaveBeenCalledWith('Role not found.');
    });

    it('an invalid submit marks every field touched, shows each message and makes no API call', () => {
      const c = create();
      c.startInvite();
      fixture.detectChanges();
      c.invite();
      fixture.detectChanges();

      expect(userSvc.create).not.toHaveBeenCalled();
      for (const control of Object.values(c.inviteForm.controls)) {
        expect(control.touched).toBe(true);
      }
      const errors = Array.from(
        (fixture.nativeElement as HTMLElement).querySelectorAll('.form-field__error'),
      ).map((e) => e.textContent?.trim());
      expect(errors).toEqual([
        'First name is required.',
        'Last name is required.',
        'Email is required.',
        'Temporary password is required.',
        'A role is required.',
      ]);
    });

    it('fieldError explains an invalid email and a weak password', () => {
      const c = create();
      c.inviteForm.setValue({ email: 'nope', firstName: 'A', lastName: 'B', password: 'short', role: 'r1' });
      c.inviteForm.markAllAsTouched();
      expect(c.fieldError('email')).toBe('Enter a valid email address.');
      expect(c.fieldError('password')).toBe('At least 10 characters, with a letter and a number.');
      expect(c.fieldError('firstName')).toBeNull();
    });
  });
});
