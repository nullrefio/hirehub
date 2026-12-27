import { DeskMetricConstants } from '../../../api/models/desk-metric-constants';
import { RecruiterConversionReportModel } from '../../../api/models/recruiter-conversion-report-model';
import { RecruiterConversionRowModel } from '../../../api/models/recruiter-conversion-row-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { isGoalValue } from '../../../shared/components/charts/goal-line-model';
import { targetNumber } from '../../../shared/components/charts/kpi-tile-model';
import { FunnelGoal, FunnelPattern, FunnelRowInput, FunnelStep } from '../../../shared/components/charts/funnel-bars-model';
import { addDays } from '../flow/date-range';

/**
 * Chunk 55b: the pure part of the "Team" tab: turns the API report into the funnel chart's steps and rows, the table rows and the one-sentence summary. No Angular, no DOM, so it is unit tested on its own.
 * The server withholds every number of a recruiter with fewer than the minimum sample of submittals except that count, so nothing here computes a rate of its own: the ratios printed are the server's.
 */

/** The two ranges the toggle offers, in days (the trailing days ending today). */
export const TEAM_PRESETS = [30, 90] as const;
export type TeamPreset = (typeof TEAM_PRESETS)[number];
export const TEAM_DEFAULT_PRESET: TeamPreset = 90;

/** The first and last day of the trailing `days` days ending on `to`. */
export function trailingRange(to: string, days: number): { from: string; to: string } {
  return { from: addDays(to, -(days - 1)), to };
}

/**
 * Colour token and fill pattern of each step. Every step has its own colour AND texture, and is named in the legend and in each row's label, so the chart never relies on colour alone.
 * The colours are the chart tokens of styles.scss (--chart-series-N).
 */
export const STEP_STYLE: Record<DeskMetricConstants, { slot: number; pattern: FunnelPattern }> = {
  [DeskMetricConstants.Submittals]: { slot: 1, pattern: 'solid' },
  [DeskMetricConstants.Interviews]: { slot: 2, pattern: 'stripes' },
  [DeskMetricConstants.Offers]: { slot: 4, pattern: 'dots' },
  [DeskMetricConstants.Starts]: { slot: 3, pattern: 'cross' },
};

