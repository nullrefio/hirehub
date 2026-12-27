import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { DatePipe, DecimalPipe, NgClass } from '@angular/common';
import { CardComponent } from '../../shared/components/card/card';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { ButtonComponent } from '../../shared/components/button/button';
import { AnalyticsService } from '../../api/services/analytics.service';
import { JobService } from '../../shared/services/job.service';
import { Job } from '../../shared/models/job';
import { FunnelReportModel } from '../../api/models/funnel-report-model';
import { TimeInStageReportModel } from '../../api/models/time-in-stage-report-model';
import { TimeToFillHireReportModel } from '../../api/models/time-to-fill-hire-report-model';
import { SourceEffectivenessReportModel } from '../../api/models/source-effectiveness-report-model';
import { HiresOverTimeReportModel } from '../../api/models/hires-over-time-report-model';
import { PipelineStageCountsReportModel } from '../../api/models/pipeline-stage-counts-report-model';
import { ApplicationDropOffReportModel } from '../../api/models/application-drop-off-report-model';
import { TimeToFirstPostedReportModel } from '../../api/models/time-to-first-posted-report-model';
import { OfferAcceptanceReportModel } from '../../api/models/offer-acceptance-report-model';
import { InterviewerLoadReportModel } from '../../api/models/interviewer-load-report-model';
import { AnalyticsReportCatalogEntryModel } from '../../api/models/analytics-report-catalog-entry-model';
import { ReportTypeConstants } from '../../api/models/report-type-constants';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { HintComponent } from '../../shared/components/hint/hint';
import { usePageTour } from '../../shared/tours';
import { ANALYTICS_TOUR } from './analytics.tour';
import { FlowReportComponent } from './flow/flow-report';
import { StageTimeReportComponent } from './flow/stage-time-report';
import { SourceYieldReportComponent } from './yield/source-yield-report';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { TeamReportComponent } from './team/team-report';
import { SpreadReportComponent } from './spread/spread-report';
import { OwnerTabComponent } from './owner/owner-tab';
import { DemandReportComponent } from './demand/demand-report';
import { CrossTabReportComponent } from './cross-tab/cross-tab-report';
import { TimeToFillReportComponent } from './time-to-fill/time-to-fill-report';
import { ExportCsvButtonComponent } from '../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../shared/utils/csv-export';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/** Chunk 52f: the page's tabs. `reports` is the original dashboard; `flow` and `stage-time` are the flow reports; Chunk 55c added `source-yield` (job-board yield); Chunk 55b added `team` (recruiter conversion); Chunk 55d added `demand` (demand heat grid and openings opened vs filled); Chunk 62a added `spread` (gross profit roll-up; offered only with ViewRates); Chunk 63a added `cross-tab` (any two of specialty, state, facility, client, recruiter, stage, source); Chunk 63c added `time-to-fill` (the control chart of days to hire); Chunk 64a added `owner` (revenue on the books and heads on billing; reachable with `?tab=owner`). */
export type AnalyticsTab = 'reports' | 'flow' | 'stage-time' | 'source-yield' | 'team' | 'demand' | 'cross-tab' | 'time-to-fill' | 'owner' | 'spread';

@Component({
  selector: 'app-analytics',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, FormsModule, CardComponent, ButtonComponent, DatePipe, DecimalPipe, NgClass, SkeletonComponent, FlowReportComponent, StageTimeReportComponent, SourceYieldReportComponent, TeamReportComponent, DemandReportComponent, CrossTabReportComponent, TimeToFillReportComponent, OwnerTabComponent, SpreadReportComponent, ExportCsvButtonComponent],
  templateUrl: './analytics.html',
  styleUrl: './analytics.scss',
})
export class AnalyticsComponent {
  private readonly analyticsService = inject(AnalyticsService);
  private readonly jobService = inject(JobService);

  // Exposed so the template can compare against ReportTypeConstants members directly
  // (isReportType()'s second argument) without a separate string-literal convention.
  readonly ReportTypeConstants = ReportTypeConstants;

