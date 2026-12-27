import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FileCompletenessReportModel } from '../../../../api/models/file-completeness-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { Permission } from '../../../../core/auth/auth.models';
import { AuthService } from '../../../../core/auth/auth.service';
import { CardComponent } from '../../../../shared/components/card/card';
import { KpiTileComponent } from '../../../../shared/components/charts/kpi-tile/kpi-tile';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { ExportParams } from '../../../../shared/utils/csv-export';
import { isoDay } from '../../flow/date-range';
import { FileCompletenessChartComponent } from './file-completeness-chart';
import { FileCompletenessSetupComponent } from './file-completeness-setup';
import {
  buildFileChart,
  describe,
  fileNotes,
  incompleteRows,
  isFutureMonth,
  missingRoles,
  monthKey,
  monthLong,
  monthOptions,
  monthStart,
  tiles,
  trendHeadings,
  trendRows,
} from './file-completeness-model';

export type FileCompletenessView = 'chart' | 'table';

/**
 * Chunk 70: the Owner tab's "Personnel-file completeness" card, "What share of this month's placements had a complete file: credentials, competency and a background check?" (the shape of the Joint Commission measures
 * HCSS-6 per diem and HCSS-7 travel). A month picker (the last 24 months; a future month is refused here as the server refuses it), two tiles, a 12-month trend as a chart and an always-present table, one sentence, a CSV,
 * the incomplete files of the month (only for a viewer the server allows to see them) with a CSV, the notes, and, for a viewer who holds ManageCompanySettings, the "Which documents count?" panel. The card loads itself and
 * ignores a slow answer to an earlier request. The figures never say a company "is compliant".
 */
@Component({
  selector: 'app-file-completeness-card',
  standalone: true,
  imports: [RouterLink, CardComponent, HintComponent, SkeletonComponent, KpiTileComponent, ExportCsvButtonComponent, FileCompletenessChartComponent, FileCompletenessSetupComponent],
  templateUrl: './file-completeness-card.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss', './file-completeness-card.scss'],
})
export class FileCompletenessCardComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(Permission.ManageCompanySettings);
  /** The day the picker is built from; the server decides the real "today". */
  private readonly today = isoDay(new Date());
  readonly months = monthOptions(this.today);

  /** The month asked for as `yyyy-MM`; null until the server has chosen the default (the last complete month). */
  readonly month = signal<string | null>(null);
  readonly monthError = signal<string | null>(null);
  readonly view = signal<FileCompletenessView>('chart');

  readonly report = signal<FileCompletenessReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  /** The picker's options, plus the server's month when it is older than the list (so the select never shows a blank). */
  readonly monthChoices = computed(() => {
    const selected = this.month();
    return selected && !this.months.some((m) => m.value === selected) ? [...this.months, { value: selected, label: monthLong(selected) }] : this.months;
  });
  readonly tiles = computed(() => {
    const r = this.report();
    return r ? tiles(r) : [];
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describe(r) : '';
  });
  readonly chart = computed(() => buildFileChart(this.report()));
  readonly headings = computed(() => {
    const r = this.report();
    return r ? trendHeadings(r) : [];
  });
  readonly trend = computed(() => {
    const r = this.report();
    return r ? trendRows(r) : [];
  });
  readonly files = computed(() => {
    const r = this.report();
    return r ? incompleteRows(r) : [];
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? fileNotes(r) : [];
  });
  readonly roles = computed(() => {
    const r = this.report();
    return r ? missingRoles(r) : { competency: false, backgroundCheck: false };
  });
  readonly needsSetup = computed(() => this.roles().competency || this.roles().backgroundCheck);
  readonly monthLabel = computed(() => {
    const r = this.report();
    return r ? monthLong(r.month) : '';
  });

  private requestId = 0;

  constructor() {
    this.load();
  }

  /** Both CSVs name the month the report came back with, so the file matches the screen. */
  exportParams(report: 'file-completeness' | 'incomplete-files'): ExportParams {
    const r = this.report();
    return { Report: report, From: r ? monthStart(r.month) : undefined };
  }

  setMonth(value: string): void {
    if (!value || value === this.month()) return;
    if (isFutureMonth(value, this.today)) {
      this.monthError.set('Choose this month or an earlier one: a month that has not started has no placements to count.');
      return;
    }
    this.monthError.set(null);
    this.month.set(value);
    this.load();
  }

  load(): void {
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    const month = this.month();
    this.analytics.apiV1AnalyticsFileCompletenessGet(month ? { month } : {}).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.month.set(monthKey(res.month));
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('Personnel-file completeness could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }
}
