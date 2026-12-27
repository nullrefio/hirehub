import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { Role } from '../../../shared/models/role';

/** Real route: GET /roles (RoleController) — tenant's assignable role list. */
@Injectable({ providedIn: 'root' })
export class RoleService {
  private readonly http = inject(HttpClient);

  /** Wrapped server-side in a ListItemsModel ({ items: [...] }) — confirmed against
   * swagger.json (RoleModelListItemsModel). Previously un-unwrapped (2026-09-24
   * cross-cutting fix, see AGENTS.md/PROGRESS.md). */
  list(): Observable<Role[]> {
    return this.http
      .get<{ items: Role[] }>(`${environment.apiBaseUrl}/roles`)
      .pipe(map((r) => r.items));
  }
}
