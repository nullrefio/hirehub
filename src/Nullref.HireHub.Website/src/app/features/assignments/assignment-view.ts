import { AssignmentModel } from '../../api/models/assignment-model';
import { AssignmentRatePeriodConstants } from '../../api/models/assignment-rate-period-constants';
import { AssignmentStatusConstants } from '../../api/models/assignment-status-constants';
import { IconName } from '../../shared/components/icon/icon';

/**
 * Pure helpers behind the assignment panel and the candidate's Assignments tab (Chunk 54a). Status is always shown as words plus an icon, never by colour alone.
 */

export interface AssignmentStatusView {
  label: string;
  icon: IconName;
  /** One short sentence for the tooltip and screen readers. */
  hint: string;
}

const STATUS: Record<AssignmentStatusConstants, AssignmentStatusView> = {
  [AssignmentStatusConstants.Scheduled]: { label: 'Scheduled', icon: 'calendar', hint: 'Has not started yet.' },
  [AssignmentStatusConstants.Active]: { label: 'Active', icon: 'briefcase', hint: 'Under way today.' },
  [AssignmentStatusConstants.Completed]: { label: 'Completed', icon: 'shield-check', hint: 'Ran to its end date.' },
  [AssignmentStatusConstants.EndedEarly]: { label: 'Ended early', icon: 'alert-triangle', hint: 'Ended before its planned end date.' },
  [AssignmentStatusConstants.Cancelled]: { label: 'Cancelled', icon: 'x', hint: 'Cancelled before it started.' },
};

export function statusView(status: AssignmentStatusConstants): AssignmentStatusView {
  return STATUS[status];
}

/** Ended early and cancelled assignments are closed: no edit, extend or end. */
export function isClosed(a: Pick<AssignmentModel, 'status'>): boolean {
  return a.status === AssignmentStatusConstants.EndedEarly || a.status === AssignmentStatusConstants.Cancelled;
}

/** Extend, edit: anything not closed (a Completed assignment can still be extended forward, e.g. when the unit asks for more). */
export function canExtend(a: Pick<AssignmentModel, 'status'>): boolean {
  return !isClosed(a);
}

/** End early needs a started assignment that has not finished. */
export function canEndEarly(a: Pick<AssignmentModel, 'status'>): boolean {
  return a.status === AssignmentStatusConstants.Active;
}

/** Cancel is only for an assignment that has not started. */
export function canCancel(a: Pick<AssignmentModel, 'status'>): boolean {
  return a.status === AssignmentStatusConstants.Scheduled;
}

/** Chunk 67a: who called a closed assignment off and why, in words ("Facility · Census low"); each half is left out when unknown (a row from before the fall-off record has neither), and null when both are. */
export function calledOffLine(a: Pick<AssignmentModel, 'cancelledBy' | 'cancellationReasonName'>): string | null {
  const parts = [a.cancelledBy, a.cancellationReasonName?.trim()].filter((p) => !!p);
  return parts.length > 0 ? parts.join(' · ') : null;
}

/** Adds whole days to a `YYYY-MM-DD` date (calendar arithmetic in UTC, so a daylight-saving change never shifts it). */
export function addDays(date: string, days: number): string {
  const [y, m, d] = date.split('-').map(Number);
  const result = new Date(Date.UTC(y, m - 1, d + days));
  return result.toISOString().slice(0, 10);
}

/** The day after the current end date: the earliest valid new end date for an extension. */
export function earliestExtension(a: Pick<AssignmentModel, 'endDate'>): string {
  return addDays(a.endDate, 1);
}

/** A suggested extension: four weeks past the current end. */
export function suggestedExtension(a: Pick<AssignmentModel, 'endDate'>): string {
  return addDays(a.endDate, 28);
}

/** The last day worked must fall on or after the start and before the planned end. */
export function validLastDay(a: Pick<AssignmentModel, 'startDate' | 'endDate'>, lastDay: string): boolean {
  return lastDay >= a.startDate && lastDay < a.endDate;
}

/** "13 weeks" for whole weeks, else "N days". */
export function durationLabel(days: number): string {
  if (days > 0 && days % 7 === 0) {
    const weeks = days / 7;
    return weeks === 1 ? '1 week' : `${weeks} weeks`;
  }
  return days === 1 ? '1 day' : `${days} days`;
}

export function ratePeriodLabel(period: AssignmentRatePeriodConstants | null | undefined): string {
  return period === AssignmentRatePeriodConstants.Weekly ? 'per week' : period === AssignmentRatePeriodConstants.Hourly ? 'per hour' : '';
}

/** Money for the rates block: two decimals with a dollar sign, or an em dash when the figure is missing. */
export function money(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : `$${value.toFixed(2)}`;
}
