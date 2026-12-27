import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SetupStatus } from '../models/setup';
import { StarterOptions, StarterSelection, StarterStepResult } from '../models/starter';

/** SetupController ([ManageCompanySettings]): GET /setup/status, plus the starter wizard's GET /setup/starter/options and
 * POST /setup/starter/steps/{step}. Not cached: the wizard and the board's "Getting started"
 * card both want the current state. The wizard's other calls are the company, pipeline and job services. */
@Injectable({ providedIn: 'root' })
export class SetupService {
  private readonly http = inject(HttpClient);

  status(): Observable<SetupStatus> {
    return this.http.get<SetupStatus>(`${environment.apiBaseUrl}/setup/status`);
  }

  /** The starter wizard's policies, extra roles and default-content groups (from the server's StarterCatalog). */
  starterOptions(): Observable<StarterOptions> {
    return this.http.get<StarterOptions>(`${environment.apiBaseUrl}/setup/starter/options`);
  }

  /** Runs ONE apply step. Every step skips rows that already exist, so re-running after a failure is safe. */
  applyStarterStep(step: string, selection: StarterSelection): Observable<StarterStepResult> {
    return this.http.post<StarterStepResult>(`${environment.apiBaseUrl}/setup/starter/steps/${encodeURIComponent(step)}`, selection);
  }
}
