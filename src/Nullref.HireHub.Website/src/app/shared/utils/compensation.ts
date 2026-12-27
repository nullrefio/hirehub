/**
 * Formats a job's compensation range for public-facing display (career site job list/detail,
 * apply-page job header -- AGENTS.md's Chunk 23 design note), matching the tone
 * PublicCareerSiteService.FormatSalary's own Indeed-feed wording uses ("per hour"/"per year")
 * but dropping the explicit currency code in favor of Intl's currency-symbol formatting, since
 * the design note calls the code droppable "when it's the tenant's own obviously-implied
 * currency" -- the symbol communicates that without spelling out "USD".
 */
import { CompensationPeriodConstants } from '../../api/models/compensation-period-constants';

/**
 * The four compensation fields a model needs for formatCompensationRange to render anything.
 * Deliberately a plain field-shape interface (not Pick<PublicJobModel, ...>) so it also
 * matches PublicJobDetailModel, Job, and any other model carrying the same four fields,
 * without a structural-typing fight.
 */
export interface CompensationRangeFields {
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
}

/**
 * Returns null unless all four fields are genuinely present. The backend guarantees the
 * database itself never holds a partial range (TIER0-CHUNK23-SPEC.md Decision 6, "all four
 * fields are set together or not at all"), but that guarantee does not automatically extend to
 * every hand-typed client-side model that carries these fields -- checking here rather than
 * trusting the caller is exactly what would have caught careers.service.ts's own
 * PublicJobModel/PublicJobDetailModel silently missing all four fields, undetected by
 * TypeScript's structural typing, before this chunk.
 *
 * When present, formats e.g. "$120,000 - $150,000 per year" (Annual) or
 * "$28.00 - $34.00 per hour" (Hourly).
 */
export function formatCompensationRange(fields: CompensationRangeFields): string | null {
  const { compensationMin, compensationMax, compensationCurrency, compensationPeriod } = fields;

  if (
    compensationMin == null ||
    compensationMax == null ||
    !compensationCurrency ||
    compensationPeriod == null
  ) {
    return null;
  }

  const isHourly = compensationPeriod === CompensationPeriodConstants.Hourly;
  const periodText =
    compensationPeriod === CompensationPeriodConstants.Hourly
      ? 'per hour'
      : compensationPeriod === CompensationPeriodConstants.Daily
        ? 'per day'
        : compensationPeriod === CompensationPeriodConstants.Weekly
          ? 'per week'
          : 'per year';
  const maximumFractionDigits = isHourly ? 2 : 0;

  try {
    const formatter = new Intl.NumberFormat('en-US', {
      style: 'currency',
      currency: compensationCurrency,
      maximumFractionDigits,
    });
    return `${formatter.format(compensationMin)} - ${formatter.format(compensationMax)} ${periodText}`;
  } catch {
    // Intl.NumberFormat throws a RangeError for a currency option it can't parse as a
    // 3-letter code. This codebase validates CompensationCurrency only by shape -- exactly 3
    // characters, not against a real ISO 4217 list (Known Gap, TIER0-CHUNK23-SPEC.md
    // Decision 14) -- so a tenant can genuinely have a value here Intl rejects outright (e.g.
    // digits, or a non-letter character). Fall back to a plain, still fully-informative
    // string rather than throwing or rendering nothing.
    return `${compensationMin.toLocaleString()} - ${compensationMax.toLocaleString()} ${compensationCurrency} ${periodText}`;
  }
}
