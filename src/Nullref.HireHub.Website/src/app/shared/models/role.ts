/** Matches RoleModel (…Features.Role.Models). Permissions is a list of PermissionConstants
 * enum values (numbers) — not modeled in detail on the frontend yet since nothing here edits
 * a role's permission set. */
export interface Role {
  id: string;
  name: string;
  permissions: number[];
  isEditable: boolean;
}
