import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CardComponent } from '../../../shared/components/card/card';
import { GoalLineComponent } from '../../../shared/components/charts/goal-line/goal-line';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { StageDurationsReportModel } from '../../../api/models/stage-durations-report-model';
import { Job } from '../../../shared/models/job';
import { PipelineStage } from '../../../shared/models/pipeline';
import { PipelineService } from '../../../shared/services/pipeline.service';
import {
  CHART_HEIGHT,
  CHART_WIDTH,
  MARGIN,
  buildDurationChart,
  describeDurations,
  nearestPointIndex,
  shortDate,
  yForValue,
} from './flow-chart';
import { MAX_RANGE_DAYS, addDays, defaultRange, isoDay, validateRange } from './date-range';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';

/**
 * Chunk 52f "Stage time" tab: one dot per completed stay in one stage (x = the day the ticket left the stage, y = days it had been there), the
 * average as a solid line, the rolling average over 10 stays as a second line and the stage's TargetDays as a dashed reference line.
 *
 * Identity never rests on colour alone: lines differ in style (solid / heavier / dashed) and carry text labels or legend entries, stays over the
 * target are diamonds instead of circles, and a data table lists every stay. There are NO candidate names anywhere in this payload; a stay links to
 * its ticket by id (`/tickets/:id`), where the ordinary permission-checked lookup decides what the viewer sees.
 */
