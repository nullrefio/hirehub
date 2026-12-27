import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { PendingApprovalOffer } from '../../shared/models/offer';
import { TicketService } from '../board/ticket.service';
import { SkeletonTableComponent } from '../../shared/components/skeleton/skeleton-table';
import { CardComponent } from '../../shared/components/card/card';
import { HintComponent } from '../../shared/components/hint/hint';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/**
 * Tenant-wide "Offer approvals" worklist (staff-facing follow-up to Chunk 11B's own
 * offer-builder/status-timeline piece, 2026-09-25; TIER0-CHUNK11B-SPEC.md §7). Reads
 * GET /tickets/pending-approval-offers -- every Offer currently PendingApproval across every job
 * the caller can see, enriched with candidate/job context so an approver doesn't have to open
 * each ticket individually. Gated at the route level by Permission.ApproveOffer (app.routes.ts).
 *
 * Each row links to `/tickets/{ticketId}` (BoardComponent auto-opens that ticket's detail panel
 * for it, see app.routes.ts's own comment on that route), not to `/board` alone -- unlike
 * ghosted.ts's own worklist, which predates that deep-link route and still links to the bare
 * board.
 */
@Component({
  selector: 'app-approvals',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, RouterLink, DatePipe, CardComponent, SkeletonTableComponent],
  templateUrl: './approvals.html',
  styleUrl: './approvals.scss',
})
export class ApprovalsComponent {
  private readonly ticketService = inject(TicketService);

  readonly offers = signal<PendingApprovalOffer[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);

  constructor() {
    this.ticketService
      .getPendingApprovalOffers()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<PendingApprovalOffer[]>([]);
        }),
      )
      .subscribe((offers) => {
        this.offers.set(offers);
        this.loading.set(false);
      });
  }

  /** "Hidden" for a caller without Permission.ViewCompensation (server masks both fields to
   * null for them) -- never "$null"/"$0", which would misread as a real, entered value. Same
   * masking-display rule ticket-detail.ts's own compensationDisplay() applies to a single
   * Offer. */
  compensationDisplay(offer: PendingApprovalOffer): string {
    if (offer.compensationAmount === null || offer.compensationCurrency === null) {
      return 'Hidden';
    }
    return `${offer.compensationCurrency} ${offer.compensationAmount.toLocaleString()}`;
  }
}
