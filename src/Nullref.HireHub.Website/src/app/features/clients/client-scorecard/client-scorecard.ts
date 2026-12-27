import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { ClientScorecardReportModel } from '../../../api/models/client-scorecard-report-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { KpiTileComponent } from '../../../shared/components/charts/kpi-tile/kpi-tile';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { ClientService } from '../../../shared/services/client.service';
import { ExportParams } from '../../../shared/utils/csv-export';
import { addDays, isoDay } from '../../analytics/flow/date-range';
import {
  AGENCY_NOTE,
  FigureRow,
  SCORECARD_DEFAULT_PRESET,
  SCORECARD_PRESETS,
  ScorecardPreset,
  buildFigureRows,
  describeScorecard,
  figureValueText,
  isEmptyScorecard,
  stripFigures,
  tileCaption,
  figureTrend,
} from './client-scorecard-model';
import { ClientScorecardFigureModel } from '../../../api/models/client-scorecard-figure-model';

/** One tile of the strip, ready to draw. */
interface StripTile {
  key: string;
  label: string;
  value: string;
  caption: string;
  note: string | null;
  series: number[] | null;
  labels: string[];
  noun: string;
  title: string;
}

/**
 * Chunk 65a: the client scorecard on a client's Summary tab (ViewAnalytics only, the page decides): a 30 / 90 / 180 day toggle, a strip of six KPI tiles (response time, submit to interview, submit to start, speed to submit,
 * fill rate, then GP per hour with ViewRates or submittals per start without), the agency comparison, an "All figures" table with every sample size, a one-sentence summary and a CSV export. It loads itself, lazily, so the page's
 * own load is untouched. Every number is the server's; a withheld figure prints "<5" and a money figure the viewer may not see is not drawn.
 */
@Component({
  selector: 'app-client-scorecard',
  standalone: true,
  imports: [KpiTileComponent, ExportCsvButtonComponent, SkeletonComponent],
  templateUrl: './client-scorecard.html',
  styleUrls: ['../../analytics/flow/flow-shared.scss', './client-scorecard.scss'],
})
export class ClientScorecardComponent implements OnInit {
  private readonly service = inject(ClientService);

  readonly clientId = input.required<string>();

  readonly presets = SCORECARD_PRESETS;
  readonly preset = signal<ScorecardPreset>(SCORECARD_DEFAULT_PRESET);
  readonly report = signal<ClientScorecardReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly agencyNote = AGENCY_NOTE;

  readonly empty = computed(() => {
    const r = this.report();
    return r ? isEmptyScorecard(r.client) : false;
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeScorecard(r) : '';
  });
  readonly tiles = computed<StripTile[]>(() => {
    const r = this.report();
    if (!r) return [];
    return stripFigures(r.client, r.canViewRates).map((f: ClientScorecardFigureModel) => {
      const trend = figureTrend(f, r.trendWeekEnds);
      return {
        key: f.figure,
        label: f.name,
        value: figureValueText(f, r.minimumSampleSize),
        caption: tileCaption(f),
        note: f.isSuppressed ? `Fewer than ${r.minimumSampleSize}` : f.sampleSize > 0 ? `from ${f.sampleSize}` : null,
        series: trend?.values ?? null,
        labels: trend?.labels ?? [],
        noun: trend?.noun ?? 'items',
        title: 'Last 13 weeks',
      };
    });
  });
  /** "3 Oct": the end of the 12 months the extension rate covers. */
  readonly extensionEnd = computed(() => {
    const r = this.report();
    return r ? shortDate(r.extensionTo) : '';
  });
  readonly rows = computed<FigureRow[]>(() => {
    const r = this.report();
    return r ? buildFigureRows(r.client, r.canViewRates, r.minimumSampleSize) : [];
  });

  private requestId = 0;

  ngOnInit(): void {
    this.load();
  }

  private range(): { from: string; to: string } {
    const to = isoDay(new Date());
    return { from: addDays(to, -(this.preset() - 1)), to };
  }

  /** Chunk 65a: the query of the CSV export, the trailing range on screen. */
  exportParams(): ExportParams {
    const range = this.range();
    return { Report: 'client-scorecard', ClientId: this.clientId(), From: range.from, To: range.to };
  }

  load(): void {
    const id = ++this.requestId;
    const range = this.range();
    this.loading.set(true);
    this.error.set(null);
    this.service.scorecard(this.clientId(), range.from, range.to).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('The client scorecard could not be loaded.');
        this.loading.set(false);
      },
    });
  }

  setPreset(days: ScorecardPreset): void {
    if (days === this.preset()) return;
    this.preset.set(days);
    this.load();
  }
}
