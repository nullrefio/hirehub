import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { GhostedTicket } from '../../shared/models/ticket';
import { AuthService } from '../../core/auth/auth.service';
import { Permission } from '../../core/auth/auth.models';
import { CompanyService } from '../admin/company/company.service';
import { TicketService } from '../board/ticket.service';
import { SkeletonTableComponent } from '../../shared/components/skeleton/skeleton-table';
import { CardComponent } from '../../shared/components/card/card';
import { HintComponent } from '../../shared/components/hint/hint';
import { usePageTour } from '../../shared/tours';
import { GHOSTED_TOUR } from './ghosted.tour';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/**
 * "Ghosted candidates" worklist (Website/AGENTS.md Chunk 13 design notes; backend already
 * shipped in Chunk 13 as GET /tickets/ghosted). Gated at the route level by
 * Permission.ViewCandidates (app.routes.ts).
 *
 * Each row links to `/board`, not to that specific ticket's card: this app has no
 * deep-link-to-ticket route yet (confirmed still true as of Website/AGENTS.md's Chunk 18
 * design notes, which flags the same gap for the SLA-digest email link) — building that is a
 * materially bigger, unrelated change to the already-shipped BoardComponent, out of scope here.
 */
@Component({
  selector: 'app-ghosted',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, RouterLink, CardComponent, SkeletonTableComponent],
  templateUrl: './ghosted.html',
  styleUrl: './ghosted.scss',
})
export class GhostedComponent {
  private readonly ticketService = inject(TicketService);
  private readonly companyService = inject(CompanyService);
  private readonly authService = inject(AuthService);

  readonly tickets = signal<GhostedTicket[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  /** Company.guaranteedOutcomeNotificationEnabled. GET /tickets/ghosted returns items: [] both
   * when nothing is ghosted right now AND when this feature is off, so the empty state reads
   * this flag to tell the two apart rather than showing a misleading "all clear" message when
   * the feature was simply never turned on. */
  readonly featureEnabled = signal(false);

  constructor() {
    usePageTour(GHOSTED_TOUR);
    this.ticketService
      .getGhosted()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<GhostedTicket[]>([]);
        }),
      )
      .subscribe((tickets) => {
        this.tickets.set(tickets);
        this.loading.set(false);
      });

    // GET /company needs ManageCompanySettings; without it the call would only 403, so skip it.
    if (this.authService.hasPermission(Permission.ManageCompanySettings)) {
      this.companyService
        .get()
        .pipe(catchError(() => of(null)))
        .subscribe((company) => {
          if (company) {
            this.featureEnabled.set(company.guaranteedOutcomeNotificationEnabled);
          }
        });
    }
  }
}
