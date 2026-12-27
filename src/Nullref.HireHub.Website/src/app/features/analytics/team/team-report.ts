import { Component, computed, inject, signal } from '@angular/core';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { HintComponent } from '../../../shared/components/hint/hint';
import { FunnelBarsChartComponent } from '../../../shared/components/charts/funnel-bars-chart/funnel-bars-chart';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { RecruiterConversionReportModel } from '../../../api/models/recruiter-conversion-report-model';
import { isoDay } from '../flow/date-range';
import {
  TEAM_DEFAULT_PRESET,
  TEAM_PRESETS,
  TeamPreset,
  TeamRow,
  TargetRowView,
  buildFunnelRows,
  buildFunnelSteps,
  buildTargetRows,
  buildTeamRows,
  describeTeam,
  ratioText,
  speedText,
  trailingRange,
} from './team-conversion-model';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';

/** Which presentation of the numbers is showing. */
export type TeamView = 'diagram' | 'table';

/**
 * Chunk 55b "Team" tab: "Who converts submittals to interviews, and who needs help?" One group of bars per recruiter (submittals, interviews, offers, starts, as a stepped funnel on one scale) with the
 * submit-to-interview ratio printed at the end of the row, sorted by placements as the server sends them, a 30 or 90 day toggle, and a switch to a table of the same numbers. A recruiter with fewer than
 * five submittals shows that number only: the server withholds the rest. A note under the chart says what the chart does not measure, so it is not used as a blunt ranking.
 */
@Component({
  selector: 'app-team-report',
  standalone: true,
  imports: [CardComponent, HintComponent, SkeletonComponent, FunnelBarsChartComponent, ExportCsvButtonComponent],
  templateUrl: './team-report.html',
  styleUrls: ['../flow/flow-shared.scss', './team-report.scss'],
})
export class TeamReportComponent {
  private readonly analytics = inject(AnalyticsService);

  readonly presets = TEAM_PRESETS;
  readonly preset = signal<TeamPreset>(TEAM_DEFAULT_PRESET);
  readonly report = signal<RecruiterConversionReportModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly view = signal<TeamView>('diagram');

  readonly steps = computed(() => {
    const r = this.report();
    return r ? buildFunnelSteps(r) : [];
  });
  readonly chartRows = computed(() => {
    const r = this.report();
    return r ? buildFunnelRows(r) : [];
  });
  readonly rows = computed<TeamRow[]>(() => {
    const r = this.report();
    return r ? buildTeamRows(r) : [];
  });
  /** Chunk 62b: progress against the weekly targets scaled to the range; empty (and the table not drawn) when no targets are set. */
  readonly targetRows = computed<TargetRowView[]>(() => {
    const r = this.report();
    return r ? buildTargetRows(r) : [];
  });
  readonly summary = computed(() => {
    const r = this.report();
    return r ? describeTeam(r) : '';
  });
  /** Chunk 65a: the whole team's speed to submit (no N is sent for the team, so a missing value is a dash). */
  readonly teamSpeed = computed(() => speedText(this.report()?.teamSpeedToSubmitDays, 0, 0));
  readonly hasSuppressed = computed(() => this.rows().some((row) => row.suppressed && !row.unassigned));
  readonly hasUnassigned = computed(() => this.rows().some((row) => row.unassigned));
  readonly ratioText = ratioText;

  private requestId = 0;

  constructor() {
    this.load();
  }

  /** Chunk 59c: the query of the CSV export -- the trailing range on screen. */
  exportParams(): ExportParams {
    const range = trailingRange(isoDay(new Date()), this.preset());
    return { Report: 'recruiter-conversion', From: range.from, To: range.to };
  }

  load(): void {
    const id = ++this.requestId;
    const range = trailingRange(isoDay(new Date()), this.preset());
    this.loading.set(true);
    this.error.set(null);
    this.analytics.apiV1AnalyticsRecruiterConversionGet({ from: range.from, to: range.to }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.report.set(res);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.report.set(null);
        this.error.set('The team conversion report could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  setPreset(days: TeamPreset): void {
    if (days === this.preset()) return;
    this.preset.set(days);
    this.load();
  }

  setView(view: TeamView): void {
    this.view.set(view);
  }

  /** The count of a step for a row, a dash for a row that is withheld. */
  cell(row: TeamRow, index: number): string {
    return row.counts ? String(row.counts[index] ?? 0) : '—';
  }
}
