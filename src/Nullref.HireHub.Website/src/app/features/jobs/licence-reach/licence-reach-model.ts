/**
 * Chunk 66b: the pure model behind the licence-reach bar in the job summary dialog (no Angular, no DOM), so it is unit tested on its own. Reach answers "who could we send to this job by licence?" over candidates whose
 * specialty matches the job's. It lists people (it is an operational list, not analytics), so nothing here is withheld for small numbers.
 *
 * Every segment is carried four ways, never by colour alone: a fill pattern (solid, grid, diagonal stripes, dots), a letter mark (L, P, E, N), its name in words with the count and share, and a table.
 */
import { LicenceReachBucketConstants } from '../../../api/models/licence-reach-bucket-constants';
import { LicenceReachBucketModel } from '../../../api/models/licence-reach-bucket-model';
import { LicenceReachCandidateModel } from '../../../api/models/licence-reach-candidate-model';
import { LicenceReachModel } from '../../../api/models/licence-reach-model';

export type ReachPattern = 'solid' | 'grid' | 'stripes' | 'dots';

export interface ReachSegment {
  bucket: LicenceReachBucketConstants;
  /** Stable id for ids and test hooks: 'licensed-now' ... */
  key: string;
  label: string;
  /** One line saying what the segment means. */
  meaning: string;
  mark: string;
  pattern: ReachPattern;
  /** 1..8, the `--chart-series-N` colour token. */
  slot: number;
  count: number;
  /** 0..1 of the total. */
  share: number;
  /** "18%" (a non-zero share never rounds down to 0%: "<1%"). */
  percent: string;
  /** Width of the bar segment in percent of the bar (0 for an empty segment). */
  widthPercent: number;
  truncated: boolean;
  candidates: LicenceReachCandidateModel[];
  /** "Showing the first 100 of 240" when truncated, else ''. */
  truncatedText: string;
  /** For a button or table row: "Licensed now: 7 candidates, 18%". */
  description: string;
}

export interface ReachTableRow {
  label: string;
  count: number;
  percent: string;
}

export interface LicenceReachView {
  /** False when the job's location has no US state (no bar; show `message`). */
  hasState: boolean;
  state: string;
  total: number;
  segments: ReachSegment[];
  /** One sentence for the whole bar, for people who do not see it. */
  sentence: string;
  table: ReachTableRow[];
  /** The server's message when the job has no US state. */
  message: string;
  isEmpty: boolean;
}

export const NO_STATE_MESSAGE = "This job's location has no US state, so licence reach can't be worked out.";

interface SegmentSpec {
  bucket: LicenceReachBucketConstants;
  key: string;
  label: string;
  meaning: (state: string) => string;
  mark: string;
  pattern: ReachPattern;
  slot: number;
}

/** The four segments in enum order, each with its own fill pattern and letter. */
export const REACH_SEGMENTS: readonly SegmentSpec[] = [
  { bucket: LicenceReachBucketConstants.LicensedNow, key: 'licensed-now', label: 'Licensed now', meaning: (s) => `A verified ${s} licence, or the NLC covering ${s}`, mark: 'L', pattern: 'solid', slot: 3 },
  { bucket: LicenceReachBucketConstants.CompactPrivilege, key: 'compact-privilege', label: 'Compact privilege', meaning: (s) => `A verified compact privilege for ${s} (PT, OT, ASLP-IC or Counseling)`, mark: 'P', pattern: 'grid', slot: 1 },
  { bucket: LicenceReachBucketConstants.ExpiredRenewable, key: 'expired-renewable', label: 'Expired, renewable', meaning: (s) => `A ${s} licence that has lapsed and could be renewed`, mark: 'E', pattern: 'stripes', slot: 4 },
  { bucket: LicenceReachBucketConstants.NeedsNewLicence, key: 'needs-new-licence', label: 'Needs a new licence', meaning: (s) => `No licence for ${s} on file`, mark: 'N', pattern: 'dots', slot: 2 },
];

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

