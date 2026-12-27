import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { StageFlowReportModel } from '../../../api/models/stage-flow-report-model';
import { Job } from '../../../shared/models/job';
import {
  CHART_HEIGHT,
  CHART_WIDTH,
  MARGIN,
  bandPath,
  buildFlowChart,
  describeFlow,
  nearestDayIndex,
  shortDate,
  xForIndex,
  xTickIndexes,
  yForValue,
} from './flow-chart';
import { MAX_RANGE_DAYS, addDays, defaultRange, isoDay, validateRange } from './date-range';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';

/**
 * Chunk 52f "Flow" tab: cumulative flow for one job (tickets per stage at the end of each day), a stacked area chart in inline SVG (the page has
 * no chart library and this adds none). Colour is never the only signal: the legend names every band with its position number, the tooltip and a
 * data table list the same numbers, and the SVG has a text description. The server suppresses the series for jobs with fewer than five tickets;
 * this tab then explains that instead of drawing.
 */
@Component({
  selector: 'app-flow-report',
  standalone: true,
  imports: [FormsModule, CardComponent, SkeletonComponent, ExportCsvButtonComponent],
  templateUrl: './flow-report.html',
  styleUrl: './flow-shared.scss',
})
export class FlowReportComponent {
  private readonly analytics = inject(AnalyticsService);

  /** The jobs of the analytics page (the parent already loads them). */
  readonly jobs = input<Job[]>([]);

  readonly jobId = signal('');
  readonly from = signal(defaultRange().from);
  readonly to = signal(defaultRange().to);
  readonly report = signal<StageFlowReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly showTable = signal(false);
  readonly hoverIndex = signal<number | null>(null);

  readonly maxDays = MAX_RANGE_DAYS;
  readonly width = CHART_WIDTH;
  readonly height = CHART_HEIGHT;
  readonly margin = MARGIN;

  readonly rangeError = computed(() => validateRange(this.from(), this.to()));
  readonly chart = computed(() => buildFlowChart(this.report()));
  readonly jobTitle = computed(() => this.jobs().find((j) => j.id === this.jobId())?.title ?? 'this job');
  readonly description = computed(() => {
    const model = this.chart();
    return model ? describeFlow(model, this.jobTitle()) : '';
  });
  readonly paths = computed(() => {
    const model = this.chart();
    return model ? model.bands.map((band) => ({ band, d: bandPath(band, model) })) : [];
  });
  readonly xTicks = computed(() => {
    const model = this.chart();
    return model ? xTickIndexes(model.dates.length).map((i) => ({ x: xForIndex(i, model.dates.length), label: shortDate(model.dates[i]) })) : [];
  });
  readonly yTicks = computed(() => {
    const model = this.chart();
    return model ? model.yTicks.map((v) => ({ y: yForValue(v, model.yMax), label: String(v) })) : [];
  });
  /** y of the x axis, where the crosshair ends. */
  readonly bottom = MARGIN.top + (CHART_HEIGHT - MARGIN.top - MARGIN.bottom);

  readonly hover = computed(() => {
    const model = this.chart();
    const i = this.hoverIndex();
    if (!model || i === null) return null;
    return {
      index: i,
      x: xForIndex(i, model.dates.length),
      /** Left edge of the tooltip as a share of the chart width, flipped near the right edge so it stays inside. */
      leftPercent: (xForIndex(i, model.dates.length) / CHART_WIDTH) * 100,
      flip: i > model.dates.length * 0.6,
      date: model.dates[i],
      total: model.totals[i],
      rows: model.bands.map((b) => ({ band: b, count: b.counts[i] })).reverse(),
    };
  });

  constructor() {
    // Default to the first job once the parent has loaded them; a job the user picked is never overwritten.
    effect(() => {
      const list = this.jobs();
      untracked(() => {
        if (!this.jobId() && list.length > 0) {
          this.jobId.set(list[0].id);
          this.load();
        }
      });
    });
  }

  /** Chunk 59c: the query of the CSV export -- the job and dates on screen. */
  exportParams(): ExportParams {
    return { Report: 'stage-flow', JobId: this.jobId(), From: this.from(), To: this.to() };
  }

  load(): void {
    const jobId = this.jobId();
    if (!jobId || this.rangeError()) return;
    this.loading.set(true);
    this.error.set(null);
    this.hoverIndex.set(null);
    this.analytics.apiV1AnalyticsStageFlowGet({ jobId, from: this.from(), to: this.to() }).subscribe({
      next: (res) => {
        this.report.set(res);
        this.loading.set(false);
      },
      error: (err) => {
        this.report.set(null);
        this.error.set(err?.status === 404 ? 'This job could not be found, or you do not have access to it.' : 'The flow report could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  onJobChange(id: string): void {
    this.jobId.set(id);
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

  onPointerMove(event: PointerEvent): void {
    const model = this.chart();
    const svg = event.currentTarget as SVGElement;
    if (!model) return;
    const box = svg.getBoundingClientRect();
    if (box.width === 0) return;
    const x = ((event.clientX - box.left) / box.width) * CHART_WIDTH;
    this.hoverIndex.set(nearestDayIndex(x, model.dates.length));
  }

  onKey(event: KeyboardEvent): void {
    const model = this.chart();
    if (!model) return;
    const last = model.dates.length - 1;
    const current = this.hoverIndex();
    let next: number | null = null;
    if (event.key === 'ArrowRight') next = current === null ? 0 : Math.min(last, current + 1);
    else if (event.key === 'ArrowLeft') next = current === null ? last : Math.max(0, current - 1);
    else if (event.key === 'Home') next = 0;
    else if (event.key === 'End') next = last;
    else if (event.key === 'Escape') this.hoverIndex.set(null);
    if (next !== null) {
      event.preventDefault();
      this.hoverIndex.set(next);
    }
  }

  clearHover(): void {
    this.hoverIndex.set(null);
  }

  dayLabel(iso: string): string {
    return shortDate(iso);
  }
}
