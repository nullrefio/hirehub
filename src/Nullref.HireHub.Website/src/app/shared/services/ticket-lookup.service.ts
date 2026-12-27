import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, forkJoin, map, of, shareReplay, tap } from 'rxjs';
import { CandidateService } from './candidate.service';
import { JobService } from './job.service';
import { UserService } from '../../features/admin/users/user.service';
import { SessionCache } from '../../core/auth/session-cache';

export interface LookupOption {
  id: string;
  name: string;
}

/**
 * Ticket (TicketModel) carries only CandidateId/JobId/AssignedToUserId — no free-text
 * candidate/job name. This service resolves those foreign keys to human-readable display
 * names client-side, caching the join so the board and ticket-detail panel don't refetch
 * candidates/jobs/users per ticket. It also resolves a ticket's job to that job's pipeline id
 * (jobPipelineId below) — Ticket itself carries no pipelineId of its own.
 *
 * Users are fetched via GET /users/directory (ViewKanbanBoard-gated, not ManageUsers) so
 * any board-capable user can resolve names; the catchError fallback to an empty list is kept
 * as defense-in-depth (e.g. a future permission change), not because it's expected to fire
 * in the normal case anymore.
 */
@Injectable({ providedIn: 'root' })
export class TicketLookupService {
  private readonly candidateService = inject(CandidateService);
  private readonly jobService = inject(JobService);
  private readonly userService = inject(UserService);

  private readonly candidateNames = signal<Map<string, string>>(new Map());
  private readonly jobTitles = signal<Map<string, string>>(new Map());
  private readonly jobPipelineIds = signal<Map<string, string>>(new Map());
  private readonly userNames = signal<Map<string, string>>(new Map());

  private loaded$?: Observable<void>;
  /** Bumped by reset(); a load that started before a reset must not write its (stale) result. */
  private generation = 0;

  constructor() {
    inject(SessionCache).register(() => this.reset());
  }

  /** Drops every cached map and the cached load, so the next ensureLoaded() refetches. Called on
   * logout/login via SessionCache — the maps are tenant/user-scoped. */
  reset(): void {
    this.generation++;
    this.loaded$ = undefined;
    this.candidateNames.set(new Map());
    this.jobTitles.set(new Map());
    this.jobPipelineIds.set(new Map());
    this.userNames.set(new Map());
  }

  /** Loads (once, then cached) the candidate/job/user lookup maps. Subsequent calls replay
   * the same completed load rather than refetching. */
  ensureLoaded(): Observable<void> {
    if (!this.loaded$) {
      const generation = this.generation;
      let failed = false;
      this.loaded$ = forkJoin({
        candidates: this.candidateService
          .listAll()
          .pipe(
            catchError(() => {
              failed = true;
              return of({ items: [], totalItems: 0, pageNumber: 1, pageSize: 0, totalPages: 0 });
            }),
          ),
        jobs: this.jobService.list().pipe(
          catchError(() => {
            failed = true;
            return of([]);
          }),
        ),
        users: this.userService.listDirectory().pipe(
          catchError(() => {
            failed = true;
            return of([]);
          }),
        ),
      }).pipe(
        tap(({ candidates, jobs, users }) => {
          if (generation !== this.generation) return; // a reset happened mid-load: result is stale
          // A partial/failed load is used for this render but not cached, so the next call retries.
          if (failed) this.loaded$ = undefined;
          this.candidateNames.set(
            new Map(candidates.items.map((c) => [c.id, `${c.firstName} ${c.lastName}`.trim()])),
          );
          this.jobTitles.set(new Map(jobs.map((j) => [j.id, j.title])));
          this.jobPipelineIds.set(new Map(jobs.map((j) => [j.id, j.pipelineId])));
          this.userNames.set(
            new Map(users.map((u) => [u.userId, `${u.firstName} ${u.lastName}`.trim()])),
          );
        }),
        map(() => undefined),
        shareReplay(1),
      );
    }
    return this.loaded$;
  }

  candidateName(id: string): string {
    return this.candidateNames().get(id) ?? 'Unknown candidate';
  }

  jobTitle(id: string): string {
    return this.jobTitles().get(id) ?? 'Unknown role';
  }

  /** The pipeline a ticket's job belongs to — resolves Ticket.jobId -> Job.pipelineId, since
   * Ticket itself carries no pipelineId of its own. Undefined only while jobs are still
   * loading or for a job id this tenant's job list doesn't contain. */
  jobPipelineId(jobId: string): string | undefined {
    return this.jobPipelineIds().get(jobId);
  }

  userName(id: string): string | undefined {
    return this.userNames().get(id);
  }

  /** Assignable users for a dropdown, e.g. in the ticket detail panel. Empty when the
   * current user lacks permission to list users. */
  userOptions(): LookupOption[] {
    return [...this.userNames()].map(([id, name]) => ({ id, name }));
  }
}
