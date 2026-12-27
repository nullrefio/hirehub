import { Component, computed, inject, signal } from '@angular/core';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { ClearToStartModel } from '../../../api/models/clear-to-start-model';
import { BookedGpReportModel } from '../../../api/models/booked-gp-report-model';
import { ClientScorecardListModel } from '../../../api/models/client-scorecard-list-model';
import { GpConcentrationReportModel } from '../../../api/models/gp-concentration-report-model';
import { HeadsOnBillingReportModel } from '../../../api/models/heads-on-billing-report-model';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import { RouterLink } from '@angular/router';
import { ClearToStartService } from './clear-to-start.service';
import { BookedGpChartComponent } from './booked-gp-chart/booked-gp-chart';
import { HeadsChartComponent } from './heads-chart/heads-chart';
import { ClientQuadrantSectionComponent } from './client-quadrant/client-quadrant-section';
import { GpTreemapSectionComponent } from './gp-treemap/gp-treemap-section';
import { EvaluationsReportComponent } from './evaluations/evaluations-report';
import { RetentionReportComponent } from './retention/retention-report';
import { PlacementMapReportComponent } from './placement-map/placement-map-report';
import { FileCompletenessCardComponent } from './file-completeness/file-completeness-card';
import { FallOffsReportComponent } from './fall-offs/fall-offs-report';
import { SCORECARD_DEFAULT_PRESET, SCORECARD_PRESETS, ScorecardPreset } from '../../clients/client-scorecard/client-scorecard-model';
import { dollars } from '../spread/spread-model';
import { addDays, isoDay } from '../flow/date-range';
import {
  OWNER_DEFAULT_WEEKS,
  OWNER_WEEK_CHOICES,
  OwnerWeeks,
  bookedGpNotes,
  buildBookedGpChart,
  buildClearToStartRows,
  describeClearToStart,
  buildBookedGpTable,
  buildHeadsChart,
  buildHeadsTable,
  describeBookedGp,
  describeHeads,
  headsNotes,
} from './owner-model';

/**
 * Chunk 64a: the Analytics "Owner" tab, "What is already on the books, and how many people are working?" Card 1, "Revenue on the books" (only for a viewer who holds ViewRates, and only then does the page ask for it),
 * is the gross profit of the assignments already booked for the next 13 or 26 weeks, with the upside if the ones ending are extended and an expected line from the 12-month extension rate. Card 2, "Heads on billing",
 * is the distinct people on a live assignment each week, past and booked ahead. Chunk 64b adds a third card, "Starts not clear" (only with ViewCandidates): the assignments starting in the next 14 days that are missing a required credential, as a table in words (no chart), with the gross profit at risk when the viewer holds ViewRates. Chunk 65b adds two client cards under a shared 30 / 90 / 180-day range: the quadrant (every viewer) and the GP treemap (ViewRates only). Chunk 67a adds a self-loading "Fall-offs" card (rate, who called it off and why, by recruiter, client or specialty) after the two client cards (it has its own trailing 12 months, not the client range chips). Each card has a chart, a sentence, notes, the same numbers as a table and a CSV. The two cards load independently, and a slow
 * answer to an earlier request never overwrites a later one.
 */
