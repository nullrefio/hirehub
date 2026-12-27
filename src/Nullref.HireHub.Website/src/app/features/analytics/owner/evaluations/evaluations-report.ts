import { Component, computed, inject, signal } from '@angular/core';
import { EvaluationReportModel } from '../../../../api/models/evaluation-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CardComponent } from '../../../../shared/components/card/card';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { ExportParams } from '../../../../shared/utils/csv-export';
import { rangeText } from '../fall-offs/fall-offs-model';
import { buildFacilityBars, buildFacilityTable, buildRecruiterTable, describeEvaluations, describeFacilityChart, describeRecruiters, evaluationNotes } from './evaluations-model';

/**
 * Chunk 67b-1: the Owner tab's "Facility evaluations" section, "How do clinicians rate the facilities we place them at, and who ends up Do Not Return?" A bar list of facilities by average clinician rating
 * (the bar, the printed value and the number of ratings; a facility with too few ratings is written `<5` and draws no bar) and a table of the Do Not Return rate by recruiter. Each block has its one-sentence summary,
 * its data table (always in the page, under "Data tables", never behind a script) and its own CSV button. The section loads itself and ignores a slow answer to an earlier request.
 */
@Component({
  selector: 'app-evaluations-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent],
  templateUrl: './evaluations-report.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss', './evaluations-report.scss'],
})
export class EvaluationsReportComponent {
  private readonly analytics = inject(AnalyticsService);

  readonly report = signal<EvaluationReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeEvaluations(r) : '';
  });
  readonly facilitySummary = computed(() => {
    const r = this.report();
    return r ? describeFacilityChart(r) : '';
  });
  readonly recruiterSummary = computed(() => {
    const r = this.report();
    return r ? describeRecruiters(r) : '';
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? evaluationNotes(r) : [];
  });
  readonly bars = computed(() => {
    const r = this.report();
    return r ? buildFacilityBars(r) : [];
  });
  readonly facilityRows = computed(() => {
    const r = this.report();
    return r ? buildFacilityTable(r) : [];
  });
  readonly recruiterRows = computed(() => {
    const r = this.report();
    return r ? buildRecruiterTable(r) : [];
  });
  readonly range = computed(() => {
    const r = this.report();
    return r ? rangeText(r.from, r.to) : '';
  });

  private requestId = 0;

  constructor() {
    this.load();
  }

  /** The query of both CSVs: the range the report came back with, so the file matches the page. */
  exportParams(report: 'evaluation-facilities' | 'evaluation-recruiters'): ExportParams {
    const r = this.report();
    return { Report: report, From: r?.from, To: r?.to };
  }

  load(): void {
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsEvaluationsGet({}).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('Facility evaluations could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }
}