export function formatPercent(share: number): string {
  if (share <= 0) return '0%';
  const rounded = Math.round(share * 100);
  return rounded === 0 ? '<1%' : `${rounded}%`;
}

/** "Of 23 Med/Surg candidates, 6 are licensed in OR now, 4 hold a compact privilege for OR, 2 have an expired OR licence and 11 would need a new one." */
export function describeReach(state: string, specialty: string | null | undefined, total: number, counts: Readonly<Record<LicenceReachBucketConstants, number>>): string {
  const spec = specialty?.trim();
  if (total === 0) return spec ? `No ${spec} candidates with an email address to check for ${state}.` : `No candidates with an email address to check for ${state}.`;
  const people = spec ? `${spec} candidates` : 'candidates';
  const parts: string[] = [];
  const now = counts[LicenceReachBucketConstants.LicensedNow];
  const priv = counts[LicenceReachBucketConstants.CompactPrivilege];
  const expired = counts[LicenceReachBucketConstants.ExpiredRenewable];
  const need = counts[LicenceReachBucketConstants.NeedsNewLicence];
  parts.push(`${now} ${now === 1 ? 'is' : 'are'} licensed in ${state} now`);
  if (priv > 0) parts.push(`${priv} ${priv === 1 ? 'holds' : 'hold'} a compact privilege for ${state}`);
  if (expired > 0) parts.push(`${expired} ${expired === 1 ? 'has' : 'have'} an expired ${state} licence`);
  if (need > 0) parts.push(`${need} would need a new one`);
  const last = parts.pop()!;
  const body = parts.length === 0 ? last : `${parts.join(', ')} and ${last}`;
  return `Of ${total} ${total === 1 ? people.replace(/ candidates$/, ' candidate') : people}, ${body}.`;
}

const emptyBucket = (bucket: LicenceReachBucketConstants): LicenceReachBucketModel => ({ bucket, count: 0, truncated: false, candidates: [] });

/** Builds everything the component draws from the API model. A job with no US state has no segments, only the server's message. */
export function buildLicenceReach(model: LicenceReachModel): LicenceReachView {
  const state = model.jobState?.trim().toUpperCase() ?? '';
  if (!state) {
    return { hasState: false, state: '', total: 0, segments: [], sentence: '', table: [], message: model.message || NO_STATE_MESSAGE, isEmpty: true };
  }

  const byBucket = new Map<LicenceReachBucketConstants, LicenceReachBucketModel>(model.buckets.map((b) => [b.bucket, b]));
  const buckets = REACH_SEGMENTS.map((spec) => byBucket.get(spec.bucket) ?? emptyBucket(spec.bucket));
  const total = buckets.reduce((sum, b) => sum + b.count, 0);

  const segments: ReachSegment[] = REACH_SEGMENTS.map((spec, i) => {
    const b = buckets[i];
    const share = total > 0 ? b.count / total : 0;
    const percent = formatPercent(share);
    return {
      bucket: spec.bucket,
      key: spec.key,
      label: spec.label,
      meaning: spec.meaning(state),
      mark: spec.mark,
      pattern: spec.pattern,
      slot: spec.slot,
      count: b.count,
      share,
      percent,
      widthPercent: share * 100,
      truncated: b.truncated,
      candidates: b.candidates,
      truncatedText: b.truncated ? `Showing the first ${b.candidates.length} of ${b.count}` : '',
      description: `${spec.label}: ${plural(b.count, 'candidate', 'candidates')}, ${percent}`,
    };
  });

  const counts = Object.fromEntries(segments.map((s) => [s.bucket, s.count])) as Record<LicenceReachBucketConstants, number>;
  return {
    hasState: true,
    state,
    total,
    segments,
    sentence: describeReach(state, model.specialty, total, counts),
    table: segments.map((s) => ({ label: s.label, count: s.count, percent: s.percent })),
    message: model.message ?? '',
    isEmpty: total === 0,
  };
}
