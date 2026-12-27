import { Component, computed, inject, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { SankeyChartComponent } from '../../../shared/components/charts/sankey-chart/sankey-chart';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { SourceYieldReportModel } from '../../../api/models/source-yield-report-model';
import { isoDay } from '../flow/date-range';
import {
  YIELD_DEFAULT_RANGE_DAYS,
  YIELD_MAX_RANGE_DAYS,
  YieldRow,
  buildYieldInput,
  buildYieldRows,
  describeYield,
  rateText,
  trailingRange,
  validateYieldRange,
} from './source-yield-model';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import { SourceRoiReportModel } from '../../../api/models/source-roi-report-model';
import { SourceRoiBarsComponent } from './source-roi-bars';
import {
  RoiRow,
  WITHHELD,
  buildRoiRows,
  chartedRows,
  countText,
  describeRoi,
  gpText,
  money,
  monthEnd,
  monthStart,
  monthsCovering,
  reasonText,
  unchartedRows,
  validateRoiMonths,
} from './source-roi-model';

/** Which presentation of the numbers is showing. */
export type YieldView = 'diagram' | 'table';

/**
 * Chunk 55c "Source yield" tab: "Which job board sends people we actually place?" A two-column Sankey (source on the left, furthest stage reached on the right; the width of a flow is a ticket count) with a small table
 * of placements and placement rate per source beside it, and a switch to a full table of the same numbers. Sources with fewer than five tickets are listed with their N only: the server withholds their counts and rates.
 * Extends the Source effectiveness report (which groups by the candidate's origin and measures hires) rather than replacing it; the two link to each other.
 */
@Component({
  selector: 'app-source-yield-report',
  standalone: true,
  imports: [FormsModule, RouterLink, CardComponent, HintComponent, SkeletonComponent, SankeyChartComponent, ExportCsvButtonComponent, SourceRoiBarsComponent],
  templateUrl: './source-yield-report.html',
  styleUrls: ['../flow/flow-shared.scss', './source-yield-report.scss'],
})
export class SourceYieldReportComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly auth = inject(AuthService);

  /** The user asked to go to the Source effectiveness report (the parent switches tabs). */
  readonly openSourceEffectiveness = output<void>();

  readonly from = signal(trailingRange(isoDay(new Date()), YIELD_DEFAULT_RANGE_DAYS).from);
  readonly to = signal(isoDay(new Date()));
  readonly specialty = signal('');
  readonly report = signal<SourceYieldReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly view = signal<YieldView>('diagram');

  readonly maxDays = YIELD_MAX_RANGE_DAYS;
  readonly presets = [30, 90, 180, 365];

  readonly rangeError = computed(() => validateYieldRange(this.from(), this.to()));
  readonly chartInput = computed(() => {
    const r = this.report();
    return r ? buildYieldInput(r) : { left: [], right: [], links: [] };
  });
  readonly rows = computed<YieldRow[]>(() => {
    const r = this.report();
    return r ? buildYieldRows(r) : [];
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeYield(r) : '';
  });
  readonly hasSuppressed = computed(() => this.rows().some((row) => row.suppressed));
  readonly rateText = rateText;

  private requestId = 0;

  // --- Chunk 69: Cost per source ---

  /** Spend is entered by the month, so this card has its own month range (YYYY-MM), reset to the months covering the tab's dates whenever those change. */
  readonly roiFrom = signal(monthsCovering(this.from(), this.to()).from);
  readonly roiTo = signal(monthsCovering(this.from(), this.to()).to);
  readonly roiReport = signal<SourceRoiReportModel | null>(null);
  readonly roiLoading = signal(false);
  readonly roiError = signal<string | null>(null);
  readonly roiView = signal<'chart' | 'table'>('chart');
  /** The viewer holds ViewRates: without it the card shows counts only. */
  readonly canViewRates = this.auth.hasPermission(Permission.ViewRates);
  readonly canEnterSpend = this.canViewRates && this.auth.hasPermission(Permission.ManageSourceSpend);

  readonly roiMonthsError = computed(() => validateRoiMonths(this.roiFrom(), this.roiTo()));
  readonly roiRows = computed<RoiRow[]>(() => {
    const r = this.roiReport();
    return r ? buildRoiRows(r) : [];
  });
  /** Money is shown only when the viewer holds ViewRates AND the server sent it. */
  readonly roiShowMoney = computed(() => this.canViewRates && !!this.roiReport()?.canViewMoney);
  readonly roiCharted = computed(() => (this.roiShowMoney() ? chartedRows(this.roiRows()) : []));
  readonly roiUncharted = computed(() => (this.roiShowMoney() ? unchartedRows(this.roiRows()) : []));
  readonly roiSummary = computed(() => {
    const r = this.roiReport();
    return r ? describeRoi(r) : '';
  });
  readonly roiMoney = money;
  readonly roiGp = gpText;
  readonly roiCount = countText;
  readonly roiReason = reasonText;
  readonly withheld = WITHHELD;

  private roiRequestId = 0;

  constructor() {
    this.load();
    this.loadRoi();
  }

  /** The query of the CSV export of the Cost per source table: the whole months on screen. */
  roiExportParams(): ExportParams {
    return { Report: 'source-roi', From: monthStart(this.roiFrom()), To: monthEnd(this.roiTo()) };
  }

  loadRoi(): void {
    if (this.roiMonthsError()) return;
    const id = ++this.roiRequestId;
    this.roiLoading.set(true);
    this.roiError.set(null);
    this.analytics.apiV1AnalyticsSourceRoiGet({ from: monthStart(this.roiFrom()), to: monthEnd(this.roiTo()) }).subscribe({
      next: (res) => {
        if (id !== this.roiRequestId) return;
        this.roiReport.set(res);
        this.roiLoading.set(false);
      },
      error: () => {
        if (id !== this.roiRequestId) return;
        this.roiReport.set(null);
        this.roiError.set('The cost per source report could not be loaded. Try again.');
        this.roiLoading.set(false);
      },
    });
  }

  onRoiFromChange(value: string): void {
    this.roiFrom.set(value);
    this.loadRoi();
  }

  onRoiToChange(value: string): void {
    this.roiTo.set(value);
    this.loadRoi();
  }

  setRoiView(view: 'chart' | 'table'): void {
    this.roiView.set(view);
  }

  /** The tab's dates changed: the card follows them (and drops any months the user picked by hand). */
  private syncRoiMonths(): void {
    if (this.rangeError()) return;
    const months = monthsCovering(this.from(), this.to());
    if (months.from === this.roiFrom() && months.to === this.roiTo()) return;
    this.roiFrom.set(months.from);
    this.roiTo.set(months.to);
    this.loadRoi();
  }

  /** Chunk 59c: the query of the CSV export -- the dates and specialty on screen. */
  exportParams(): ExportParams {
    return { Report: 'source-yield', From: this.from(), To: this.to(), Specialty: this.specialty() || undefined };
  }

  load(): void {
    if (this.rangeError()) return;
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsSourceYieldGet({ from: this.from(), to: this.to(), specialty: this.specialty() || undefined }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('The job-board yield report could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  onFromChange(value: string): void {
    this.from.set(value);
    this.load();
    this.syncRoiMonths();
  }

  onToChange(value: string): void {
    this.to.set(value);
    this.load();
    this.syncRoiMonths();
  }

  onSpecialtyChange(value: string): void {
    this.specialty.set(value);
    this.load();
  }

  preset(days: number): void {
    const range = trailingRange(isoDay(new Date()), days);
    this.from.set(range.from);
    this.to.set(range.to);
    this.load();
    this.syncRoiMonths();
  }

  setView(view: YieldView): void {
    this.view.set(view);
  }

  /** "12" for a charted source's count in an outcome, a dash for a source that is too small. */
  cell(row: YieldRow, index: number): string {
    return row.counts ? String(row.counts[index] ?? 0) : '—';
  }
}
