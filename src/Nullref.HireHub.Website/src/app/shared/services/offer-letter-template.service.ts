import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { OfferLetterTemplate, SaveOfferLetterTemplatePayload } from '../models/offer-letter-template';

/** Real routes (OfferLetterTemplateController, TIER0-CHUNK11B-SPEC.md §7), all
 * [HasPermission(ExtendOffer)] — note this is a different gate than Chunk 9's
 * EmailTemplateController precedent (ManageOutcomeReasons): GET/POST /offer-letter-templates,
 * GET/PUT/DELETE /offer-letter-templates/{id}. */
@Injectable({ providedIn: 'root' })
export class OfferLetterTemplateService {
  private readonly http = inject(HttpClient);

  /** GET /offer-letter-templates. Wrapped server-side in a ListItemsModel ({ items: [...] }),
   * unwrapped here to a plain array, matching this app's other list-endpoint services. */
  list(): Observable<OfferLetterTemplate[]> {
    return this.http
      .get<{ items: OfferLetterTemplate[] }>(`${environment.apiBaseUrl}/offer-letter-templates`)
      .pipe(map((r) => r.items));
  }

  get(id: string): Observable<OfferLetterTemplate> {
    return this.http.get<OfferLetterTemplate>(`${environment.apiBaseUrl}/offer-letter-templates/${id}`);
  }

  create(payload: SaveOfferLetterTemplatePayload): Observable<OfferLetterTemplate> {
    return this.http.post<OfferLetterTemplate>(`${environment.apiBaseUrl}/offer-letter-templates`, payload);
  }

  update(id: string, payload: SaveOfferLetterTemplatePayload): Observable<OfferLetterTemplate> {
    return this.http.put<OfferLetterTemplate>(`${environment.apiBaseUrl}/offer-letter-templates/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/offer-letter-templates/${id}`);
  }
}
