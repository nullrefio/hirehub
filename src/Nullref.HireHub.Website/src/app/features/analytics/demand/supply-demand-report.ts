import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { SupplyDemandReportModel } from '../../../api/models/supply-demand-report-model';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { UsMapComponent } from '../../../shared/components/us-map/us-map';
import { HeatGridComponent, HeatGridSelection } from '../../../shared/components/charts/heat-grid/heat-grid';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import {
  SUPPLY_DEMAND_DEFAULT_HORIZON,
  SUPPLY_DEMAND_HORIZONS,
  SupplyDemandHorizon,
  SupplyDemandSelection,
  buildCoverageMap,
  buildDemandOnlyTable,
  buildSupplyDemandGapMap,
  buildSupplyDemandHeatInput,
  buildSupplyDemandTable,
  candidateLinkFor,
  describeSelection,
  describeSupplyDemand,
  jobLinkFor,
  suppressedReason,
} from './supply-demand-model';

export type SupplyDemandView = 'grid' | 'table' | 'map';
export type SupplyDemandMapMode = 'gap' | 'coverage';

/**
 * Chunk 66a "Supply vs demand" card on the Demand tab: people on the bench (free to start within 14/30/60/90 days, licensed where the order is) against open openings, by specialty and state, as a diverging heat grid, a table or a US map
 * (Gap, or Bench coverage by licence). One sentence in words (aria-live), a table alternative, a CSV, keyboard access (the grid's roving tabindex, the map's tiles), and a note on what is counted. Selecting a cell or a state shows a detail line with links:
 * the candidate list (only with ViewCandidates) and the job list (only with ManageJobs and when there are open openings). It loads and fails on its own, like the other cards of the tab. Supply counts people, demand counts openings; a supply of 1 to 4 is withheld ("<5").
 */
@Component({
  selector: 'app-supply-demand-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, HeatGridComponent, UsMapComponent, ExportCsvButtonComponent],
  templateUrl: './supply-demand-report.html',
  styleUrls: ['../flow/flow-shared.scss', './demand-report.scss', './supply-demand-report.scss'],
})
export class SupplyDemandReportComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);

  readonly horizons = SUPPLY_DEMAND_HORIZONS;
  /** Opening the candidate list needs ViewCandidates; the job list route needs ManageJobs. */
  readonly canSeeCandidates = this.auth.hasPermission(Permission.ViewCandidates);
  readonly canSeeJobs = this.auth.hasPermission(Permission.ManageJobs);

  readonly horizon = signal<SupplyDemandHorizon>(SUPPLY_DEMAND_DEFAULT_HORIZON);
  readonly view = signal<SupplyDemandView>('grid');
  readonly mapMode = signal<SupplyDemandMapMode>('gap');
  readonly report = signal<SupplyDemandReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly selection = signal<SupplyDemandSelection | null>(null);

  readonly heatInput = computed(() => {
    const r = this.report();
    return r && !r.isSuppressed ? buildSupplyDemandHeatInput(r) : null;
  });
  readonly tableRows = computed(() => {
    const r = this.report();
    return r ? buildSupplyDemandTable(r) : [];
  });
  readonly demandOnlyRows = computed(() => {
    const r = this.report();
    return r ? buildDemandOnlyTable(r) : [];
  });
  readonly gapMap = computed(() => {
    const r = this.report();
    return r ? buildSupplyDemandGapMap(r) : null;
  });
  readonly coverageMap = computed(() => {
    const r = this.report();
    return r ? buildCoverageMap(r) : null;
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeSupplyDemand(r) : '';
  });
  readonly reason = computed(() => {
    const r = this.report();
    return r?.isSuppressed ? suppressedReason(r) : '';
  });
  readonly detail = computed(() => {
    const r = this.report();
    const sel = this.selection();
    return r && sel ? describeSelection(r, sel) : null;
  });
  readonly exportParams = computed<ExportParams>(() => ({ Report: 'supply-demand', HorizonDays: this.horizon() }));

  private request = 0;

  constructor() {
    this.load();
  }

  load(): void {
    const id = ++this.request;
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsSupplyDemandGet({ horizonDays: this.horizon() }).subscribe({
      next: (res) => {
        if (id !== this.request) return;
        this.report.set(res);
        this.selection.set(null);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.request) return;
        this.report.set(null);
        this.selection.set(null);
        this.error.set('Supply against demand could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  setHorizon(days: SupplyDemandHorizon): void {
    if (days === this.horizon()) return;
    this.horizon.set(days);
    this.load();
  }

  setView(view: SupplyDemandView): void {
    this.view.set(view);
  }

  setMapMode(mode: SupplyDemandMapMode): void {
    this.mapMode.set(mode);
  }

  onCellSelected(selection: HeatGridSelection): void {
    this.selection.set({ rowKey: selection.rowKey, columnKey: selection.columnKey });
  }

  onStateSelected(code: string): void {
    this.selection.set({ rowKey: null, columnKey: code });
  }

  selectRow(rowKey: string, columnKey: string): void {
    this.selection.set({ rowKey, columnKey });
  }

  clearSelection(): void {
    this.selection.set(null);
  }

  openCandidates(): void {
    const sel = this.selection();
    if (!sel || !this.canSeeCandidates) return;
    const link = candidateLinkFor(sel, this.report()?.horizonDays ?? this.horizon());
    void this.router.navigate([link.path], { queryParams: link.queryParams });
  }

  openJobs(): void {
    const sel = this.selection();
    const r = this.report();
    if (!sel || !r || !this.canSeeJobs) return;
    const link = jobLinkFor(r, sel);
    void this.router.navigate([link.path], { queryParams: link.queryParams });
  }
}
