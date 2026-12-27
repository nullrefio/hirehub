import { Component, computed, inject, input, output, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ClientScorecardListModel } from '../../../../api/models/client-scorecard-list-model';
import { CardComponent } from '../../../../shared/components/card/card';
import { QuadrantChartComponent } from '../../../../shared/components/charts/quadrant-chart/quadrant-chart';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { ExportParams } from '../../../../shared/utils/csv-export';
import { TIE_RULE, buildQuadrant, describeQuadrant, leftOutText } from './client-quadrant-model';

/**
 * Chunk 65b: the Owner tab's "Which clients are worth the effort?" card. The tab loads the client scorecard list and passes it in with its loading and error state; the card plots it (effort against GP per start, or
 * against starts without ViewRates), says in words which clients are left out and why, and offers the same numbers as a table and the existing `client-scorecards` CSV. Enter on a bubble opens the client.
 */
@Component({
  selector: 'app-client-quadrant-section',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent, QuadrantChartComponent],
  templateUrl: './client-quadrant-section.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss'],
})
export class ClientQuadrantSectionComponent {
  private readonly router = inject(Router);

  readonly report = input<ClientScorecardListModel | null>(null);
  readonly canViewRates = input(false);
  readonly loading = input(false);
  readonly error = input<string | null>(null);
  readonly retry = output<void>();

  readonly showTable = signal(false);
  readonly tieRule = TIE_RULE;

  readonly quadrant = computed(() => {
    const r = this.report();
    return r ? buildQuadrant(r, this.canViewRates()) : null;
  });
  readonly summary = computed(() => {
    const q = this.quadrant();
    return q ? describeQuadrant(q) : '';
  });
  readonly leftOut = computed(() => (this.quadrant()?.leftOut ?? []).map((l) => ({ key: l.key, text: leftOutText(l) })));

  exportParams(): ExportParams {
    const r = this.report();
    return { Report: 'client-scorecards', From: r?.from, To: r?.to };
  }

  open(href: string): void {
    void this.router.navigateByUrl(href);
  }
}
