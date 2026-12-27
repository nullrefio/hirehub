import { DnrRateRowModel } from '../../../../api/models/dnr-rate-row-model';
import { EvaluationReportModel } from '../../../../api/models/evaluation-report-model';
import { FacilityRatingRowModel } from '../../../../api/models/facility-rating-row-model';
import { ratePercent, withheldText } from '../fall-offs/fall-offs-model';

/**
 * Chunk 67b-1: the pure side of the Owner tab's "Facility evaluations" section: the bar list of facilities by average clinician rating and the DNR rate by recruiter, built from the one `EvaluationReportModel`
 * (no Angular, no DOM, no clock). Anything the server withheld because fewer than `minimumSampleSize` ratings or placements stand behind it arrives as `null`; here it is written `<5`, never `0` or blank.
 * A bar never relies on colour: the rating is printed ("4.6 of 5"), the count is printed (N), and each rating band has its own fill pattern and a word (Strong, Mixed, Low).
 */

export type RatingBand = 'strong' | 'mixed' | 'low' | 'withheld';

export const RATING_MAX = 5;

const plural = (n: number, one: string, many: string): string => `${n} ${n === 1 ? one : many}`;

/** 4 and up is Strong, 3 up to 4 is Mixed, under 3 is Low. */
export function ratingBand(rating: number | null | undefined): RatingBand {
  if (rating === null || rating === undefined) return 'withheld';
  return rating >= 4 ? 'strong' : rating >= 3 ? 'mixed' : 'low';
}

export const BAND_WORD: Record<RatingBand, string> = { strong: 'Strong', mixed: 'Mixed', low: 'Low', withheld: 'Withheld' };

/** One decimal, "4.6". */
export function ratingText(rating: number): string {
  return rating.toFixed(1);
}

export interface FacilityBar {
  key: string;
  label: string;
  client: string;
  /** "4.6 of 5", or `<5` when withheld. */
  value: string;
  /** The number of ratings behind it, or `<5` when withheld. */
  n: string;
  /** 0 to 100, the bar's length; 0 for a withheld row (it draws no bar). */
  percent: number;
  band: RatingBand;
  word: string;
  suppressed: boolean;
  ariaLabel: string;
}

export function buildFacilityBars(report: EvaluationReportModel): FacilityBar[] {
  const min = report.minimumSampleSize;
  return report.facilities.map((f, i) => {
    const hidden = f.isSuppressed || f.averageRating === null || f.averageRating === undefined;
    const band = ratingBand(hidden ? null : f.averageRating);
    const label = f.facilityName;
    const client = f.clientName ?? '';
    const value = hidden ? withheldText(min) : `${ratingText(f.averageRating as number)} of ${RATING_MAX}`;
    const n = hidden ? withheldText(min) : String(f.ratedCount);
    return {
      key: f.facilityId ?? `row-${i}`,
      label,
      client,
      value,
      n,
      percent: hidden ? 0 : Math.max(0, Math.min(100, ((f.averageRating as number) / RATING_MAX) * 100)),
      band,
      word: BAND_WORD[band],
      suppressed: hidden,
      ariaLabel: hidden ? `${label}: withheld, fewer than ${min} ratings` : `${label}: average ${value}, ${plural(f.ratedCount, 'rating', 'ratings')}, ${BAND_WORD[band]}`,
    };
  });
}

export interface FacilityTableRow {
  key: string;
  facility: string;
  client: string;
  rated: string;
  average: string;
  rehire: string;
  dnr: string;
}

const dash = '';

export function buildFacilityTable(report: EvaluationReportModel): FacilityTableRow[] {
  const min = report.minimumSampleSize;
  return report.facilities.map((f: FacilityRatingRowModel, i) => {
    const hidden = f.isSuppressed;
    return {
      key: f.facilityId ?? `row-${i}`,
      facility: f.facilityName,
      client: f.clientName ?? dash,
      rated: hidden ? withheldText(min) : String(f.ratedCount),
      average: hidden || f.averageRating === null || f.averageRating === undefined ? withheldText(min) : ratingText(f.averageRating),
      rehire: hidden ? withheldText(min) : f.wouldRehireRate === null || f.wouldRehireRate === undefined ? dash : ratePercent(f.wouldRehireRate),
      dnr: hidden ? withheldText(min) : f.doNotReturnCount === null || f.doNotReturnCount === undefined ? dash : String(f.doNotReturnCount),
    };
  });
}

