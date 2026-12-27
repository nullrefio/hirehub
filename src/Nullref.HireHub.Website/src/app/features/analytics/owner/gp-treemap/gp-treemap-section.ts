import { Component, computed, inject, input, output, signal } from '@angular/core';
import { Router } from '@angular/router';
import { GpConcentrationReportModel } from '../../../../api/models/gp-concentration-report-model';
import { CardComponent } from '../../../../shared/components/card/card';
import { TreemapComponent } from '../../../../shared/components/charts/treemap/treemap';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { ExportParams } from '../../../../shared/utils/csv-export';
import { buildConcentrationLayout, buildConcentrationTable, calloutText, concentrationNotes, describeConcentration, topThreeText } from './gp-treemap-model';

/**
 * Chunk 65b: the Owner tab's "Where the gross profit comes from" card, only for a viewer who holds ViewRates (the tab does not render it, or ask for it, otherwise). The tab loads the report; the card shows the
 * callout ("Top client = 41% of GP"), the treemap (client, then facility), notes, the same numbers as a table and the `gp-concentration` CSV. A withheld report shows the count and the reason instead of a chart.
 */
@Component({
  selector: 'app-gp-treemap-section',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent, TreemapComponent],
  templateUrl: './gp-treemap-section.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss'],
})
export class GpTreemapSectionComponent {
  private readonly router = inject(Router);

  readonly report = input<GpConcentrationReportModel | null>(null);
  readonly loading = input(false);
  readonly error = input<string | null>(null);
  readonly retry = output<void>();

  readonly showTable = signal(false);

  readonly layout = computed(() => buildConcentrationLayout(this.report()));
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeConcentration(r) : '';
  });
  readonly callout = computed(() => {
    const r = this.report();
    return r ? calloutText(r) : null;
  });
  readonly topThree = computed(() => {
    const r = this.report();
    return r ? topThreeText(r) : null;
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? concentrationNotes(r, this.layout()) : [];
  });
  readonly table = computed(() => {
    const r = this.report();
    return r ? buildConcentrationTable(r) : [];
  });

  exportParams(): ExportParams {
    const r = this.report();
    return { Report: 'gp-concentration', From: r?.from, To: r?.to };
  }

  open(href: string): void {
    void this.router.navigateByUrl(href);
  }
}
