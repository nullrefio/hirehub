import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { AppUser, CreateUserPayload, UpdateUserPayload, UserDirectoryEntry } from '../../../shared/models/user';

/** Real routes (UserAccountController): GET /users, GET /users/{id}, POST /users (not
 * /users/invite), PUT /users/{id} (also how role assignment happens — there is no
 * /users/{id}/roles endpoint). */
@Injectable({ providedIn: 'root' })
export class UserService {
  private readonly http = inject(HttpClient);

  /** Wrapped server-side in a ListItemsModel ({ items: [...] }) — confirmed against
   * swagger.json (UserAccountModelListItemsModel). Previously un-unwrapped (2026-09-24
   * cross-cutting fix, see AGENTS.md/PROGRESS.md). */
  list(): Observable<AppUser[]> {
    return this.http
      .get<{ items: AppUser[] }>(`${environment.apiBaseUrl}/users`)
      .pipe(map((r) => r.items));
  }

  get(id: string): Observable<AppUser> {
    return this.http.get<AppUser>(`${environment.apiBaseUrl}/users/${id}`);
  }

  create(payload: CreateUserPayload): Observable<AppUser> {
    return this.http.post<AppUser>(`${environment.apiBaseUrl}/users`, payload);
  }

  update(id: string, payload: UpdateUserPayload): Observable<AppUser> {
    return this.http.put<AppUser>(`${environment.apiBaseUrl}/users/${id}`, payload);
  }

  /** Minimal id/name lookup (GET /users/directory) — gated on ViewKanbanBoard, not
   * ManageUsers, so a plain board-capable recruiter can call this even without list()'s
   * permission. Used by TicketLookupService to resolve assignee display names. */
  listDirectory(): Observable<UserDirectoryEntry[]> {
    return this.http
      .get<{ items: UserDirectoryEntry[] }>(`${environment.apiBaseUrl}/users/directory`)
      .pipe(map((r) => r.items));
  }
}