export interface RecruiterTableRow {
  key: string;
  name: string;
  placements: string;
  dnrs: string;
  rate: string;
}

export function buildRecruiterTable(report: EvaluationReportModel): RecruiterTableRow[] {
  const min = report.minimumSampleSize;
  return report.recruiters.map((r: DnrRateRowModel, i) => ({
    key: r.recruiterUserId ?? `row-${i}`,
    name: r.name,
    placements: r.isSuppressed ? withheldText(min) : String(r.placements),
    dnrs: r.isSuppressed || r.doNotReturns === null || r.doNotReturns === undefined ? withheldText(min) : String(r.doNotReturns),
    rate: r.isSuppressed || r.rate === null || r.rate === undefined ? withheldText(min) : ratePercent(r.rate),
  }));
}

/** The one sentence per block: the server's own, with a plain fallback so the section never goes blank. */
export function describeEvaluations(report: EvaluationReportModel): string {
  const sentence = report.summary?.trim();
  if (sentence) return sentence;
  const shown = report.facilities.filter((f) => !f.isSuppressed).length;
  if (report.facilities.length === 0) return 'No placement was rated in this range.';
  return `${plural(shown, 'facility has', 'facilities have')} enough ratings to show an average (${report.minimumSampleSize} or more).`;
}

export function describeFacilityChart(report: EvaluationReportModel): string {
  const shown = report.facilities.filter((f) => !f.isSuppressed && f.averageRating !== null && f.averageRating !== undefined);
  if (report.facilities.length === 0) return 'No facility was rated in this range.';
  if (shown.length === 0) return `${plural(report.facilities.length, 'facility', 'facilities')} rated, but each has fewer than ${report.minimumSampleSize} ratings, so the averages are withheld.`;
  const top = shown[0];
  const bottom = shown[shown.length - 1];
  const high = `${top.facilityName} is rated highest (${ratingText(top.averageRating as number)} of ${RATING_MAX} from ${top.ratedCount})`;
  return shown.length === 1 ? `${high}.` : `${high}; ${bottom.facilityName} is rated lowest (${ratingText(bottom.averageRating as number)} from ${bottom.ratedCount}).`;
}

export function describeRecruiters(report: EvaluationReportModel): string {
  const rows = report.recruiters;
  if (rows.length === 0) return 'No placement started in this range.';
  const shown = rows.filter((r) => !r.isSuppressed && r.rate !== null && r.rate !== undefined);
  if (shown.length === 0) return `Each recruiter has fewer than ${report.minimumSampleSize} placements in this range, so the Do Not Return rates are withheld.`;
  const total = shown.reduce((n, r) => n + (r.doNotReturns ?? 0), 0);
  return `${total} of ${plural(shown.reduce((n, r) => n + r.placements, 0), 'placement', 'placements')} that started in this range ended up Do Not Return (recruiters with fewer than ${report.minimumSampleSize} placements are left out).`;
}

export function evaluationNotes(report: EvaluationReportModel): string[] {
  const min = report.minimumSampleSize;
  const notes: string[] = [];
  const hiddenFacilities = report.facilities.filter((f) => f.isSuppressed).length;
  if (hiddenFacilities > 0) notes.push(`${plural(hiddenFacilities, 'facility has', 'facilities have')} fewer than ${min} ratings, so the figures are shown as ${withheldText(min)}.`);
  const hiddenRecruiters = report.recruiters.filter((r) => r.isSuppressed).length;
  if (hiddenRecruiters > 0) notes.push(`${plural(hiddenRecruiters, 'recruiter has', 'recruiters have')} fewer than ${min} placements, so the figures are shown as ${withheldText(min)}.`);
  return notes;
}
