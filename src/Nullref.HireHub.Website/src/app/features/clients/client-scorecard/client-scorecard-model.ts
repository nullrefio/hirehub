import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { ClientScorecardFigureModel } from '../../../api/models/client-scorecard-figure-model';
import { ClientScorecardModel } from '../../../api/models/client-scorecard-model';
import { ClientScorecardReportModel } from '../../../api/models/client-scorecard-report-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { addDays, rangeLength } from '../../analytics/flow/date-range';
import { dollars } from '../../analytics/spread/spread-model';

/**
 * Chunk 65a: the pure part of the client scorecard (the strip on a client's Summary tab, its "All figures" table and the Scorecards view of the client list). No Angular, no DOM.
 * The server decides every number, every sample size and every suppression: nothing here computes a rate. A suppressed figure is printed "<5" (the minimum sample size), a money figure the viewer may not see
 * (no ViewRates) is left out altogether rather than shown as "<5", and a rate over no starts says "no starts".
 */

/** The ranges the toggle offers, in days (the trailing days ending today). */
export const SCORECARD_PRESETS = [30, 90, 180] as const;
export type ScorecardPreset = (typeof SCORECARD_PRESETS)[number];
export const SCORECARD_DEFAULT_PRESET: ScorecardPreset = 90;

/** The five tiles every viewer sees, in order; the sixth is GP per hour with ViewRates, submittals per start without. */
export const STRIP_FIGURES: readonly F[] = [F.ResponseDays, F.SubmitToInterview, F.SubmitToStart, F.SpeedToSubmitDays, F.FillRate];

export const AGENCY_NOTE = 'Agency figures include this client.';

/** Figures counted in days (shorter is better): the comparison says "faster" or "slower". */
const DAY_FIGURES: readonly F[] = [F.ResponseDays, F.SpeedToSubmitDays];
/** Figures that are a 0..1 share, printed as a whole percent. */
const SHARE_FIGURES: readonly F[] = [F.SubmitToInterview, F.SubmitToStart, F.FillRate, F.ExtensionRate];

export function figureOf(client: ClientScorecardModel, figure: F): ClientScorecardFigureModel | null {
  return client.figures.find((f) => f.figure === figure) ?? null;
}

/** The figures the viewer may see: money figures go when the viewer lacks ViewRates (the server sends them empty). */
export function visibleFigures(client: ClientScorecardModel, canViewRates: boolean): ClientScorecardFigureModel[] {
  return client.figures.filter((f) => canViewRates || !f.isMoney);
}

/** The tiles of the strip, in order (six, fewer if the server omitted one). */
export function stripFigures(client: ClientScorecardModel, canViewRates: boolean): ClientScorecardFigureModel[] {
  const wanted = [...STRIP_FIGURES, canViewRates ? F.GpPerHour : F.SubmittalsPerStart];
  return wanted.flatMap((id) => {
    const f = figureOf(client, id);
    return f ? [f] : [];
  });
}

const oneDecimal = (n: number) => String(Math.round(n * 10) / 10);

/** A number in the figure's unit, with no suppression applied ("2.1 days", "38%", "$14.20/hr", "3.2 per start", "$18,400"). */
export function unitText(figure: F, value: number): string {
  if (DAY_FIGURES.includes(figure)) return `${oneDecimal(value)} days`;
  if (SHARE_FIGURES.includes(figure)) return `${Math.round(value * 100)}%`;
  switch (figure) {
    case F.GpPerHour:
      return `$${value.toFixed(2)}/hr`;
    case F.SubmittalsPerStart:
      return `${oneDecimal(value)} per start`;
    default:
      return dollars(value);
  }
}

/** The client's value as printed: "<5" when suppressed, "no starts" for submittals per start without a start, a dash when there is nothing to show. */
export function figureValueText(f: ClientScorecardFigureModel, minimum = 5): string {
  if (f.isSuppressed) return `<${minimum}`;
  if (f.value === null || f.value === undefined) return f.figure === F.SubmittalsPerStart ? 'no starts' : '—';
  return unitText(f.figure, f.value);
}

/** "agency 1.4 days"; a dash when the agency has no value for the figure. */
export function agencyText(f: ClientScorecardFigureModel): string {
  return f.agencyValue === null || f.agencyValue === undefined ? 'agency —' : `agency ${unitText(f.figure, f.agencyValue)}`;
}

/**
 * Words for how the client compares with the agency: "faster than the agency" / "slower than the agency" for days, "higher" / "lower" otherwise, "about the same as the agency" within 10%.
 * Null when either side is missing or withheld. `higherIsBetter` only picks the words: a day figure is "faster" when it is lower because shorter is better.
 */
export function comparisonWord(f: ClientScorecardFigureModel): string | null {
  if (f.isSuppressed || f.value === null || f.value === undefined || f.agencyValue === null || f.agencyValue === undefined) return null;
  const diff = f.value - f.agencyValue;
  if (Math.abs(diff) <= Math.abs(f.agencyValue) * 0.1) return 'about the same as the agency';
  const higher = diff > 0;
  if (DAY_FIGURES.includes(f.figure) && !f.higherIsBetter) return higher ? 'slower than the agency' : 'faster than the agency';
  return higher ? 'higher than the agency' : 'lower than the agency';
}

/** The tile caption: the comparison and the agency's number, or the agency's number alone. */
export function tileCaption(f: ClientScorecardFigureModel): string {
  const word = comparisonWord(f);
  return word ? `${word} (${agencyText(f)})` : agencyText(f);
}

