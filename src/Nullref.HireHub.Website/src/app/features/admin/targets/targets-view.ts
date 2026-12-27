import { RecruiterTargetMetricConstants } from '../../../api/models/recruiter-target-metric-constants';
import { RecruiterTargetModel } from '../../../api/models/recruiter-target-model';
import { RecruiterTargetStatusConstants } from '../../../api/models/recruiter-target-status-constants';
import { addDays } from '../../analytics/flow/date-range';
import { targetNumber } from '../../../shared/components/charts/kpi-tile-model';

/**
 * Chunk 62b: the words of the Targets admin page, pure so they are unit tested without a component. A target is a weekly figure for one number, for one recruiter or the team default, from a date; the page says
 * in words (never colour alone) which row is in force, which is upcoming and which was replaced.
 */

export interface MetricChoice {
  value: RecruiterTargetMetricConstants;
  label: string;
  /** One line under the field. */
  help: string;
}

export const METRIC_CHOICES: MetricChoice[] = [
  { value: RecruiterTargetMetricConstants.Submittals, label: 'Submittals', help: 'Applications sent to the client each week.' },
  { value: RecruiterTargetMetricConstants.Interviews, label: 'Interviews', help: 'Applications that reach an interview each week.' },
  { value: RecruiterTargetMetricConstants.Offers, label: 'Offers', help: 'Applications that reach an offer each week.' },
  { value: RecruiterTargetMetricConstants.Starts, label: 'Starts', help: 'Placements recorded each week.' },
  { value: RecruiterTargetMetricConstants.Spread, label: 'Spread', help: 'Weekly gross profit (bill rate minus pay rate). Needs the View Rates permission.' },
];

/** The metrics a viewer may pick: Spread only with ViewRates. */
export function metricChoices(canViewRates: boolean): MetricChoice[] {
  return METRIC_CHOICES.filter((m) => canViewRates || m.value !== RecruiterTargetMetricConstants.Spread);
}

export function metricLabel(metric: RecruiterTargetMetricConstants): string {
  return METRIC_CHOICES.find((m) => m.value === metric)?.label ?? metric;
}

/** "10 a week", "2.5 a week", "$4,500 a week"; 0 reads as "No target". */
export function perWeekText(metric: RecruiterTargetMetricConstants, perWeek: number): string {
  if (perWeek === 0) return 'No target';
  const figure = metric === RecruiterTargetMetricConstants.Spread ? `$${perWeek.toLocaleString('en-US', { maximumFractionDigits: 2 })}` : targetNumber(perWeek);
  return `${figure} a week`;
}

export function whoText(row: RecruiterTargetModel): string {
  return row.userId ? (row.userName ?? 'Unknown user') : 'Team default';
}

const STATUS_TEXT: Record<RecruiterTargetStatusConstants, string> = {
  [RecruiterTargetStatusConstants.InForce]: 'In force',
  [RecruiterTargetStatusConstants.Upcoming]: 'Upcoming',
  [RecruiterTargetStatusConstants.Replaced]: 'Replaced',
};

/** A shape in front of the word, so a status is never told by colour alone. */
const STATUS_MARK: Record<RecruiterTargetStatusConstants, string> = {
  [RecruiterTargetStatusConstants.InForce]: '●',
  [RecruiterTargetStatusConstants.Upcoming]: '◔',
  [RecruiterTargetStatusConstants.Replaced]: '○',
};

export function statusText(status: RecruiterTargetStatusConstants): string {
  return STATUS_TEXT[status];
}

export function statusMark(status: RecruiterTargetStatusConstants): string {
  return STATUS_MARK[status];
}

/** The Monday of the week containing the ISO day (the default first day of a new target, so it covers the whole current week). */
export function mondayOf(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  const weekday = new Date(Date.UTC(y, m - 1, d)).getUTCDay();   // 0 = Sunday
  return addDays(iso, -((weekday + 6) % 7));
}

/** "5 Oct 2026" for an ISO day. */
export function dateText(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
}

/** The first problem with a form value, or null. Mirrors the server's range so the message appears before the round trip. */
export function validateTarget(metric: RecruiterTargetMetricConstants, perWeek: number | null, effectiveFrom: string): string | null {
  if (perWeek === null || Number.isNaN(perWeek)) return 'Enter the weekly target.';
  const max = metric === RecruiterTargetMetricConstants.Spread ? 10_000_000 : 10_000;
  if (perWeek < 0 || perWeek > max) return `The target must be between 0 and ${max.toLocaleString('en-US')} a week.`;
  if (!/^\d{4}-\d{2}-\d{2}$/.test(effectiveFrom)) return 'Pick the first day the target applies.';
  const year = Number(effectiveFrom.slice(0, 4));
  if (year < 2000 || year > 2100) return 'Pick a date between 2000 and 2100.';
  return null;
}
