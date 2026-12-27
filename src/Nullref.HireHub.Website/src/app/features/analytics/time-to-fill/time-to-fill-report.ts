import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CardComponent } from '../../../shared/components/card/card';
import { HintComponent } from '../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { TimeToFillChartReportModel } from '../../../api/models/time-to-fill-chart-report-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { addDays, isoDay } from '../flow/date-range';
import {
  TTF_HEIGHT,
  TTF_MARGIN,
  TTF_MAX_RANGE_DAYS,
  TTF_WIDTH,
  buildTimeToFillChart,
  buildTtfTable,
  describeTimeToFill,
  describeTtfPoint,
  nearestTtfIndex,
  ttfDefaultRange,
  ttfValidateRange,
  ttfY,
} from './time-to-fill-model';

let nextId = 0;

/**
 * Chunk 63c "Time to fill" tab: a control chart of the hires of a date range. One dot per hire (x = the day hired, y = days from the application, or from the submittal to the client where the ticket's pipeline has that stage), the rolling
 * average of 10 hires as a line, plus and minus one standard deviation as a band, and a switch that hides the outliers. Clicking a dot (or pressing Enter on the one the arrow keys picked) opens the ticket. Identity never rests on colour: a
 * circle is counted from the application, a square from the submittal, a hollow heavy ring is an outlier; the line is solid and the band is hatched; the summary and a data table say the same in words. There are no candidate names in the
 * payload; the ticket lookup the link goes to decides what the viewer may see. Fewer than 5 hires shows only the count.
 */
@Component({
  selector: 'app-time-to-fill-report',
  standalone: true,
  imports: [FormsModule, RouterLink, CardComponent, HintComponent, SkeletonComponent, ExportCsvButtonComponent],
  templateUrl: './time-to-fill-report.html',
  styleUrls: ['../flow/flow-shared.scss', './time-to-fill-report.scss'],
})
export class TimeToFillReportComponent {
  private readonly analytics = inject(AnalyticsService);
  private readonly router = inject(Router);

  readonly uid = `ttf-${nextId++}`;
  readonly from = signal(ttfDefaultRange().from);
  readonly to = signal(ttfDefaultRange().to);
  readonly report = signal<TimeToFillChartReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly showOutliers = signal(true);
  readonly showTable = signal(false);
  readonly selectedIndex = signal<number | null>(null);

  readonly maxDays = TTF_MAX_RANGE_DAYS;
  readonly width = TTF_WIDTH;
  readonly height = TTF_HEIGHT;
  readonly margin = TTF_MARGIN;
  readonly bottom = TTF_HEIGHT - TTF_MARGIN.bottom;
  readonly right = TTF_WIDTH - TTF_MARGIN.right;

  readonly rangeError = computed(() => ttfValidateRange(this.from(), this.to()));
  readonly chart = computed(() => buildTimeToFillChart(this.report(), this.showOutliers()));
  readonly description = computed(() => {
    const model = this.chart();
    return model ? describeTimeToFill(model) : '';
  });
  readonly rows = computed(() => {
    const model = this.chart();
    return model ? buildTtfTable(model) : [];
  });
  readonly yTicks = computed(() => {
    const model = this.chart();
    return model ? model.yTicks.map((v) => ({ y: ttfY(v, model.yMax), label: String(v) })) : [];
  });
  readonly xTicks = computed(() => {
    const model = this.chart();
    if (!model) return [];
    return [
      { x: TTF_MARGIN.left, label: shortDate(model.from), anchor: 'start' },
      { x: this.right, label: shortDate(model.to), anchor: 'end' },
    ];
  });
  readonly bandId = computed(() => `${this.uid}-band`);
  readonly selected = computed(() => {
    const model = this.chart();
    const i = this.selectedIndex();
    return model && i !== null && model.points[i] ? { index: i, point: model.points[i], text: describeTtfPoint(model.points[i]) } : null;
  });
  readonly hasOutliers = computed(() => (this.report()?.outlierCount ?? 0) > 0);

  constructor() {
    this.load();
  }

  /** Chunk 59c: the query of the CSV export -- the dates on screen. */
  exportParams(): ExportParams {
    return { Report: 'time-to-fill-chart', From: this.from(), To: this.to() };
  }

  load(): void {
    if (this.rangeError()) return;
    this.loading.set(true);
    this.error.set(null);
    this.selectedIndex.set(null);
    this.analytics.apiV1AnalyticsTimeToFillChartGet({ from: this.from(), to: this.to() }).subscribe({
      next: (res) => {
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        this.report.set(null);
        this.error.set('The time to fill chart could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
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

  setShowOutliers(on: boolean): void {
    this.showOutliers.set(on);
    this.selectedIndex.set(null);
  }

  /** Clicking a dot opens its ticket. */
  open(ticketId: string): void {
    void this.router.navigate(['/tickets', ticketId]);
  }

  /** Nearest-dot selection: the pointer only has to be closest, not on the dot. */
  onPointerMove(event: PointerEvent): void {
    const model = this.chart();
    if (!model) return;
    const box = (event.currentTarget as SVGElement).getBoundingClientRect();
    if (box.width === 0) return;
    const x = ((event.clientX - box.left) / box.width) * TTF_WIDTH;
    const y = ((event.clientY - box.top) / box.height) * TTF_HEIGHT;
    this.selectedIndex.set(nearestTtfIndex(model.points, x, y));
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
    else if (event.key === 'Enter' && current !== null && model.points[current]) {
      event.preventDefault();
      this.open(model.points[current].ticketId);
    }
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

  /** A hollow ring needs the same size as the dot it replaces; kept here so the template has one place for marker geometry. */
  readonly markerSize = 5.5;
}
