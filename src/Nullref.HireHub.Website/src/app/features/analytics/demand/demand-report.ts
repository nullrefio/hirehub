import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { UsMapComponent } from '../../../shared/components/us-map/us-map';
import { HeatGridComponent, HeatGridSelection } from '../../../shared/components/charts/heat-grid/heat-grid';
import { OpeningsFlowChartComponent } from '../../../shared/components/charts/openings-flow-chart/openings-flow-chart';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { DemandReportModel } from '../../../api/models/demand-report-model';
import { OpeningsFlowReportModel } from '../../../api/models/openings-flow-report-model';
import { jobFilterParams } from '../../../shared/utils/job-filter';
import { isoDay } from '../flow/date-range';
import {
  DEMAND_DEFAULT_WEEKS,
  DEMAND_MAP_TOGGLE_AVAILABLE,
  DEMAND_WEEK_PRESETS,
  DemandWeeks,
  buildDemandMap,
  buildDemandTable,
  buildFlowPoints,
  buildFlowTable,
  buildHeatInput,
  describeDemand,
  describeFlow,
  flowNotes,
  jobFilterFor,
  jobFilterForState,
  weeksRange,
} from './demand-model';
import { SupplyDemandReportComponent } from './supply-demand-report';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';

/** How the demand numbers are shown. */
export type DemandView = 'grid' | 'table' | 'map';
/** How the openings flow is shown. */
export type FlowView = 'chart' | 'table';

/**
 * Chunk 55d "Demand" tab, two questions on one page: "Where is demand?" (a heat grid of open openings, specialty by state, click a cell to open the job list filtered to it) and "Are we keeping up?" (openings opened vs filled per week,
 * the open backlog as a third line). Each part loads, fails and switches between its picture and its table on its own. Counts of job openings, not of people, so there is no small-N withholding here.
 *
 * Chunk 53c: a third view, the US map (`app-us-map`, the state outlines shaded by each state's open openings). The grid stays the default. A state with openings opens the job list narrowed to open jobs in that state.
 */
@Component({
  selector: 'app-demand-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, HeatGridComponent, UsMapComponent, OpeningsFlowChartComponent, ExportCsvButtonComponent, SupplyDemandReportComponent],
  templateUrl: './demand-report.html',
  styleUrls: ['../flow/flow-shared.scss', './demand-report.scss'],
})
export class DemandReportComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly router = inject(Router);

  readonly weekPresets = DEMAND_WEEK_PRESETS;
  readonly mapToggleAvailable = DEMAND_MAP_TOGGLE_AVAILABLE;

  // Where is demand?
  readonly demand = signal<DemandReportModel | null>(null);
  readonly demandLoading = signal(false);
  readonly demandError = signal<string | null>(null);
  readonly demandView = signal<DemandView>('grid');

  readonly demandMap = computed(() => {
    const r = this.demand();
    return r ? buildDemandMap(r) : null;
  });

  readonly heatInput = computed(() => {
    const r = this.demand();
    return r ? buildHeatInput(r) : null;
  });
  readonly demandSummary = computed(() => {
    const r = this.demand();
    return r ? describeDemand(r) : '';
  });
  readonly demandRows = computed(() => {
    const r = this.demand();
    return r ? buildDemandTable(r) : [];
  });

  // Are we keeping up?
  readonly weeks = signal<DemandWeeks>(DEMAND_DEFAULT_WEEKS);
  readonly flow = signal<OpeningsFlowReportModel | null>(null);
  readonly flowLoading = signal(false);
  readonly flowError = signal<string | null>(null);
  readonly flowView = signal<FlowView>('chart');

  readonly flowPoints = computed(() => {
    const r = this.flow();
    return r ? buildFlowPoints(r) : [];
  });
  readonly flowSummary = computed(() => {
    const r = this.flow();
    return r ? describeFlow(r) : '';
  });
  readonly flowRows = computed(() => {
    const r = this.flow();
    return r ? buildFlowTable(r) : [];
  });
  readonly flowNotes = computed(() => {
    const r = this.flow();
    return r ? flowNotes(r) : [];
  });

  private demandRequest = 0;
  private flowRequest = 0;

  constructor() {
    this.loadDemand();
    this.loadFlow();
  }

  /** Chunk 59c: the query of the demand grid's CSV export. */
  demandExportParams(): ExportParams {
    return { Report: 'demand', GroupBy: 'specialty,state' };
  }

  /** Chunk 59c: the query of the openings-flow CSV export -- the weeks on screen. */
  flowExportParams(): ExportParams {
    const range = weeksRange(isoDay(new Date()), this.weeks());
    return { Report: 'openings-flow', From: range.from, To: range.to };
  }

  loadDemand(): void {
    const id = ++this.demandRequest;
    this.demandLoading.set(true);
    this.demandError.set(null);
    this.analytics.apiV1AnalyticsDemandGet({ groupBy: 'specialty,state' }).subscribe({
      next: (res) => {
        if (id !== this.demandRequest) return;
        this.demand.set(res);
        this.demandLoading.set(false);
      },
      error: () => {
        if (id !== this.demandRequest) return;
        this.demand.set(null);
        this.demandError.set('The demand grid could not be loaded. Try again.');
        this.demandLoading.set(false);
      },
    });
  }

  loadFlow(): void {
    const id = ++this.flowRequest;
    const range = weeksRange(isoDay(new Date()), this.weeks());
    this.flowLoading.set(true);
    this.flowError.set(null);
    this.analytics.apiV1AnalyticsOpeningsFlowGet({ from: range.from, to: range.to }).subscribe({
      next: (res) => {
        if (id !== this.flowRequest) return;
        this.flow.set(res);
        this.flowLoading.set(false);
      },
      error: () => {
        if (id !== this.flowRequest) return;
        this.flow.set(null);
        this.flowError.set('The openings chart could not be loaded. Try again.');
        this.flowLoading.set(false);
      },
    });
  }

  setWeeks(weeks: DemandWeeks): void {
    if (weeks === this.weeks()) return;
    this.weeks.set(weeks);
    this.loadFlow();
  }

  setDemandView(view: DemandView): void {
    this.demandView.set(view);
  }

  setFlowView(view: FlowView): void {
    this.flowView.set(view);
  }

  /** A cell (or a row of the table view) opens the job list narrowed to open jobs of that specialty in that state. */
  openJobs(rowKey: string, columnKey: string): void {
    const report = this.demand();
    if (!report) return;
    void this.router.navigate(['/jobs'], { queryParams: jobFilterParams(jobFilterFor(report, rowKey, columnKey)) });
  }

  /** A state tile of the map opens the job list narrowed to open jobs in that state. */
  onStateSelected(code: string): void {
    void this.router.navigate(['/jobs'], { queryParams: jobFilterParams(jobFilterForState(code)) });
  }

  onCellSelected(selection: HeatGridSelection): void {
    this.openJobs(selection.rowKey, selection.columnKey);
  }
}
