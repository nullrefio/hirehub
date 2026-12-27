import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateIntegrationClientModel,
  IntegrationClientModel,
  UpdateIntegrationClientModel,
} from '../models/integration-client';

/** Routes (all [HasPermission(ManageCompanySettings)]): GET/POST /integration-clients,
 * PUT /integration-clients/{id}, POST /integration-clients/{id}/deactivate and /activate.
 * List is wrapped in a ListItemsModel (`{ items }`), unwrapped here. Create answers 409
 * (ProblemDetails `code: "slug_taken"`) when the slug exists. Nothing is cached. */
@Injectable({ providedIn: 'root' })
export class IntegrationClientService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/integration-clients`;

  list(): Observable<IntegrationClientModel[]> {
    return this.http.get<{ items: IntegrationClientModel[] }>(this.url).pipe(map((r) => r.items));
  }

  create(model: CreateIntegrationClientModel): Observable<IntegrationClientModel> {
    return this.http.post<IntegrationClientModel>(this.url, model);
  }

  update(id: string, model: UpdateIntegrationClientModel): Observable<IntegrationClientModel> {
    return this.http.put<IntegrationClientModel>(`${this.url}/${id}`, model);
  }

  deactivate(id: string): Observable<IntegrationClientModel> {
    return this.http.post<IntegrationClientModel>(`${this.url}/${id}/deactivate`, null);
  }

  activate(id: string): Observable<IntegrationClientModel> {
    return this.http.post<IntegrationClientModel>(`${this.url}/${id}/activate`, null);
  }
}
