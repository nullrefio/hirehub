import { Component, computed, inject, signal } from '@angular/core';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { StackedBarChartComponent } from '../../../shared/components/charts/stacked-bar-chart/stacked-bar-chart';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { SpreadReportModel } from '../../../api/models/spread-report-model';
import { isoDay } from '../flow/date-range';
import {
  BAND_STYLE,
  SPREAD_DEFAULT_GROUP,
  SPREAD_DEFAULT_PRESET,
  SPREAD_GROUPS,
  SPREAD_PRESETS,
  SpreadGroupBy,
  SpreadPreset,
  SpreadRow,
  bandLabel,
  buildSpreadChart,
  buildSpreadRows,
  describeSpread,
  dollars,
  shareText,
  trailingRange,
} from './spread-model';

/**
 * Chunk 62a "Spread" tab (gross profit roll-up): "Where does the agency make money, and which deals are thin?" The weekly spread (margin per hour times guaranteed hours) of the
 * assignments that ran in the range, per client, facility or recruiter, as a stacked bar split into Thin, Healthy and Strong deals, with the same numbers in a table. A group of fewer than
 * five assignments shows only that count. The tab is offered only to a viewer who holds ViewRates (and the server refuses everyone else).
 */
@Component({
  selector: 'app-spread-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, StackedBarChartComponent, ExportCsvButtonComponent],
  templateUrl: './spread-report.html',
  styleUrls: ['../flow/flow-shared.scss', './spread-report.scss'],
})
export class SpreadReportComponent {
  private readonly analytics = inject(AnalyticsService);

  readonly presets = SPREAD_PRESETS;
  readonly groups = SPREAD_GROUPS;
  readonly bandStyle = BAND_STYLE;
  readonly preset = signal<SpreadPreset>(SPREAD_DEFAULT_PRESET);
  readonly groupBy = signal<SpreadGroupBy>(SPREAD_DEFAULT_GROUP);
  readonly report = signal<SpreadReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly chart = computed(() => {
    const r = this.report();
    return r ? buildSpreadChart(r) : null;
  });
  readonly rows = computed<SpreadRow[]>(() => {
    const r = this.report();
    return r ? buildSpreadRows(r) : [];
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeSpread(r) : '';
  });
  readonly groupLabel = computed(() => SPREAD_GROUPS.find((g) => g.id === this.groupBy())?.label ?? 'Group');
  readonly hasSuppressed = computed(() => this.rows().some((row) => row.suppressed));
  readonly hasUnassigned = computed(() => this.rows().some((row) => row.unassigned));
  readonly dollars = dollars;
  readonly shareText = shareText;
  readonly bandLabel = bandLabel;

  private requestId = 0;

  constructor() {
    this.load();
  }

  /** The query of the CSV export: the range and grouping on screen. */
  exportParams(): ExportParams {
    const range = trailingRange(isoDay(new Date()), this.preset());
    return { Report: 'spread', GroupBy: this.groupBy(), From: range.from, To: range.to };
  }

  load(): void {
    const id = ++this.requestId;
    const range = trailingRange(isoDay(new Date()), this.preset());
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsSpreadGet({ from: range.from, to: range.to, groupBy: this.groupBy() }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('The spread report could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  setPreset(days: SpreadPreset): void {
    if (days === this.preset()) return;
    this.preset.set(days);
    this.load();
  }

  setGroupBy(group: SpreadGroupBy): void {
    if (group === this.groupBy()) return;
    this.groupBy.set(group);
    this.load();
  }

  /** The count of a band for a row, a dash for a row that is withheld. */
  band(row: SpreadRow, index: number): string {
    return row.suppressed ? '—' : String(row.bandCounts[index] ?? 0);
  }
}
