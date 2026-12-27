import { Component, computed, inject, signal } from '@angular/core';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { HeatGridComponent } from '../../../shared/components/charts/heat-grid/heat-grid';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { CrossTabReportModel } from '../../../api/models/cross-tab-report-model';
import { isoDay } from '../flow/date-range';
import {
  CROSS_TAB_DEFAULT,
  CROSS_TAB_DEFAULT_RANGE,
  CROSS_TAB_DIMENSIONS,
  CROSS_TAB_PRESETS,
  CROSS_TAB_RANGES,
  CrossTabRange,
  buildCrossTabGrid,
  buildCrossTabTable,
  changeDimension,
  crossTabNotes,
  describeCrossTab,
  dimensionLabel,
  groupByOf,
  presetFor,
  trailingRange,
} from './cross-tab-model';

/** How the counts are shown. */
export type CrossTabView = 'grid' | 'table';

/**
 * Chunk 63a "Cross-tab" tab: "How do two things split my applications?" Any two of specialty, state, facility, client, recruiter, stage and source, as a count table with row and column totals and a heat shading (the shared heat grid; the
 * printed number is the real value, the shade only a hint). Presets for the two usual questions (Specialty x State, Recruiter x Stage). A cell, row total or column total under five prints "<5", and a range with fewer than five
 * applications shows only that count. Applications are counted by the day they arrived and placed by what is true of them and their job now.
 */
@Component({
  selector: 'app-cross-tab-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, HeatGridComponent, ExportCsvButtonComponent],
  templateUrl: './cross-tab-report.html',
  styleUrls: ['../flow/flow-shared.scss', './cross-tab-report.scss'],
})
export class CrossTabReportComponent {
  private readonly analytics = inject(AnalyticsService);

  readonly dimensions = CROSS_TAB_DIMENSIONS;
  readonly presets = CROSS_TAB_PRESETS;
  readonly ranges = CROSS_TAB_RANGES;

  readonly rowDimension = signal(CROSS_TAB_DEFAULT.rows);
  readonly columnDimension = signal(CROSS_TAB_DEFAULT.columns);
  readonly range = signal<CrossTabRange>(CROSS_TAB_DEFAULT_RANGE);
  readonly view = signal<CrossTabView>('grid');
  readonly report = signal<CrossTabReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly activePreset = computed(() => presetFor(this.rowDimension(), this.columnDimension()));
  readonly grid = computed(() => {
    const r = this.report();
    return r && !r.isSuppressed ? buildCrossTabGrid(r) : null;
  });
  readonly table = computed(() => {
    const r = this.report();
    return r && !r.isSuppressed ? buildCrossTabTable(r) : null;
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeCrossTab(r) : '';
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? crossTabNotes(r) : [];
  });
  readonly rowLabel = computed(() => dimensionLabel(this.rowDimension()));
  readonly columnLabel = computed(() => dimensionLabel(this.columnDimension()));

  private requestId = 0;

  constructor() {
    this.load();
  }

  /** The query of the CSV export: the pair and range on screen. */
  exportParams(): ExportParams {
    const range = trailingRange(isoDay(new Date()), this.range());
    return { Report: 'cross-tab', GroupBy: groupByOf(this.rowDimension(), this.columnDimension()), From: range.from, To: range.to };
  }

  load(): void {
    const id = ++this.requestId;
    const range = trailingRange(isoDay(new Date()), this.range());
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsCrossTabGet({ from: range.from, to: range.to, groupBy: groupByOf(this.rowDimension(), this.columnDimension()) }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('The cross-tab could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  choosePreset(id: string): void {
    const preset = CROSS_TAB_PRESETS.find((p) => p.id === id);
    if (!preset || (preset.rows === this.rowDimension() && preset.columns === this.columnDimension())) return;
    this.rowDimension.set(preset.rows);
    this.columnDimension.set(preset.columns);
    this.load();
  }

  chooseDimension(side: 'rows' | 'columns', value: string): void {
    const next = changeDimension(this.rowDimension(), this.columnDimension(), side, value);
    if (next.rows === this.rowDimension() && next.columns === this.columnDimension()) return;
    this.rowDimension.set(next.rows);
    this.columnDimension.set(next.columns);
    this.load();
  }

  /** Swap rows and columns. */
  swap(): void {
    this.chooseDimension('rows', this.columnDimension());
  }

  setRange(days: CrossTabRange): void {
    if (days === this.range()) return;
    this.range.set(days);
    this.load();
  }

  setView(view: CrossTabView): void {
    this.view.set(view);
  }
}