/**
 * The sparkline values of a 13-week trend: leading empty weeks are dropped, a later empty week repeats the last known value (so the line never dips to a false zero), and fewer than 4 points is no trend (null).
 * The labels are the week-end dates of the same weeks, so both arrays have the same length.
 */
export function trendSeries(trend: readonly (number | null | undefined)[] | null | undefined): number[] | null {
  const trimmed = trendTrim(trend);
  return trimmed && trimmed.values.length >= 4 ? trimmed.values : null;
}

function trendTrim(trend: readonly (number | null | undefined)[] | null | undefined): { values: number[]; offset: number } | null {
  if (!trend || trend.length === 0) return null;
  const first = trend.findIndex((v) => v !== null && v !== undefined);
  if (first < 0) return null;
  const values: number[] = [];
  let last = 0;
  for (let i = first; i < trend.length; i++) {
    const v = trend[i];
    if (v !== null && v !== undefined) last = v;
    values.push(last);
  }
  return { values, offset: first };
}

/** The labels matching `trendSeries`: the first day of each kept week ("4 Oct"), since the sparkline's words say "week of ...". The server's trend dates are week ends. */
export function trendLabels(trend: readonly (number | null | undefined)[] | null | undefined, weekEnds: readonly string[]): string[] {
  const trimmed = trendTrim(trend);
  if (!trimmed || trimmed.values.length < 4) return [];
  return trimmed.values.map((_, i) => {
    const end = weekEnds[trimmed.offset + i];
    return end ? shortDate(addDays(end, -6)) : '';
  });
}

/** What a sparkline counts for each figure, in the plural, for its text alternative ("number of days: 1.2, 1.4 ..."). */
export function trendNoun(figure: F): string {
  if (DAY_FIGURES.includes(figure)) return 'days';
  if (SHARE_FIGURES.includes(figure)) return 'percent';
  if (figure === F.SubmittalsPerStart) return 'submittals per start';
  return figure === F.GpPerHour ? 'dollars per hour' : 'dollars';
}

/** The trend of one figure ready for a sparkline: shares are shown as whole percents so the words read "43", not "0.43". Nothing when the figure is withheld or has fewer than 4 points. */
export function figureTrend(f: ClientScorecardFigureModel, weekEnds: readonly string[]): { values: number[]; labels: string[]; noun: string } | null {
  if (f.isSuppressed) return null;
  const raw = trendSeries(f.trend);
  if (!raw) return null;
  const values = SHARE_FIGURES.includes(f.figure) ? raw.map((v) => Math.round(v * 100)) : raw.map((v) => Math.round(v * 100) / 100);
  return { values, labels: trendLabels(f.trend, weekEnds), noun: trendNoun(f.figure) };
}

export interface FigureRow {
  figure: F;
  name: string;
  description: string;
  valueText: string;
  sampleSize: number;
  agencyText: string;
  agencySampleSize: number;
  comparison: string | null;
  suppressed: boolean;
}

/** The "All figures" table: one row per visible figure (client value, N, agency value, agency N). The agency column prints a plain value, without the word "agency". */
export function buildFigureRows(client: ClientScorecardModel, canViewRates: boolean, minimum = 5): FigureRow[] {
  return visibleFigures(client, canViewRates).map((f) => ({
    figure: f.figure,
    name: f.name,
    description: f.description,
    valueText: figureValueText(f, minimum),
    sampleSize: f.sampleSize,
    agencyText: f.agencyValue === null || f.agencyValue === undefined ? '—' : unitText(f.figure, f.agencyValue),
    agencySampleSize: f.agencySampleSize,
    comparison: comparisonWord(f),
    suppressed: f.isSuppressed,
  }));
}

/** True when the client had nothing in the range: no submittal, no start and no sample on any range figure (the 12-month extension rate does not count). */
export function isEmptyScorecard(client: ClientScorecardModel): boolean {
  return client.submittalCount === 0 && client.startCount === 0 && client.figures.every((f) => f.figure === F.ExtensionRate || f.sampleSize === 0);
}

/** The days a report covers, both ends counted. */
export function reportDays(report: { from: string; to: string }): number {
  return rangeLength(report.from, report.to);
}

/**
 * One sentence saying what the strip shows (the 52f pattern): the response time and the share of submittals that started, each against the agency. Withheld figures are named as such, never guessed.
 */
export function describeScorecard(report: ClientScorecardReportModel): string {
  const days = reportDays(report);
  const min = report.minimumSampleSize;
  const name = report.client.name;
  const lead = `Over the last ${days} days ${name}`;
  const response = figureOf(report.client, F.ResponseDays);
  const start = figureOf(report.client, F.SubmitToStart);

  const parts: string[] = [];
  const part = (f: ClientScorecardFigureModel | null, make: (value: string, agency: string) => string) => {
    if (!f) return;
    if (f.isSuppressed) parts.push(make(`fewer than ${min} samples`, ''));
    else if (f.value !== null && f.value !== undefined) parts.push(make(unitText(f.figure, f.value), f.agencyValue === null || f.agencyValue === undefined ? '' : ` (agency ${unitText(f.figure, f.agencyValue)})`));
  };
  part(response, (v, a) => (a === '' && v.startsWith('fewer') ? `has too few answered submittals to compare (${v})` : `answered submittals in ${v}${a}`));
  part(start, (v, a) => (a === '' && v.startsWith('fewer') ? `has too few submittals to say how many started (${v})` : `${v} of submittals started${a}`));

  if (parts.length === 0) return `${lead} had too few submittals or starts for a fair figure (fewer than ${min}).`;
  return `${lead} ${parts.join(' and ')}.`;
}
