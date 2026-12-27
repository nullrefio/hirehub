import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiTokenModel, CreateApiTokenModel, CreatedApiTokenModel } from '../models/api-token';

/** Real routes (all [HasPermission(ManageCompanySettings)]): GET/POST /api-tokens,
 * DELETE /api-tokens/{id} (204, 404 when missing). List is wrapped in a ListItemsModel
 * (`{ items }`), unwrapped here. The plaintext token in the create response is handed to the
 * caller only; this service deliberately caches nothing. */
@Injectable({ providedIn: 'root' })
export class ApiTokenService {
  private readonly http = inject(HttpClient);

  list(): Observable<ApiTokenModel[]> {
    return this.http
      .get<{ items: ApiTokenModel[] }>(`${environment.apiBaseUrl}/api-tokens`)
      .pipe(map((r) => r.items));
  }

  create(model: CreateApiTokenModel): Observable<CreatedApiTokenModel> {
    return this.http.post<CreatedApiTokenModel>(`${environment.apiBaseUrl}/api-tokens`, model);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/api-tokens/${id}`);
  }
}
