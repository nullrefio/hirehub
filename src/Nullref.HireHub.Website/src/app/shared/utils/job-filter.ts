/**
 * Chunk 55d: the filter the job list understands in its query string (`/jobs?open=1&specialty=ICU&state=TX`), used by the Demand tab's heat grid ("click a cell to open the job list").
 * The job list has no filter bar; these three query parameters are the only filter, applied in the browser to the list the server already returned.
 *
 * `parseJobLocationState` is a port of the server's `JobLocationState.Parse` (Services.Core, Features/Job/Utilities); both have the same cases in their specs, so keep them in step.
 * Pure functions, no Angular.
 */

/** The 50 states and the District of Columbia. */
export const US_STATE_CODES: ReadonlySet<string> = new Set(
  ('AL AK AZ AR CA CO CT DE DC FL GA HI ID IL IN IA KS KY LA ME MD MA MI MN MS MO MT NE NV NH NJ NM NY NC ND OH OK OR PA RI SC SD TN TX UT VT VA WA WV WI WY').split(' '),
);

/** The `specialty` value that means "jobs with no specialty" (the grid's "No specialty" row). */
export const JOB_FILTER_NO_SPECIALTY = '~none~';

/** The `state` value that means "jobs whose location has no recognisable US state" (the grid's "Unknown state" column). */
export const JOB_FILTER_UNKNOWN_STATE = 'unknown';

const TRAILING_STATE = /(^|,\s*|\s+)([A-Za-z]{2})\.?(?:\s+\d{5}(?:-\d{4})?)?\s*$/;

/**
 * The upper-case two-letter state at the end of a free-text location ("Austin, TX", "Austin, TX 78701", "Austin TX", "Washington, DC"), or null when it does not end in one.
 * Full names, territories and "Remote - US" give null: a state is never guessed. Without a comma the code must be upper case.
 */
export function parseJobLocationState(location: string | null | undefined): string | null {
  const text = location?.trim();
  if (!text) return null;
  const match = TRAILING_STATE.exec(text);
  if (!match) return null;
  const raw = match[2];
  const code = raw.toUpperCase();
  if (!US_STATE_CODES.has(code)) return null;
  const afterComma = match[1].includes(',');
  return afterComma || raw === code ? code : null;
}

export interface JobFilter {
  /** Only jobs that are open. */
  openOnly: boolean;
  /** A specialty, or {@link JOB_FILTER_NO_SPECIALTY}. Null means any. */
  specialty: string | null;
  /** A state code, or {@link JOB_FILTER_UNKNOWN_STATE}. Null means any. */
  state: string | null;
  /** Chunk 57b: only jobs at this client's facilities (a link from the client page). Null or absent means any. */
  clientId?: string | null;
  /** Chunk 57b: only jobs at this facility. Null or absent means any. */
  facilityId?: string | null;
  /** Chunk 57b: the client's name, only for the banner above the list. Never filters. */
  clientName?: string | null;
}

export const EMPTY_JOB_FILTER: JobFilter = { openOnly: false, specialty: null, state: null };

/** The slice of a job the filter looks at. */
export interface FilterableJob {
  isOpen: boolean;
  specialty?: string | null;
  location?: string | null;
  clientId?: string | null;
  facilityId?: string | null;
}

/** Reads the filter from query parameters (a `ParamMap`-like getter). Unknown or blank values mean "no filter". */
export function readJobFilter(get: (name: string) => string | null): JobFilter {
  const text = (name: string) => {
    const value = get(name)?.trim();
    return value ? value : null;
  };
  const state = text('state');
  return {
    openOnly: text('open') === '1',
    specialty: text('specialty'),
    state: state === null ? null : state.toLowerCase() === JOB_FILTER_UNKNOWN_STATE ? JOB_FILTER_UNKNOWN_STATE : state.toUpperCase(),
    // Chunk 57b: present only when the link carries them, so a plain filter keeps its old shape.
    ...(text('clientId') !== null ? { clientId: text('clientId') } : {}),
    ...(text('facilityId') !== null ? { facilityId: text('facilityId') } : {}),
    ...(text('clientName') !== null ? { clientName: text('clientName') } : {}),
  };
}

/** The query parameters that produce a filter, omitting the parts that are not set. */
export function jobFilterParams(filter: JobFilter): Record<string, string> {
  const params: Record<string, string> = {};
  if (filter.openOnly) params['open'] = '1';
  if (filter.specialty !== null) params['specialty'] = filter.specialty;
  if (filter.state !== null) params['state'] = filter.state;
  if (filter.clientId) params['clientId'] = filter.clientId;
  if (filter.facilityId) params['facilityId'] = filter.facilityId;
  if (filter.clientName) params['clientName'] = filter.clientName;
  return params;
}

export function isJobFilterActive(filter: JobFilter): boolean {
  return filter.openOnly || filter.specialty !== null || filter.state !== null || !!filter.clientId || !!filter.facilityId;
}

/** Specialties compare ignoring case and surrounding spaces, like the grid's rows. */
export function matchesJobFilter(job: FilterableJob, filter: JobFilter): boolean {
  if (filter.openOnly && !job.isOpen) return false;

  if (filter.specialty !== null) {
    const specialty = job.specialty?.trim() ?? '';
    if (filter.specialty === JOB_FILTER_NO_SPECIALTY ? specialty !== '' : specialty.toLowerCase() !== filter.specialty.toLowerCase()) return false;
  }

  if (filter.clientId && job.clientId !== filter.clientId) return false;
  if (filter.facilityId && job.facilityId !== filter.facilityId) return false;

  if (filter.state !== null) {
    const state = parseJobLocationState(job.location);
    if (filter.state === JOB_FILTER_UNKNOWN_STATE ? state !== null : state !== filter.state) return false;
  }

  return true;
}

/** "Open jobs, Critical Care (ICU), Unknown state": what the list is narrowed to, for the banner above it. */
export function describeJobFilter(filter: JobFilter): string {
  const parts: string[] = [];
  if (filter.openOnly) parts.push('open jobs');
  if (filter.clientId) parts.push(filter.clientName ? `at ${filter.clientName}` : 'at one client');
  else if (filter.facilityId) parts.push('at one facility');
  if (filter.specialty !== null) parts.push(filter.specialty === JOB_FILTER_NO_SPECIALTY ? 'no specialty' : filter.specialty);
  if (filter.state !== null) parts.push(filter.state === JOB_FILTER_UNKNOWN_STATE ? 'unknown state' : filter.state);
  return parts.join(', ');
}
