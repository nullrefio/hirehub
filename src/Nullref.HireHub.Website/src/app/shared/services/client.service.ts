import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ClientContactModel } from '../../api/models/client-contact-model';
import { ClientCredentialRequirementInputModel } from '../../api/models/client-credential-requirement-input-model';
import { ClientCredentialRequirementModel } from '../../api/models/client-credential-requirement-model';
import { ClientScorecardReportModel } from '../../api/models/client-scorecard-report-model';
import { ClientModel } from '../../api/models/client-model';
import { ClientModelPaginatedResponseModel } from '../../api/models/client-model-paginated-response-model';
import { FacilityModel } from '../../api/models/facility-model';
import { SaveClientContactModel } from '../../api/models/save-client-contact-model';
import { SaveClientModel } from '../../api/models/save-client-model';
import { SaveFacilityModel } from '../../api/models/save-facility-model';
import { SummaryModel } from '../../api/models/summary-model';

/**
 * Clients, their facilities and their business contacts (Chunk 57a), hand-written like the other services; the shapes are the generated models.
 * Reading needs only a signed-in staff user; every write needs ManageClients. Client contacts are business contacts, never candidates.
 */
@Injectable({ providedIn: 'root' })
export class ClientService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/clients`;

  /** A page of clients by name, each with its facility, open-job and active-placement counts. */
  list(options: { search?: string; includeInactive?: boolean; pageNumber?: number; pageSize?: number } = {}): Observable<ClientModelPaginatedResponseModel> {
    let params = new HttpParams().set('IncludeInactive', String(options.includeInactive ?? false));
    if (options.search?.trim()) params = params.set('Search', options.search.trim());
    if (options.pageNumber) params = params.set('PageNumber', options.pageNumber);
    if (options.pageSize) params = params.set('PageSize', options.pageSize);
    return this.http.get<ClientModelPaginatedResponseModel>(this.base, { params });
  }

  get(id: string): Observable<ClientModel> {
    return this.http.get<ClientModel>(`${this.base}/${id}`);
  }

  /** GET /clients/{id}/summary (Chunk 57b): the client's Summary tab - open jobs, live candidates by stage, placements, ending soon, required credentials and submittals still waiting. Limited to what the caller may see. */
  summary(id: string): Observable<SummaryModel> {
    return this.http.get<SummaryModel>(`${this.base}/${id}/summary`);
  }

  /** GET /clients/{id}/scorecard (Chunk 65a): the client's scorecard over `from`..`to` (the server defaults to the trailing 90 days) with the agency's figures beside it. Needs ViewAnalytics. */
  scorecard(id: string, from?: string, to?: string): Observable<ClientScorecardReportModel> {
    let params = new HttpParams();
    if (from) params = params.set('from', from);
    if (to) params = params.set('to', to);
    return this.http.get<ClientScorecardReportModel>(`${this.base}/${id}/scorecard`, { params });
  }

  create(model: SaveClientModel): Observable<ClientModel> {
    return this.http.post<ClientModel>(this.base, model);
  }

  update(id: string, model: SaveClientModel): Observable<ClientModel> {
    return this.http.put<ClientModel>(`${this.base}/${id}`, model);
  }

  /** Every client's facilities, grouped by client name then facility name: what the facility picker offers. Retired ones only when asked for. */
  allFacilities(includeInactive = false): Observable<FacilityModel[]> {
    const params = new HttpParams().set('includeInactive', String(includeInactive));
    return this.http.get<{ items: FacilityModel[] }>(`${this.base}/facilities`, { params }).pipe(map((r) => r.items));
  }

  facilities(clientId: string, includeInactive = false): Observable<FacilityModel[]> {
    const params = new HttpParams().set('includeInactive', String(includeInactive));
    return this.http.get<{ items: FacilityModel[] }>(`${this.base}/${clientId}/facilities`, { params }).pipe(map((r) => r.items));
  }

  createFacility(clientId: string, model: SaveFacilityModel): Observable<FacilityModel> {
    return this.http.post<FacilityModel>(`${this.base}/${clientId}/facilities`, model);
  }

  /** Save with isActive false to retire a facility; jobs and assignments already at it keep it. */
  updateFacility(clientId: string, facilityId: string, model: SaveFacilityModel): Observable<FacilityModel> {
    return this.http.put<FacilityModel>(`${this.base}/${clientId}/facilities/${facilityId}`, model);
  }

  contacts(clientId: string, includeInactive = false): Observable<ClientContactModel[]> {
    const params = new HttpParams().set('includeInactive', String(includeInactive));
    return this.http.get<{ items: ClientContactModel[] }>(`${this.base}/${clientId}/contacts`, { params }).pipe(map((r) => r.items));
  }

  createContact(clientId: string, model: SaveClientContactModel): Observable<ClientContactModel> {
    return this.http.post<ClientContactModel>(`${this.base}/${clientId}/contacts`, model);
  }

  updateContact(clientId: string, contactId: string, model: SaveClientContactModel): Observable<ClientContactModel> {
    return this.http.put<ClientContactModel>(`${this.base}/${clientId}/contacts/${contactId}`, model);
  }

  /** GET /clients/{id}/credential-requirements (Chunk 57c): what the client (no `facilityId`) and each of its facilities ask for, client-wide rows first. Any signed-in staff user may read it. */
  credentialRequirements(clientId: string): Observable<ClientCredentialRequirementModel[]> {
    return this.http.get<{ items: ClientCredentialRequirementModel[] }>(`${this.base}/${clientId}/credential-requirements`).pipe(map((r) => r.items));
  }

  /** PUT /clients/{id}/credential-requirements: replaces ONE scope (the client-wide set when `facilityId` is null, otherwise that facility's) and returns every requirement of the client. ManageClients. */
  replaceCredentialRequirements(clientId: string, facilityId: string | null, items: ClientCredentialRequirementInputModel[]): Observable<ClientCredentialRequirementModel[]> {
    return this.http.put<{ items: ClientCredentialRequirementModel[] }>(`${this.base}/${clientId}/credential-requirements`, { facilityId, items }).pipe(map((r) => r.items));
  }
}
