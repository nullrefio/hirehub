import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CompensationPeriodConstants } from '../../api/models/compensation-period-constants';

export interface PublicJobModel {
  id: string;
  title: string;
  location: string | null;
  postedAt: string | null;
  /** Job-board fields (free text, all optional). */
  specialty?: string | null;
  facility?: string | null;
  summary?: string | null;
  employmentType?: string | null;
  startDate?: string | null;
  durationWeeks?: number | null;
  shift?: string | null;
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
  /** Set for a job an integration client owns: candidates apply THERE (never through HireHub's form). */
  externalUrl?: string | null;
  /** The owning client's source label, for "Apply on {label}". */
  externalSourceLabel?: string | null;
}

export interface PublicJobDetailModel {
  id: string;
  title: string;
  location: string | null;
  description: string | null;
  postedAt: string | null;
  /** Job-board fields (free text, all optional). */
  specialty?: string | null;
  facility?: string | null;
  summary?: string | null;
  employmentType?: string | null;
  startDate?: string | null;
  durationWeeks?: number | null;
  shift?: string | null;
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
  externalUrl?: string | null;
  externalSourceLabel?: string | null;
}

export interface PublicCompanyModel {
  name: string;
  website: string | null;
  logoUrl: string | null;
  primaryColorHex: string | null;
  headline: string | null;
  careerSiteDescription: string | null;
}

/**
 * Calls the anonymous public career-site endpoints (RestApi's
 * PublicCareerSiteController, resolved per-tenant by PublicTenantResolutionMiddleware
 * from the :tenantSlug in the URL — no auth token is ever attached to these calls).
 */
@Injectable({ providedIn: 'root' })
export class CareersService {
  private readonly http = inject(HttpClient);

  /** Wrapped server-side in a ListItemsModel ({ items: [...] }) — confirmed against
   * swagger.json (PublicJobModelListItemsModel). Previously un-unwrapped (2026-09-24
   * cross-cutting fix, see AGENTS.md/PROGRESS.md). */
  listJobs(tenantSlug: string): Observable<PublicJobModel[]> {
    return this.http
      .get<{ items: PublicJobModel[] }>(`${environment.apiBaseUrl}/public/${tenantSlug}/jobs`)
      .pipe(map((r) => r.items));
  }

  getJob(tenantSlug: string, jobId: string): Observable<PublicJobDetailModel> {
    return this.http.get<PublicJobDetailModel>(
      `${environment.apiBaseUrl}/public/${tenantSlug}/jobs/${jobId}`,
    );
  }

  getCompany(tenantSlug: string): Observable<PublicCompanyModel> {
    return this.http.get<PublicCompanyModel>(
      `${environment.apiBaseUrl}/public/${tenantSlug}/company`,
    );
  }
}