export function buildFunnelSteps(report: RecruiterConversionReportModel): FunnelStep[] {
  return report.steps.map((s) => ({ key: s.step, label: s.name, slot: STEP_STYLE[s.step]?.slot ?? 1, pattern: STEP_STYLE[s.step]?.pattern ?? 'solid' }));
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** "40%" for a 0..1 ratio (whole percent: a ratio of a handful of people does not deserve a decimal). */
export function ratioText(ratio: number | null | undefined): string {
  return ratio === null || ratio === undefined ? '—' : `${Math.round(ratio * 100)}%`;
}

export function rowKey(row: RecruiterConversionRowModel): string {
  return row.recruiterUserId ?? 'unassigned';
}

/** Words for a row, read out by a screen reader and shown as its tooltip. Counts only for a row that is not withheld. */
export function rowAriaLabel(row: RecruiterConversionRowModel, report: RecruiterConversionReportModel): string {
  const who = row.isUnassigned ? 'Unassigned (no recruiter on record)' : row.name;
  if (row.isSuppressed) {
    return `${who}: ${plural(row.submittalCount, 'submittal', 'submittals')}. Fewer than ${report.minimumSampleSize}, so the other numbers and the submit-to-interview ratio are withheld.`;
  }
  const parts = report.steps.map((s, i) => `${row.stepCounts[i] ?? 0} ${s.name.toLowerCase()}`).join(', ');
  const targets = report.steps.flatMap((s) => {
    const goal = stepTarget(row, s.step);
    return goal ? [`${s.name.toLowerCase()} ${targetNumber(goal)}`] : [];
  });
  const targetText = targets.length ? ` Targets for the range: ${targets.join(', ')}.` : '';
  return `${who}: ${parts}. Submit-to-interview ratio ${ratioText(row.submitToInterviewRatio)}.${targetText}`;
}

/** Chunk 62c: the recruiter's target for a step, scaled to the report's range by the server; null when there is none. */
export function stepTarget(row: RecruiterConversionRowModel, step: DeskMetricConstants): number | null {
  const found = (row.targets ?? []).find((t) => t.metric === step);
  return found && isGoalValue(found.target) ? found.target : null;
}

/** Chunk 62c: the dashed ticks of a row, one per step in step order (null for a step without a target). Empty when the row has none. */
export function rowGoals(row: RecruiterConversionRowModel, report: RecruiterConversionReportModel): (FunnelGoal | null)[] {
  const goals = report.steps.map((s) => {
    const value = stepTarget(row, s.step);
    return value === null ? null : { value, label: `target ${targetNumber(value)}` };
  });
  return goals.some((g) => g !== null) ? goals : [];
}

export function buildFunnelRows(report: RecruiterConversionReportModel): FunnelRowInput[] {
  return report.recruiters.map((row) => ({
    key: rowKey(row),
    label: row.isUnassigned ? 'Unassigned' : row.name,
    counts: row.isSuppressed ? null : row.stepCounts,
    note: row.isSuppressed ? `${plural(row.submittalCount, 'submittal', 'submittals')}: too few to compare` : null,
    endText: row.isSuppressed ? 'withheld' : `${ratioText(row.submitToInterviewRatio)} to interview`,
    ariaLabel: rowAriaLabel(row, report),
    goals: row.isSuppressed || row.isUnassigned ? [] : rowGoals(row, report),
  }));
}

export interface TeamRow {
  key: string;
  name: string;
  unassigned: boolean;
  /** N: submittals, always shown. */
  submittals: number;
  /** Fewer submittals than the minimum sample size: only N is shown. */
  suppressed: boolean;
  /** Counts per step in the order of the report's steps; null when suppressed. */
  counts: number[] | null;
  placements: number | null;
  ratio: number | null;
  /** Chunk 65a: median days from an opening to the recruiter's first submittal ("1.4 days", "<5" when fewer than the minimum, "—" when none). */
  speedToSubmit: string;
}

/** Chunk 65a: one decimal and the unit, "1.4 days"; "1 day" is not special-cased because a median is rarely whole. */
export function speedText(days: number | null | undefined, count: number, minimum: number): string {
  if (days !== null && days !== undefined) return `${Math.round(days * 10) / 10} days`;
  return count > 0 && count < minimum ? `<${minimum}` : '—';
}

export function buildTeamRows(report: RecruiterConversionReportModel): TeamRow[] {
  return report.recruiters.map((r) => ({
    key: rowKey(r),
    name: r.isUnassigned ? 'Unassigned (no recruiter on record)' : r.name,
    unassigned: r.isUnassigned,
    submittals: r.submittalCount,
    suppressed: r.isSuppressed,
    counts: r.isSuppressed ? null : r.stepCounts,
    placements: r.isSuppressed ? null : (r.placementCount ?? 0),
    ratio: r.isSuppressed ? null : (r.submitToInterviewRatio ?? null),
    speedToSubmit: r.isSuppressed ? '—' : speedText(r.speedToSubmitDays, r.speedToSubmitCount, report.minimumSampleSize),
  }));
}

/**
 * One sentence saying what the chart shows (the 52f pattern): the team's submit-to-interview ratio, and who is highest and lowest among the recruiters big enough to judge. It states counts as well as ratios,
 * never gives a number for a recruiter below the minimum sample, and does not rank anyone: it says nothing about why.
 */
export function describeTeam(report: RecruiterConversionReportModel): string {
  const range = `${shortDate(report.from)} to ${shortDate(report.to)}`;
  const [submittals = 0, interviews = 0, , starts = 0] = report.teamStepCounts;
  if (submittals + interviews + starts === 0 && report.recruiters.length === 0) {
    return `No submittals, interviews, offers or starts between ${range}.`;
  }

  const head =
    report.teamSubmitToInterviewRatio === null || report.teamSubmitToInterviewRatio === undefined
      ? `${plural(submittals, 'submittal', 'submittals')} between ${range}, too few for a team ratio`
      : `${plural(submittals, 'submittal', 'submittals')} between ${range}, ${interviews} of them reaching an interview (${ratioText(report.teamSubmitToInterviewRatio)})`;

  const judged = report.recruiters.filter((r) => !r.isSuppressed && !r.isUnassigned && r.submitToInterviewRatio !== null && r.submitToInterviewRatio !== undefined);
  const withheld = report.recruiters.filter((r) => r.isSuppressed && !r.isUnassigned).length;
  const tail: string[] = [];
  if (judged.length >= 2) {
    const ratio = (r: RecruiterConversionRowModel) => r.submitToInterviewRatio ?? 0;
    const high = judged.reduce((a, b) => (ratio(b) > ratio(a) ? b : a));
    const low = judged.reduce((a, b) => (ratio(b) < ratio(a) ? b : a));
    if (ratio(high) !== ratio(low)) {
      tail.push(`among recruiters with at least ${report.minimumSampleSize} submittals, ${high.name} has the highest submit-to-interview ratio (${ratioText(high.submitToInterviewRatio)}) and ${low.name} the lowest (${ratioText(low.submitToInterviewRatio)})`);
    }
  }
  if (withheld > 0) {
    tail.push(
      withheld === 1
        ? `1 recruiter has fewer than ${report.minimumSampleSize} submittals and shows only that number`
        : `${withheld} recruiters have fewer than ${report.minimumSampleSize} submittals and show only that number`,
    );
  }
  const goals = report.hasTargets ? ` Dashed ticks on the bars mark each recruiter's target for the range; the Against target table lists them.` : '';
  return `${head}${tail.length ? `; ${tail.join('; ')}` : ''}.${goals}`;
}

/** One cell of the "against target" table: a step of one recruiter. */
export interface TargetCellView {
  /** True when the recruiter has a target for this step in the range. */
  hasTarget: boolean;
  /** "12 / 14.3" (result and target), "target 14.3" for a row whose results are withheld, "—" without a target. */
  figures: string;
  /** "84% of target"; empty without a target and for a withheld row. */
  percentText: string;
  /** True when the result is at or above the target (always false when withheld or without a target). */
  met: boolean;
  /** Words for a screen reader and the tooltip. */
  ariaLabel: string;
}

export interface TargetRowView {
  key: string;
  name: string;
  /** One cell per step of the report, in the order of its steps. */
  cells: TargetCellView[];
}

/**
 * Chunk 62b: the rows of the "against target" table. The server scales each weekly target to the report's range (weekly / 7 per day, each day at the target in force that day) and sends the result and the percent, so nothing
 * here computes a rate of its own. A row below the minimum sample keeps its target but shows no result and no percent (the server withholds both). Returns nothing when no row has a target, so the table is not drawn and the
 * tab looks as it did. The Unassigned row never has targets and is left out.
 */
export function buildTargetRows(report: RecruiterConversionReportModel): TargetRowView[] {
  if (!report.hasTargets) return [];
  return report.recruiters
    .filter((r) => !r.isUnassigned)
    .map((row) => ({
      key: rowKey(row),
      name: row.name,
      cells: report.steps.map((step) => {
        const progress = (row.targets ?? []).find((t) => t.metric === step.step);
        const noun = step.name.toLowerCase();
        if (!progress) {
          return { hasTarget: false, figures: '—', percentText: '', met: false, ariaLabel: `${row.name}, ${noun}: no target.` };
        }
        const target = targetNumber(progress.target);
        if (progress.actual === null || progress.actual === undefined) {
          return {
            hasTarget: true,
            figures: `target ${target}`,
            percentText: '',
            met: false,
            ariaLabel: `${row.name}, ${noun}: target ${target} for the range. Result withheld: fewer than ${report.minimumSampleSize} submittals.`,
          };
        }
        const percent = progress.percentOfTarget ?? 0;
        return {
          hasTarget: true,
          figures: `${progress.actual} / ${target}`,
          percentText: `${percent}% of target`,
          met: progress.actual >= progress.target,
          ariaLabel: `${row.name}, ${noun}: ${progress.actual} of a target of ${target} for the range, ${percent}% of target${progress.isPersonal ? ' (their own target)' : ' (the team target)'}.`,
        };
      }),
    }));
}