@Component({
  selector: 'app-stage-time-report',
  standalone: true,
  imports: [FormsModule, RouterLink, CardComponent, GoalLineComponent, SkeletonComponent, ExportCsvButtonComponent],
  templateUrl: './stage-time-report.html',
  styleUrls: ['./flow-shared.scss', './stage-time-report.scss'],
})
export class StageTimeReportComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly pipelines = inject(PipelineService);

  readonly jobs = input<Job[]>([]);

  readonly jobId = signal('');
  readonly stageId = signal('');
  readonly stages = signal<PipelineStage[]>([]);
  readonly from = signal(defaultRange().from);
  readonly to = signal(defaultRange().to);
  readonly report = signal<StageDurationsReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly showTable = signal(false);
  readonly selectedIndex = signal<number | null>(null);

  readonly maxDays = MAX_RANGE_DAYS;
  readonly width = CHART_WIDTH;
  readonly height = CHART_HEIGHT;
  readonly margin = MARGIN;
  readonly bottom = MARGIN.top + (CHART_HEIGHT - MARGIN.top - MARGIN.bottom);
  readonly right = CHART_WIDTH - MARGIN.right;

  readonly rangeError = computed(() => validateRange(this.from(), this.to()));
  readonly chart = computed(() => buildDurationChart(this.report()));
  readonly jobTitle = computed(() => this.jobs().find((j) => j.id === this.jobId())?.title ?? 'this job');
  readonly stageName = computed(() => this.stages().find((s) => s.id === this.stageId())?.name ?? this.report()?.stageName ?? 'this stage');
  readonly description = computed(() => {
    const model = this.chart();
    return model ? describeDurations(model, this.stageName(), this.jobTitle()) : '';
  });
  readonly yTicks = computed(() => {
    const model = this.chart();
    return model ? model.yTicks.map((v) => ({ y: yForValue(v, model.yMax), label: String(v) })) : [];
  });
  readonly xTicks = computed(() => {
    const model = this.chart();
    if (!model) return [];
    return [
      { x: MARGIN.left, label: shortDate(model.from), anchor: 'start' },
      { x: this.right, label: shortDate(model.to), anchor: 'end' },
    ];
  });
  readonly overTargetCount = computed(() => this.chart()?.points.filter((p) => p.overTarget).length ?? 0);
  readonly selected = computed(() => {
    const model = this.chart();
    const i = this.selectedIndex();
    return model && i !== null ? { index: i, point: model.points[i] } : null;
  });

  constructor() {
    effect(() => {
      const list = this.jobs();
      untracked(() => {
        if (!this.jobId() && list.length > 0) {
          this.selectJob(list[0].id);
        }
      });
    });
  }

  /** A job's stages come from its pipeline; the first one is selected until the user picks another. */
  private selectJob(jobId: string): void {
    this.jobId.set(jobId);
    this.report.set(null);
    this.error.set(null);
    this.selectedIndex.set(null);
    const pipelineId = this.jobs().find((j) => j.id === jobId)?.pipelineId;
    this.pipelines.list().subscribe({
      next: (all) => {
        if (this.jobId() !== jobId) return;
        const stages = [...(all.find((p) => p.id === pipelineId)?.stages ?? [])].sort((a, b) => a.ordinal - b.ordinal);
        this.stages.set(stages);
        this.stageId.set(stages[0]?.id ?? '');
        this.load();
      },
      error: () => {
        this.stages.set([]);
        this.stageId.set('');
        this.error.set('The stages of this job could not be loaded. Try again.');
      },
    });
  }

  /** Chunk 59c: the query of the CSV export -- the job, stage and dates on screen. */
  exportParams(): ExportParams {
    return { Report: 'stage-durations', JobId: this.jobId(), StageId: this.stageId(), From: this.from(), To: this.to() };
  }

  load(): void {
    const jobId = this.jobId();
    const stageId = this.stageId();
    if (!jobId || !stageId || this.rangeError()) return;
    this.loading.set(true);
    this.error.set(null);
    this.selectedIndex.set(null);
    this.analytics.apiV1AnalyticsStageDurationsGet({ jobId, stageId, from: this.from(), to: this.to() }).subscribe({
      next: (res) => {
        this.report.set(res);
        this.loading.set(false);
      },
      error: (err) => {
        this.report.set(null);
        this.error.set(err?.status === 404 ? 'This job or stage could not be found, or you do not have access to it.' : 'The stage time report could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  onJobChange(id: string): void {
    this.selectJob(id);
  }

  onStageChange(id: string): void {
    this.stageId.set(id);
    this.load();
  }

  onFromChange(value: string): void {
    this.from.set(value);
    this.load();
  }

  onToChange(value: string): void {
    this.to.set(value);
    this.load();
  }

  preset(days: number): void {
    const to = isoDay(new Date());
    this.to.set(to);
    this.from.set(addDays(to, -(days - 1)));
    this.load();
  }

  /** Nearest-dot selection: the pointer only has to be closest, not on the 8px dot. */
  onPointerMove(event: PointerEvent): void {
    const model = this.chart();
    if (!model) return;
    const box = (event.currentTarget as SVGElement).getBoundingClientRect();
    if (box.width === 0) return;
    const x = ((event.clientX - box.left) / box.width) * CHART_WIDTH;
    const y = ((event.clientY - box.top) / box.height) * CHART_HEIGHT;
    this.selectedIndex.set(nearestPointIndex(model.points, x, y));
  }

  onKey(event: KeyboardEvent): void {
    const model = this.chart();
    if (!model) return;
    const last = model.points.length - 1;
    const current = this.selectedIndex();
    let next: number | null = null;
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') next = current === null ? 0 : Math.min(last, current + 1);
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') next = current === null ? last : Math.max(0, current - 1);
    else if (event.key === 'Home') next = 0;
    else if (event.key === 'End') next = last;
    else if (event.key === 'Escape') this.selectedIndex.set(null);
    if (next !== null) {
      event.preventDefault();
      this.selectedIndex.set(next);
    }
  }

  clearSelection(): void {
    this.selectedIndex.set(null);
  }

  dayLabel(iso: string): string {
    return shortDate(iso);
  }

  /** A diamond of half-diagonal 5 around (x, y): the marker of a stay over target. */
  diamond(x: number, y: number): string {
    const r = 5.5;
    return `M${x},${y - r}L${x + r},${y}L${x},${y + r}L${x - r},${y}Z`;
  }
}
