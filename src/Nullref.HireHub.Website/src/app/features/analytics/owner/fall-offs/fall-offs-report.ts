import { Component, computed, inject, signal } from '@angular/core';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { FallOffReportModel } from '../../../../api/models/fall-off-report-model';
import { CardComponent } from '../../../../shared/components/card/card';
import { KpiTileComponent } from '../../../../shared/components/charts/kpi-tile/kpi-tile';
import { StackedBarChartComponent } from '../../../../shared/components/charts/stacked-bar-chart/stacked-bar-chart';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { ExportParams } from '../../../../shared/utils/csv-export';
import {
  FALL_OFF_DEFAULT_GROUP,
  FALL_OFF_GROUP_CHOICES,
  FallOffGroupBy,
  buildFallOffGroupTable,
  buildFallOffMonthRows,
  buildFallOffPartyChart,
  buildFallOffReasonRows,
  buildFallOffTile,
  describeFallOffs,
  fallOffNotes,
  rangeText,
} from './fall-offs-model';

/**
 * Chunk 67a: the Owner tab's "Fall-offs" section, "How many placements fall off, who calls them off and why?" A fall-off is a placement cancelled before it started or ended early; the rate is fall-offs over the
 * placements due to start in the last 12 months. It shows a KPI tile (the rate, with a 12-month sparkline where a withheld month is a gap), a stacked bar of who called it off before and during the placement (press a bar to
 * filter the party x reason table), the server's one-sentence summary, and a table by recruiter, client or specialty chosen with a real select. Every table is in the page (under "Data tables"), nothing is hidden behind a script,
 * and both CSV buttons export the same numbers. Anything the server withheld for a small sample is written `<5`. The section loads itself and ignores a slow answer to an earlier request.
 */
@Component({
  selector: 'app-fall-offs-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent, KpiTileComponent, StackedBarChartComponent],
  templateUrl: './fall-offs-report.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss', './fall-offs-report.scss'],
})
export class FallOffsReportComponent {
  private readonly analytics = inject(AnalyticsService);

  readonly groupChoices = FALL_OFF_GROUP_CHOICES;
  readonly groupBy = signal<FallOffGroupBy>(FALL_OFF_DEFAULT_GROUP);
  readonly report = signal<FallOffReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  /** The party whose bar was pressed (the table below lists only its reasons), or null for all. */
  readonly selectedParty = signal<string | null>(null);

  readonly tile = computed(() => {
    const r = this.report();
    return r ? buildFallOffTile(r) : null;
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeFallOffs(r) : '';
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? fallOffNotes(r) : [];
  });
  readonly partyChart = computed(() => {
    const r = this.report();
    return r ? buildFallOffPartyChart(r) : null;
  });
  readonly reasonRows = computed(() => {
    const r = this.report();
    return r ? buildFallOffReasonRows(r, this.selectedParty()) : [];
  });
  readonly groupTable = computed(() => {
    const r = this.report();
    return r ? buildFallOffGroupTable(r) : null;
  });
  readonly monthRows = computed(() => {
    const r = this.report();
    return r ? buildFallOffMonthRows(r) : [];
  });
  readonly range = computed(() => {
    const r = this.report();
    return r ? rangeText(r.from, r.to) : '';
  });

  private requestId = 0;

  constructor() {
    this.load();
  }

  /** The query of both CSVs: the range the report came back with and the grouping on screen, so the file matches the page. */
  exportParams(report: 'fall-offs' | 'fall-off-reasons'): ExportParams {
    const r = this.report();
    return { Report: report, GroupBy: this.groupBy(), From: r?.from, To: r?.to };
  }

  setGroup(value: string): void {
    const group = FALL_OFF_GROUP_CHOICES.find((c) => c.value === value)?.value;
    if (!group || group === this.groupBy()) return;
    this.groupBy.set(group);
    this.load();
  }

  selectParty(key: string | null): void {
    this.selectedParty.set(key);
  }

  load(): void {
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsFallOffsGet({ groupBy: this.groupBy() }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.selectedParty.set(null);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('Fall-offs could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }
}
