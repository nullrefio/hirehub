import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { PlacementFlowsModel } from '../../../../api/models/placement-flows-model';
import { PlacementMapReportModel } from '../../../../api/models/placement-map-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CardComponent } from '../../../../shared/components/card/card';
import { ExportCsvButtonComponent } from '../../../../shared/components/export-csv-button/export-csv-button';
import { HintComponent } from '../../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../../shared/components/skeleton/skeleton';
import { UsMapComponent } from '../../../../shared/components/us-map/us-map';
import { ExportParams } from '../../../../shared/utils/csv-export';
import { PlacementLegendComponent } from './placement-legend';
import {
  PLACEMENT_SORTS,
  PlacementSortKey,
  buildPlacementRows,
  describePlacementMap,
  flowArcs,
  flowNotes,
  flowRows,
  flowsUnavailableText,
  placementDots,
  placementNotes,
  placementStateMap,
  unmappedFacilities,
} from './placement-map-model';

/**
 * Chunk 68d: the Owner tab's "Placement map" section, "Where are our clinicians working today, when do their assignments end and where are the open orders?" A US map with a dot per facility (size = clinicians on
 * assignment, shape = when the soonest assignment ends, a hollow ring = open orders only), states shaded by clinicians, the legend, the server's numbers as a sentence and as a table (always in the page), the facilities that
 * have no map point as text, and a CSV. Gross profit per week joins the table, dot labels and notes only with the View Rates permission; a facility with fewer than 5 assignments shows "withheld". Pressing a dot opens
 * its client. "Show where clinicians live" asks the server for talent-flow arcs (home state to work state, 5 or more clinicians) the first time it is ticked; when too few clinicians have a home state the server's reason
 * is written out instead. The section loads itself and ignores a slow answer to an earlier request.
 */
@Component({
  selector: 'app-placement-map-report',
  standalone: true,
  imports: [RouterLink, CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent, UsMapComponent, PlacementLegendComponent],
  templateUrl: './placement-map-report.html',
  styleUrls: ['../../flow/flow-shared.scss', '../owner-tab.scss', './placement-map-report.scss'],
})
export class PlacementMapReportComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly router = inject(Router);

  readonly sorts = PLACEMENT_SORTS;
  readonly sortKey = signal<PlacementSortKey>('heads');
  readonly report = signal<PlacementMapReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  /** The "Show where clinicians live" box. */
  readonly flowsOn = signal(false);
  /** The talent-flow answer, kept once asked so unticking and ticking again does not ask twice. */
  readonly flows = signal<PlacementFlowsModel | null>(null);

  readonly summary = computed(() => {
    const r = this.report();
    return r ? describePlacementMap(r) : '';
  });
  readonly notes = computed(() => {
    const r = this.report();
    return r ? placementNotes(r) : [];
  });
  readonly dots = computed(() => {
    const r = this.report();
    return r ? placementDots(r.facilities, { actionable: true, canViewRates: r.canViewRates }) : [];
  });
  readonly stateMap = computed(() => placementStateMap(this.report()?.facilities ?? []));
  readonly rows = computed(() => {
    const r = this.report();
    return r ? buildPlacementRows(r, this.sortKey()) : [];
  });
  readonly unmapped = computed(() => unmappedFacilities(this.report()?.facilities ?? []));
  readonly arcs = computed(() => (this.flowsOn() ? flowArcs(this.flows()) : []));
  readonly flowTable = computed(() => flowRows(this.flows()));
  readonly flowText = computed(() => flowNotes(this.flows()));
  readonly flowReason = computed(() => flowsUnavailableText(this.flows()));

  private requestId = 0;

  constructor() {
    this.load();
  }

  exportParams(): ExportParams {
    return { Report: 'placement-map' };
  }

  setSort(value: string): void {
    const key = PLACEMENT_SORTS.find((s) => s.key === value)?.key;
    if (key) this.sortKey.set(key);
  }

  /** Ticking the box asks for the flows once; unticking only hides them. */
  toggleFlows(on: boolean): void {
    this.flowsOn.set(on);
    if (on && !this.flows()) this.load();
  }

  onDot(id: string): void {
    const clientId = this.report()?.facilities.find((f) => f.facilityId === id)?.clientId;
    if (clientId) void this.router.navigate(['/clients', clientId]);
  }

  load(): void {
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    const wantFlows = this.flowsOn();
    this.analytics.apiV1AnalyticsPlacementMapGet(wantFlows ? { includeFlows: true } : {}).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        if (wantFlows) {
          this.flows.set(res.flows ?? null);
          // Too few home states: the box goes off and the reason is written out below it.
          if (res.flows && !res.flows.available) this.flowsOn.set(false);
        }
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        if (wantFlows) this.flowsOn.set(false);
        if (!this.report()) this.error.set('The placement map could not be loaded. Try again.');
        else this.error.set('The talent-flow arcs could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }
}
