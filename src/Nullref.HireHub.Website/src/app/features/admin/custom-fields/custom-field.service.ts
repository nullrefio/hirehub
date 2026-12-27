import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { CustomField } from '../../../shared/models/custom-field';

/** Real routes (CustomFieldController, Nullref.HireHub.RestApi.Controllers):
 * GET/POST /custom-fields, PUT/DELETE /custom-fields/{id}. */
@Injectable({ providedIn: 'root' })
export class CustomFieldService {
  private readonly http = inject(HttpClient);

  /** Wrapped server-side in a ListItemsModel ({ items: [...] }) — confirmed against
   * swagger.json (CustomFieldModelListItemsModel). Previously un-unwrapped (2026-09-24
   * cross-cutting fix, see AGENTS.md/PROGRESS.md). */
  list(): Observable<CustomField[]> {
    return this.http
      .get<{ items: CustomField[] }>(`${environment.apiBaseUrl}/custom-fields`)
      .pipe(map((r) => r.items));
  }

  /** Body = CreateCustomFieldModel { name, type, isRequired, displayOrder, ghostText }. */
  create(field: Omit<CustomField, 'id'>): Observable<CustomField> {
    return this.http.post<CustomField>(`${environment.apiBaseUrl}/custom-fields`, field);
  }

  /** Body = UpdateCustomFieldModel { name, isRequired, displayOrder, isConfidential, ghostText } —
   * Type is NOT editable server-side once a field exists, so it is not sent. isConfidential is
   * passed through unchanged (the server would otherwise reset it to false). */
  update(field: CustomField): Observable<CustomField> {
    const { name, isRequired, displayOrder } = field;
    return this.http.put<CustomField>(`${environment.apiBaseUrl}/custom-fields/${field.id}`, {
      name,
      isRequired,
      displayOrder,
      isConfidential: field.isConfidential ?? false,
      ghostText: field.ghostText ?? null,
    });
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/custom-fields/${id}`);
  }
}
