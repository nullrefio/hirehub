import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CredentialTypeModel } from '../../api/models/credential-type-model';
import { JobCredentialRequirementInputModel } from '../../api/models/job-credential-requirement-input-model';
import { JobCredentialRequirementModel } from '../../api/models/job-credential-requirement-model';

/** The credentials a job asks candidates for (`jobs/{id}/credential-requirements`, ManageJobs to change). PUT replaces the whole
 * list, so an empty list clears it. Hand-written like the rest of the job calls; the generated client has the same routes. */
@Injectable({ providedIn: 'root' })
export class JobCredentialRequirementService {
  private readonly http = inject(HttpClient);

  /** The tenant's credential types a job can ask for (only the active ones are offered). */
  types(): Observable<CredentialTypeModel[]> {
    return this.http
      .get<{ items: CredentialTypeModel[] }>(`${environment.apiBaseUrl}/credential-types`)
      .pipe(map((r) => r.items.filter((t) => t.isActive)));
  }

  list(jobId: string): Observable<JobCredentialRequirementModel[]> {
    return this.http
      .get<{ items: JobCredentialRequirementModel[] }>(`${environment.apiBaseUrl}/jobs/${jobId}/credential-requirements`)
      .pipe(map((r) => r.items));
  }

  replace(jobId: string, items: JobCredentialRequirementInputModel[]): Observable<JobCredentialRequirementModel[]> {
    return this.http
      .put<{ items: JobCredentialRequirementModel[] }>(`${environment.apiBaseUrl}/jobs/${jobId}/credential-requirements`, { items })
      .pipe(map((r) => r.items));
  }
}
