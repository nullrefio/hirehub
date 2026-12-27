import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ClinicianLtvReportModel } from '../../../../api/models/clinician-ltv-report-model';
import { RetentionCohortReportModel } from '../../../../api/models/retention-cohort-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CardComponent } from '../../../../shared/components/card/card';
import { HeatGridComponent } from '../../../../shared/components/charts/heat-grid/heat-grid';
import { KpiTileComponent } from '../../../../shared/components/charts/kpi-tile/kpi-tile';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { ExportParams } from '../../../../shared/utils/csv-export';
import {
  RETENTION_DEFAULT_MONTHS,
  RETENTION_MONTH_CHOICES,
  buildLtvRows,
  buildRedeployRows,
  buildRedeployTile,
  buildRetentionHeatInput,
  buildRetentionTable,
  describeLtv,
  describeRetention,
  ltvTitle,
  retentionNotes,
} from './retention-model';

export type RetentionView = 'table' | 'grid';
export type RedeployGroup = 'recruiter' | 'specialty';

/**
 * Chunk 67c: the Owner tab's "Retention" section, "Do clinicians stay, come back, and who are our best ones?" A cohort triangle (clinicians grouped by the month of their first start, followed month by month; a Table / Grid
 * toggle where both are always in the page and the toggle only changes which one is visible), the redeploy rate (a tile plus a by-recruiter / by-specialty table) and the top clinicians by lifetime gross profit (weeks on
 * assignment when the viewer cannot see rates). Each block has its one-sentence summary and its own CSV button. The two reports load themselves, each ignoring a slow answer to an earlier request.
 */
@Component({
  selector: 'app-retention-report',
  standalone: true,
  imports: [RouterLink, CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent, HeatGridComponent, KpiTileComponent],
  templateUrl: './retention-report.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss', './retention-report.scss'],
})
export class RetentionReportComponent {
  private readonly analytics = inject(AnalyticsService);

  readonly monthChoices = RETENTION_MONTH_CHOICES;
  readonly months = signal<number>(RETENTION_DEFAULT_MONTHS);
  readonly view = signal<RetentionView>('grid');
  readonly redeployGroup = signal<RedeployGroup>('recruiter');

  readonly report = signal<RetentionCohortReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly ltv = signal<ClinicianLtvReportModel | null>(null);
  readonly ltvLoading = signal(false);
  readonly ltvError = signal<string | null>(null);

  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeRetention(r) : '';
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? retentionNotes(r) : [];
  });
  readonly heatInput = computed(() => {
    const r = this.report();
    return r ? buildRetentionHeatInput(r) : null;
  });
  readonly table = computed(() => {
    const r = this.report();
    return r ? buildRetentionTable(r) : { headings: [], rows: [] };
  });
  readonly tile = computed(() => {
    const r = this.report();
    return r ? buildRedeployTile(r) : null;
  });
  readonly redeployRows = computed(() => {
    const r = this.report();
    if (!r) return [];
    return buildRedeployRows(this.redeployGroup() === 'recruiter' ? r.redeployByRecruiter : r.redeployBySpecialty, r.minimumSampleSize);
  });

  readonly ltvSummary = computed(() => {
    const r = this.ltv();
    return r ? describeLtv(r) : '';
  });
  readonly ltvTitle = computed(() => {
    const r = this.ltv();
    return r ? ltvTitle(r) : 'Top clinicians by lifetime GP';
  });
  readonly ltvRows = computed(() => {
    const r = this.ltv();
    return r ? buildLtvRows(r) : [];
  });

  private requestId = 0;
  private ltvRequestId = 0;

  constructor() {
    this.load();
    this.loadLtv();
  }

  /** The CSVs use the server's default 12 months and top 20, whatever the page shows. */
  exportParams(report: 'retention-cohorts' | 'redeploy-rate' | 'clinician-ltv'): ExportParams {
    return { Report: report };
  }

  setMonths(months: number): void {
    if (months === this.months()) return;
    this.months.set(months);
    this.load();
  }

  load(): void {
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsRetentionCohortsGet({ months: this.months() }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('Retention could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  loadLtv(): void {
    const id = ++this.ltvRequestId;
    this.ltvLoading.set(true);
    this.ltvError.set(null);
    this.analytics.apiV1AnalyticsClinicianLtvGet({}).subscribe({
      next: (res) => {
        if (id !== this.ltvRequestId) return;
        this.ltv.set(res);
        this.ltvLoading.set(false);
      },
      error: () => {
        if (id !== this.ltvRequestId) return;
        this.ltv.set(null);
        this.ltvError.set('The top clinicians could not be loaded. Try again.');
        this.ltvLoading.set(false);
      },
    });
  }
}