@Component({
  selector: 'app-owner-tab',
  standalone: true,
  imports: [RouterLink, CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent, BookedGpChartComponent, HeadsChartComponent, ClientQuadrantSectionComponent, GpTreemapSectionComponent, FallOffsReportComponent, EvaluationsReportComponent, RetentionReportComponent, PlacementMapReportComponent, FileCompletenessCardComponent],
  templateUrl: './owner-tab.html',
  styleUrls: ['../flow/flow-shared.scss', './owner-tab.scss'],
})
export class OwnerTabComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly auth = inject(AuthService);
  private readonly clearToStartApi = inject(ClearToStartService);

  readonly canSeeRates = this.auth.hasPermission(Permission.ViewRates);
  /** Chunk 64b: the third card lists people, so it needs ViewCandidates (the money in it also needs ViewRates, which the server decides). */
  readonly canSeeCandidates = this.auth.hasPermission(Permission.ViewCandidates);
  readonly weekChoices = OWNER_WEEK_CHOICES;

  readonly weeks = signal<OwnerWeeks>(OWNER_DEFAULT_WEEKS);
  readonly gp = signal<BookedGpReportModel | null>(null);
  readonly gpLoading = signal(false);
  readonly gpError = signal<string | null>(null);
  readonly showGpTable = signal(false);

  readonly heads = signal<HeadsOnBillingReportModel | null>(null);
  readonly headsLoading = signal(false);
  readonly headsError = signal<string | null>(null);
  readonly showHeadsTable = signal(false);

  /** Chunk 65b: one trailing range (the 30 / 90 / 180-day chips of the client list's Scorecards view) shared by the quadrant and the treemap, so the two client cards always describe the same days. */
  readonly rangeChoices = SCORECARD_PRESETS;
  readonly rangeDays = signal<ScorecardPreset>(SCORECARD_DEFAULT_PRESET);
  readonly scorecards = signal<ClientScorecardListModel | null>(null);
  readonly scorecardsLoading = signal(false);
  readonly scorecardsError = signal<string | null>(null);
  readonly concentration = signal<GpConcentrationReportModel | null>(null);
  readonly concentrationLoading = signal(false);
  readonly concentrationError = signal<string | null>(null);

  readonly clearToStart = signal<ClearToStartModel | null>(null);
  readonly clearToStartLoading = signal(false);
  readonly clearToStartError = signal<string | null>(null);
  readonly clearToStartRows = computed(() => {
    const r = this.clearToStart();
    return r ? buildClearToStartRows(r) : [];
  });
  /** "$11,400", or '' when the server withheld the money (no ViewRates) or there is none to show. */
  readonly clearToStartTotal = computed(() => {
    const r = this.clearToStart();
    return r && !r.ratesHidden && r.totalGpAtRisk !== null && r.totalGpAtRisk !== undefined ? dollars(r.totalGpAtRisk) : '';
  });
  readonly clearToStartSummary = computed(() => {
    const r = this.clearToStart();
    return r ? describeClearToStart(r) : '';
  });

  readonly gpChart = computed(() => buildBookedGpChart(this.gp()));
  readonly gpSummary = computed(() => {
    const r = this.gp();
    return r ? describeBookedGp(r) : '';
  });
  readonly gpNotes = computed(() => {
    const r = this.gp();
    return r ? bookedGpNotes(r) : [];
  });
  readonly gpTable = computed(() => {
    const r = this.gp();
    return r ? buildBookedGpTable(r) : null;
  });

  readonly headsChart = computed(() => buildHeadsChart(this.heads()));
  readonly headsSummary = computed(() => {
    const r = this.heads();
    return r ? describeHeads(r) : '';
  });
  readonly headsNotes = computed(() => {
    const r = this.heads();
    return r ? headsNotes(r) : [];
  });
  readonly headsTable = computed(() => {
    const r = this.heads();
    return r ? buildHeadsTable(r) : [];
  });

  private gpRequestId = 0;
  private headsRequestId = 0;
  private scorecardsRequestId = 0;
  private concentrationRequestId = 0;
  private clearToStartRequestId = 0;

  constructor() {
    if (this.canSeeRates) this.loadGp();
    this.loadHeads();
    if (this.canSeeCandidates) this.loadClearToStart();
    this.loadScorecards();
    if (this.canSeeRates) this.loadConcentration();
  }

  /** The query of the revenue CSV: the horizon on screen. */
  gpExportParams(): ExportParams {
    return { Report: 'booked-gp', Weeks: this.weeks() };
  }

  /** The query of the heads CSV: the range the report came back with, so the file matches the chart. */
  headsExportParams(): ExportParams {
    const r = this.heads();
    return { Report: 'heads-on-billing', From: r?.from, To: r?.to };
  }

  setRange(days: ScorecardPreset): void {
    if (days === this.rangeDays()) return;
    this.rangeDays.set(days);
    this.loadScorecards();
    if (this.canSeeRates) this.loadConcentration();
  }

  private rangeBounds(): { from: string; to: string } {
    const to = isoDay(new Date());
    return { from: addDays(to, -(this.rangeDays() - 1)), to };
  }

  loadScorecards(): void {
    const id = ++this.scorecardsRequestId;
    this.scorecardsLoading.set(true);
    this.scorecardsError.set(null);
    this.analytics.apiV1AnalyticsClientScorecardsGet(this.rangeBounds()).subscribe({
      next: (res) => {
        if (id !== this.scorecardsRequestId) return;
        this.scorecards.set(res);
        this.scorecardsLoading.set(false);
      },
      error: () => {
        if (id !== this.scorecardsRequestId) return;
        this.scorecards.set(null);
        this.scorecardsError.set('The client quadrant could not be loaded. Try again.');
        this.scorecardsLoading.set(false);
      },
    });
  }

  loadConcentration(): void {
    const id = ++this.concentrationRequestId;
    this.concentrationLoading.set(true);
    this.concentrationError.set(null);
    this.analytics.apiV1AnalyticsGpConcentrationGet(this.rangeBounds()).subscribe({
      next: (res) => {
        if (id !== this.concentrationRequestId) return;
        this.concentration.set(res);
        this.concentrationLoading.set(false);
      },
      error: () => {
        if (id !== this.concentrationRequestId) return;
        this.concentration.set(null);
        this.concentrationError.set('Where the gross profit comes from could not be loaded. Try again.');
        this.concentrationLoading.set(false);
      },
    });
  }

  setWeeks(weeks: OwnerWeeks): void {
    if (weeks === this.weeks()) return;
    this.weeks.set(weeks);
    this.loadGp();
  }

  loadGp(): void {
    const id = ++this.gpRequestId;
    this.gpLoading.set(true);
    this.gpError.set(null);
    this.analytics.apiV1AnalyticsBookedGpGet({ weeks: this.weeks() }).subscribe({
      next: (res) => {
        if (id !== this.gpRequestId) return;
        this.gp.set(res);
        this.gpLoading.set(false);
      },
      error: () => {
        if (id !== this.gpRequestId) return;
        this.gp.set(null);
        this.gpError.set('Revenue on the books could not be loaded. Try again.');
        this.gpLoading.set(false);
      },
    });
  }

  loadHeads(): void {
    const id = ++this.headsRequestId;
    this.headsLoading.set(true);
    this.headsError.set(null);
    this.analytics.apiV1AnalyticsHeadsOnBillingGet({}).subscribe({
      next: (res) => {
        if (id !== this.headsRequestId) return;
        this.heads.set(res);
        this.headsLoading.set(false);
      },
      error: () => {
        if (id !== this.headsRequestId) return;
        this.heads.set(null);
        this.headsError.set('Heads on billing could not be loaded. Try again.');
        this.headsLoading.set(false);
      },
    });
  }

  loadClearToStart(): void {
    const id = ++this.clearToStartRequestId;
    this.clearToStartLoading.set(true);
    this.clearToStartError.set(null);
    this.clearToStartApi.get().subscribe({
      next: (res) => {
        if (id !== this.clearToStartRequestId) return;
        this.clearToStart.set(res);
        this.clearToStartLoading.set(false);
      },
      error: () => {
        if (id !== this.clearToStartRequestId) return;
        this.clearToStart.set(null);
        this.clearToStartError.set('Starts not clear could not be loaded. Try again.');
        this.clearToStartLoading.set(false);
      },
    });
  }
}
