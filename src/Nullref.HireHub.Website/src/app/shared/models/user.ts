/** Matches UserAccountModel (…Features.UserAccount.Models). RoleList is a list of Role.Id
 * guids, not role names — resolve to display names via RoleService/roles lookup. */
export interface AppUser {
  userId: string;
  email: string;
  firstName: string;
  lastName: string;
  isActive: boolean;
  roleList: string[];
}

/** Matches UserDirectoryEntryModel (GET /users/directory) — the minimal id/name shape used
 * to resolve assignee display names on the board, gated on ViewKanbanBoard rather than
 * ManageUsers. Deliberately never carries email/roleList/isActive like AppUser does. */
export interface UserDirectoryEntry {
  userId: string;
  firstName: string;
  lastName: string;
}

/** Body for POST /users (UserAccountController.Create — invites/creates a user in the
 * caller's tenant). */
export interface CreateUserPayload {
  email: string;
  firstName: string;
  lastName: string;
  password: string;
  roleList: string[];
}

/** Body for PUT /users/{id} — also how role assignment happens; there is no separate
 * /users/{id}/roles endpoint. Email/password are intentionally not editable here. */
export interface UpdateUserPayload {
  firstName: string;
  lastName: string;
  isActive: boolean;
  roleList: string[];
}