  /** Chunk 52f: which tab is showing. The report tabs below load their own data, so switching to one costs nothing on the others. */
  readonly tab = signal<AnalyticsTab>('reports');
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute, { optional: true });
  private readonly router = inject(Router, { optional: true });
  private readonly baseTabs: { id: AnalyticsTab; label: string }[] = [
    { id: 'reports', label: 'Reports' },
    { id: 'flow', label: 'Flow' },
    { id: 'stage-time', label: 'Stage time' },
    { id: 'source-yield', label: 'Source yield' },
    { id: 'team', label: 'Team' },
    { id: 'demand', label: 'Demand' },
    { id: 'cross-tab', label: 'Cross-tab' },
    { id: 'time-to-fill', label: 'Time to fill' },
    { id: 'owner', label: 'Owner' },
  ];
  /** The Spread tab shows money, so only a viewer who holds ViewRates is offered it (the server refuses anyone else). */
  readonly tabs = computed(() => (this.auth.hasPermission(Permission.ViewRates) ? [...this.baseTabs, { id: 'spread' as AnalyticsTab, label: 'Spread' }] : this.baseTabs));

  readonly jobs = signal<Job[]>([]);
  readonly selectedJobId = signal<string>('');
  readonly fromDate = signal<string>('');
  readonly toDate = signal<string>('');

  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  // 10 Report Signals
  readonly funnel = signal<FunnelReportModel | null>(null);
  readonly timeInStage = signal<TimeInStageReportModel | null>(null);
  readonly timeToFill = signal<TimeToFillHireReportModel | null>(null);
  readonly sourceEffectiveness = signal<SourceEffectivenessReportModel | null>(null);
  readonly hiresOverTime = signal<HiresOverTimeReportModel | null>(null);
  readonly pipelineCounts = signal<PipelineStageCountsReportModel | null>(null);
  readonly dropOff = signal<ApplicationDropOffReportModel | null>(null);
  readonly timeToFirstPosted = signal<TimeToFirstPostedReportModel | null>(null);
  readonly offerAcceptance = signal<OfferAcceptanceReportModel | null>(null);
  readonly interviewerLoad = signal<InterviewerLoadReportModel | null>(null);

  // TIER0-CHUNK20-SPEC.md §6 -- the catalog behind the Cohort/Activity/Snapshot section
  // grouping below. Fetched once (it carries no job/date filter of its own -- it's fixed,
  // tenant-wide metadata about which reports exist, not report data), not on every loadAll().
  readonly reportCatalog = signal<AnalyticsReportCatalogEntryModel[]>([]);

  // Fallback classification, used only until the report-catalog call above resolves (or if it
  // ever errors) so the dashboard doesn't render with every section empty for that window --
  // reportTypeOf() below always prefers the real, fetched catalog entry when one exists. Kept in
  // sync with AnalyticsService.GetReportCatalog's own fixed ten-row list
  // (TIER0-CHUNK20-SPEC.md §0 Decision 3's classification table).
  private readonly fallbackReportTypes: Record<string, ReportTypeConstants> = {
    funnel: ReportTypeConstants.Cohort,
    'source-effectiveness': ReportTypeConstants.Cohort,
    'application-drop-off': ReportTypeConstants.Cohort,
    'time-to-fill-hire': ReportTypeConstants.Activity,
    'hires-over-time': ReportTypeConstants.Activity,
    'time-to-first-posted': ReportTypeConstants.Activity,
    'time-in-stage': ReportTypeConstants.Snapshot,
    'pipeline-counts': ReportTypeConstants.Snapshot,
    'offer-acceptance': ReportTypeConstants.Cohort,
    'interviewer-load': ReportTypeConstants.Activity,
  };

  // Tracks how many of the parallel report calls in loadAll() are still in flight, so
  // `loading` only flips to false once every one of them (not just whichever happens to
  // resolve first) has completed.
  private pendingRequests = 0;

  constructor() {
    usePageTour(ANALYTICS_TOUR);
    // Chunk 64a: `?tab=owner` (the My Desk GP tile) opens that tab. Read once; a tab the viewer is not offered is ignored.
    const wanted = this.route?.snapshot?.queryParamMap?.get('tab');
    if (wanted && this.tabs().some((t) => t.id === wanted)) this.tab.set(wanted as AnalyticsTab);
    this.analyticsService.apiV1AnalyticsReportCatalogGet().subscribe({
      next: (res) => this.reportCatalog.set(res.items ?? []),
      // eslint-disable-next-line @typescript-eslint/no-empty-function -- section grouping falls back to fallbackReportTypes above
      error: () => {},
    });

    this.loadAll();

    // Subscribed after loadAll() so pendingRequests is already set when a synchronous emission
    // lands. loadAll() has no jobs to scope drop-off to at construction time, so once the list
    // arrives the drop-off is fetched here (exactly once) as one more tracked in-flight request.
    this.jobService.list().subscribe({
      next: (jList) => {
        this.jobs.set(jList);
        // Default to first job for application drop-off if available
        if (jList.length > 0 && !this.selectedJobId()) {
          this.pendingRequests++;
          this.loading.set(true);
          this.loadDropOff(jList[0].id);
        }
      },
      // eslint-disable-next-line @typescript-eslint/no-empty-function -- job list failure is non-fatal, loadAll() above already ran
      error: () => {},
    });
  }

  /** Chunk 59c: the query of a table's CSV export -- the same job and dates the cards were loaded with, so the file matches what is on screen. Drop-off, like its card, falls back to the first job. */
  exportParams(report: string): ExportParams {
    const jobId = this.selectedJobId() || (report === 'application-drop-off' ? this.jobs()[0]?.id : undefined);
    const dated = report !== 'application-drop-off' && report !== 'pipeline-counts' && report !== 'time-in-stage' && report !== 'stalled-tickets';
    return {
      Report: report,
      JobId: jobId,
      From: dated && this.fromDate() ? new Date(this.fromDate()).toISOString() : undefined,
      To: dated && this.toDate() ? new Date(this.toDate()).toISOString() : undefined,
    };
  }

  loadAll(): void {
    this.loading.set(true);
    this.error.set(null);

    const jobId = this.selectedJobId() || undefined;
    const from = this.fromDate() ? new Date(this.fromDate()).toISOString() : undefined;
    const to = this.toDate() ? new Date(this.toDate()).toISOString() : undefined;
    const activeJobId = jobId || (this.jobs().length > 0 ? this.jobs()[0].id : undefined);

    // 9 unconditional calls, plus the 10th (drop-off) only when we have a job to scope it to.
    this.pendingRequests = activeJobId ? 10 : 9;

    // 1. Funnel
    this.analyticsService.apiV1AnalyticsFunnelGet({ jobId, from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.funnel.set(res)),
      error: () => this.finishRequest(() => this.funnel.set(null)),
    });

    // 2. Time in Stage (Snapshot as-of-now)
    this.analyticsService.apiV1AnalyticsTimeInStageGet({ jobId }).subscribe({
      next: (res) => this.finishRequest(() => this.timeInStage.set(res)),
      error: () => this.finishRequest(() => this.timeInStage.set(null)),
    });

    // 3. Time to Fill / Hire
    this.analyticsService.apiV1AnalyticsTimeToFillHireGet({ jobId, from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.timeToFill.set(res)),
      error: () => this.finishRequest(() => this.timeToFill.set(null)),
    });

    // 4. Source Effectiveness
    this.analyticsService.apiV1AnalyticsSourceEffectivenessGet({ jobId, from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.sourceEffectiveness.set(res)),
      error: () => this.finishRequest(() => this.sourceEffectiveness.set(null)),
    });

    // 5. Hires Over Time
    this.analyticsService.apiV1AnalyticsHiresOverTimeGet({ jobId, from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.hiresOverTime.set(res)),
      error: () => this.finishRequest(() => this.hiresOverTime.set(null)),
    });

    // 6. Pipeline Counts (Snapshot as-of-now)
    this.analyticsService.apiV1AnalyticsPipelineCountsGet({ jobId }).subscribe({
      next: (res) => this.finishRequest(() => this.pipelineCounts.set(res)),
      error: () => this.finishRequest(() => this.pipelineCounts.set(null)),
    });

    // 7. Time to First Posted (no jobId param)
    this.analyticsService.apiV1AnalyticsTimeToFirstPostedGet({ from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.timeToFirstPosted.set(res)),
      error: () => this.finishRequest(() => this.timeToFirstPosted.set(null)),
    });

    // 8. Offer Acceptance
    this.analyticsService.apiV1AnalyticsOfferAcceptanceGet({ jobId, from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.offerAcceptance.set(res)),
      error: () => this.finishRequest(() => this.offerAcceptance.set(null)),
    });

    // 9. Interviewer Load
    this.analyticsService.apiV1AnalyticsInterviewerLoadGet({ jobId, from, to }).subscribe({
      next: (res) => this.finishRequest(() => this.interviewerLoad.set(res)),
      error: () => this.finishRequest(() => this.interviewerLoad.set(null)),
    });

    // 10. Application Drop-off (requires jobId)
    if (activeJobId) {
      this.loadDropOff(activeJobId);
    } else {
      this.dropOff.set(null);
    }
  }

  loadDropOff(jobId: string): void {
    this.analyticsService.apiV1AnalyticsApplicationDropOffGet({ jobId }).subscribe({
      next: (res) => this.finishRequest(() => this.dropOff.set(res)),
      error: () => this.finishRequest(() => this.dropOff.set(null)),
    });
  }

  // Applies one report call's result, then flips `loading` off once every call kicked off by
  // the current loadAll() has settled (successfully or not) -- not just the first one to finish.
  private finishRequest(apply: () => void): void {
    apply();
    this.pendingRequests--;
    if (this.pendingRequests <= 0) {
      this.loading.set(false);
    }
  }

  /** True when the viewer may see the Spread tab (it carries rates and margin). */
  canSeeSpread(): boolean {
    return this.auth.hasPermission(Permission.ViewRates);
  }

  selectTab(tab: AnalyticsTab): void {
    this.tab.set(tab);
    this.writeTab(tab);
  }

  /** Puts the tab in the address (no history entry per click) so a reload or a shared link lands on it; the first tab leaves the address clean. */
  private writeTab(tab: AnalyticsTab): void {
    void this.router?.navigate([], { relativeTo: this.route, queryParams: { tab: tab === 'reports' ? null : tab }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  /** Arrow keys move between tabs (roving tabindex), as the WAI-ARIA tabs pattern asks. */
  onTabKey(event: KeyboardEvent, index: number): void {
    const step = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (!step) return;
    event.preventDefault();
    const tabs = this.tabs();
    const next = tabs[(index + step + tabs.length) % tabs.length];
    this.tab.set(next.id);
    this.writeTab(next.id);
    queueMicrotask(() => document.getElementById('analytics-tab-' + next.id)?.focus());
  }

  onFilterChange(): void {
    this.loadAll();
  }

  resetDateRange(): void {
    this.fromDate.set('');
    this.toDate.set('');
    this.loadAll();
  }

  // TIER0-CHUNK20-SPEC.md §6 -- looks up a report's ReportType from the real, fetched
  // report-catalog data first (matching AnalyticsController's own `report-name` path-segment
  // constants -- see AnalyticsService.GetReportCatalog), falling back to fallbackReportTypes
  // above only for the brief window before that call resolves, or if it errors.
  reportTypeOf(reportName: string): ReportTypeConstants | null {
    const fromCatalog = this.reportCatalog().find((r) => r.reportName === reportName)?.reportType;
    return fromCatalog ?? this.fallbackReportTypes[reportName] ?? null;
  }

  isReportType(reportName: string, type: ReportTypeConstants): boolean {
    return this.reportTypeOf(reportName) === type;
  }

  formatPercent(rate: number | null | undefined): string {
    if (rate === null || rate === undefined) {
      return 'Insufficient data';
    }
    return (rate * 100).toFixed(1) + '%';
  }

  formatDays(days: number | null | undefined): string {
    if (days === null || days === undefined) {
      return '—';
    }
    return days.toFixed(1) + ' days';
  }

  formatRating(rating: number | null | undefined): string {
    if (rating === null || rating === undefined) {
      return '—';
    }
    return rating.toFixed(1);
  }

  // TIER0-CHUNK20-SPEC.md session 2 -- fixed alongside the report-catalog grouping work
  // above: this switched on 0/1/2/3/4 (StageKindConstants' underlying C# ordinal values),
  // which matched the wire shape before commit 2ef12cd added a global
  // `JsonStringEnumConverter` to Program.cs. Every enum -- including PipelineStageCountModel's
  // own `kind` field -- has serialized as its string NAME ('Active', 'Hired', ...) since that
  // commit, so this always fell through to the `default: 'Stage'` case in practice; every
  // Pipeline Counts badge silently showed the wrong label. Switches on the real
  // StageKindConstants string values now. `shared/models/pipeline.ts`'s own PipelineStage.kind
  // had the same stale-assumption bug (a hand-written numeric StageKind enum, unused by any
  // real code path at the time) -- fixed in TIER0-CHUNK9-SPEC.md's Website chunk once the
  // board's drag-and-drop started reading it (PROGRESS.md, Chunk 9).
  getStageKindBadge(kind: StageKindConstants | null | undefined): { label: string; className: string } {
    switch (kind) {
      case StageKindConstants.Active:
        return { label: 'Active', className: 'kind-badge--active' };
      case StageKindConstants.Hired:
        return { label: 'Hired', className: 'kind-badge--hired' };
      case StageKindConstants.Rejected:
        return { label: 'Rejected', className: 'kind-badge--rejected' };
      case StageKindConstants.Withdrawn:
        return { label: 'Withdrawn', className: 'kind-badge--withdrawn' };
      case StageKindConstants.OnHold:
        return { label: 'On Hold', className: 'kind-badge--on-hold' };
      default:
        return { label: 'Stage', className: 'kind-badge--default' };
    }
  }
}
