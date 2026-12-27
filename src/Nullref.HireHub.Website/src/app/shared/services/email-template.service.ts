import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { EmailTemplate, SaveEmailTemplatePayload } from '../models/email-template';

/** Real routes (EmailTemplateController, TIER0-CHUNK9-SPEC.md §8), all
 * [HasPermission(ManageOutcomeReasons)]: GET/POST /email-templates, GET/PUT/DELETE
 * /email-templates/{id}. */
@Injectable({ providedIn: 'root' })
export class EmailTemplateService {
  private readonly http = inject(HttpClient);

  /** GET /email-templates. Wrapped server-side in a ListItemsModel ({ items: [...] }),
   * unwrapped here to a plain array, matching this app's other list-endpoint services. */
  list(): Observable<EmailTemplate[]> {
    return this.http
      .get<{ items: EmailTemplate[] }>(`${environment.apiBaseUrl}/email-templates`)
      .pipe(map((r) => r.items));
  }

  get(id: string): Observable<EmailTemplate> {
    return this.http.get<EmailTemplate>(`${environment.apiBaseUrl}/email-templates/${id}`);
  }

  create(payload: SaveEmailTemplatePayload): Observable<EmailTemplate> {
    return this.http.post<EmailTemplate>(`${environment.apiBaseUrl}/email-templates`, payload);
  }

  update(id: string, payload: SaveEmailTemplatePayload): Observable<EmailTemplate> {
    return this.http.put<EmailTemplate>(`${environment.apiBaseUrl}/email-templates/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/email-templates/${id}`);
  }
}
