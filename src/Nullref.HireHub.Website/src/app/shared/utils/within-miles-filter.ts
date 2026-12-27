import { FilterFieldConstants } from '../../api/models/filter-field-constants';
import { FilterOperatorConstants } from '../../api/models/filter-operator-constants';

/**
 * Chunk 68c: the ticket filter field `WithinMilesOf`, the straight-line miles between a ticket's candidate's home ZIP and the ticket's job facility (or a ZIP typed in).
 * Value grammar, as the server validates it: `^\d{1,4}(@\d{5})?$`, miles 1-1000, e.g. "50" (from the job's facility) or "50@97201" (from that ZIP).
 * Pure, so the rules are unit tested without a component.
 */

export interface WithinMilesValue {
  miles: number;
  /** Five digits, or null for "the job's facility". */
  zip: string | null;
}

const VALUE = /^(\d{1,4})(?:@(\d{5}))?$/;

/** Operators the server accepts for this field. */
export const WITHIN_MILES_OPERATORS: readonly FilterOperatorConstants[] = [FilterOperatorConstants.LessThanOrEqual, FilterOperatorConstants.GreaterThan];

/** Reads "50" or "50@97201"; null when it does not fit the grammar or the miles are outside 1-1000. */
export function parseWithinMilesValue(value: string | null | undefined): WithinMilesValue | null {
  const m = VALUE.exec((value ?? '').trim());
  if (!m) return null;
  const miles = Number(m[1]);
  if (miles < 1 || miles > 1000) return null;
  return { miles, zip: m[2] ?? null };
}

/** The wire value for a number of miles and an optional ZIP (the first five digits of what was typed). */
export function formatWithinMilesValue(miles: number, zip?: string | null): string {
  const five = (zip ?? '').replace(/\D/g, '').slice(0, 5);
  return five.length === 5 ? `${miles}@${five}` : String(miles);
}

/** Why a value cannot be saved, or null when it is fine. */
export function withinMilesValueError(value: string | null | undefined): string | null {
  return parseWithinMilesValue(value) ? null : 'Use a number of miles from 1 to 1000, or miles@ZIP such as 50@97201.';
}

/** "within" / "farther than": the two operators this field has. */
export function withinMilesOperatorLabel(operator: FilterOperatorConstants | string): string {
  switch (operator) {
    case FilterOperatorConstants.LessThanOrEqual:
      return 'within';
    case FilterOperatorConstants.GreaterThan:
      return 'farther than';
    default:
      return String(operator);
  }
}

/** The chip / rule wording: "Lives within 50 mi of the job's facility", "Lives farther than 50 mi from ZIP 97201". Falls back to the raw text when the value is malformed. */
export function describeWithinMiles(operator: FilterOperatorConstants | string, value: string | null | undefined): string {
  const parsed = parseWithinMilesValue(value);
  if (!parsed) return `Lives ${withinMilesOperatorLabel(operator)} ${value ?? ''}`.trim();
  const within = operator === FilterOperatorConstants.LessThanOrEqual;
  const origin = parsed.zip ? `ZIP ${parsed.zip}` : "the job's facility";
  return within ? `Lives within ${parsed.miles} mi of ${origin}` : `Lives farther than ${parsed.miles} mi from ${origin}`;
}

/**
 * One label per filter field. A Record over every FilterFieldConstants member: adding a member on the server makes this fail to compile until it has a label.
 */
export const FILTER_FIELD_LABELS: Record<FilterFieldConstants, string> = {
  [FilterFieldConstants.AssignedToUserId]: 'AssignedToUserId',
  [FilterFieldConstants.CurrentStageId]: 'CurrentStageId',
  [FilterFieldConstants.CurrentStageKind]: 'CurrentStageKind',
  [FilterFieldConstants.JobId]: 'JobId',
  [FilterFieldConstants.CandidateId]: 'CandidateId',
  [FilterFieldConstants.CreatedTimestamp]: 'CreatedTimestamp',
  [FilterFieldConstants.ModifiedTimestamp]: 'ModifiedTimestamp',
  [FilterFieldConstants.CurrentStageEnteredAt]: 'CurrentStageEnteredAt',
  [FilterFieldConstants.LicensedIn]: 'LicensedIn',
  [FilterFieldConstants.ClientId]: 'ClientId',
  [FilterFieldConstants.FacilityId]: 'FacilityId',
  [FilterFieldConstants.WithinMilesOf]: 'Lives within (miles)',
};

/** What to type in the value box for a field, where the field has a grammar of its own. */
export function filterValueHint(field: FilterFieldConstants | string): string | null {
  return field === FilterFieldConstants.WithinMilesOf ? 'miles, or miles@ZIP (e.g. 50 or 50@97201); measured from the job\'s facility unless a ZIP is given' : null;
}
