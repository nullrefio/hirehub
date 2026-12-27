import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { CompensationPeriodConstants } from '../../api/models/compensation-period-constants';
import { PublicCompanyModel, PublicJobDetailModel } from './careers.service';

/** The id of the injected script element; one per page. */
export const JOB_POSTING_SCRIPT_ID = 'hh-jobposting';

type JsonLd = Record<string, unknown>;

const HTML_ESCAPES: Record<string, string> = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' };

function escapeHtml(text: string): string {
  return text.replace(/[&<>"]/g, (c) => HTML_ESCAPES[c]);
}

/** The description is plain text on this site; Google wants HTML, so wrap paragraphs (escaped). */
function toHtml(text: string): string {
  return text
    .split(/\r?\n\s*\r?\n|\r?\n/)
    .map((p) => p.trim())
    .filter((p) => p.length > 0)
    .map((p) => `<p>${escapeHtml(p)}</p>`)
    .join('');
}

/**
 * Employment type is free text on a job ("Travel Contract", "Per diem", "Full-time"), so this is a keyword
 * match onto schema.org's fixed values. Returns [] when nothing is recognisable (the property is then omitted).
 */
export function mapEmploymentType(text: string | null | undefined): string[] {
  const t = (text ?? '').toLowerCase();
  const out: string[] = [];
  const add = (v: string) => {
    if (!out.includes(v)) out.push(v);
  };
  if (/per[\s-]?diem|\bprn\b/.test(t)) add('PER_DIEM');
  if (/part[\s-]?time/.test(t)) add('PART_TIME');
  if (/full[\s-]?time/.test(t)) add('FULL_TIME');
  if (/intern/.test(t)) add('INTERN');
  if (/volunteer/.test(t)) add('VOLUNTEER');
  if (/contract|locum|freelance/.test(t)) add('CONTRACTOR');
  if (/temp|seasonal/.test(t)) add('TEMPORARY');
  return out;
}

const PERIOD_UNIT: Record<string, string> = {
  [CompensationPeriodConstants.Hourly]: 'HOUR',
  [CompensationPeriodConstants.Daily]: 'DAY',
  [CompensationPeriodConstants.Weekly]: 'WEEK',
  [CompensationPeriodConstants.Annual]: 'YEAR',
};

function buildLocation(job: PublicJobDetailModel): JsonLd {
  const location = job.location?.trim() ?? '';
  const out: JsonLd = {};
  if (/\bremote\b|\btelecommut/i.test(location)) {
    out['jobLocationType'] = 'TELECOMMUTE';
    // "Remote - US" -> the region after the word is the only place applicants may live. Google requires
    // applicantLocationRequirements with TELECOMMUTE, but a bare "Remote" gives us nothing honest to put there.
    const region = location
      .replace(/\b(fully\s+)?remote\b|\btelecommut\w*/gi, '')
      .replace(/^[\s,;:()\-–—/]+|[\s,;:()\-–—/]+$/g, '');
    if (region) out['applicantLocationRequirements'] = { '@type': 'Country', name: region };
    return out;
  }
  if (!location) return out;
  const cityState = /^(.+?),\s*([A-Za-z]{2})$/.exec(location);
  const address: JsonLd = { '@type': 'PostalAddress' };
  if (cityState) {
    address['addressLocality'] = cityState[1].trim();
    address['addressRegion'] = cityState[2].toUpperCase();
  } else {
    address['addressLocality'] = location;
  }
  const place: JsonLd = { '@type': 'Place', address };
  if (job.facility?.trim()) place['name'] = job.facility.trim();
  out['jobLocation'] = place;
  return out;
}

/**
 * Builds a schema.org JobPosting for the public job page (Google for Jobs). Pure: no DOM, no I/O.
 * Optional properties are omitted rather than guessed. There is no close date, so validThrough is never set.
 *
 * Apply: a HireHub-native job applies on the page's own form, so directApply is true. A job an integration
 * client owns (externalUrl set) cannot be applied to through HireHub at all (the public apply endpoint answers
 * 409 apply_on_source_site), so it gets directApply false and nothing else apply-related.
 */
export function buildJobPosting(job: PublicJobDetailModel, company: PublicCompanyModel | null): JsonLd {
  const posting: JsonLd = { '@context': 'https://schema.org', '@type': 'JobPosting', title: job.title };

  const descriptionText = job.description?.trim() || job.summary?.trim() || job.title;
  posting['description'] = toHtml(descriptionText);
  if (job.postedAt) posting['datePosted'] = job.postedAt;

  if (company?.name) {
    posting['identifier'] = { '@type': 'PropertyValue', name: company.name, value: job.id };
    const org: JsonLd = { '@type': 'Organization', name: company.name };
    if (company.website) org['sameAs'] = company.website;
    if (company.logoUrl) org['logo'] = company.logoUrl;
    posting['hiringOrganization'] = org;
  }

  const types = mapEmploymentType(job.employmentType);
  if (types.length > 0) posting['employmentType'] = types.length === 1 ? types[0] : types;

  Object.assign(posting, buildLocation(job));

  const unit = job.compensationPeriod ? PERIOD_UNIT[job.compensationPeriod] : undefined;
  if (
    job.compensationMin != null &&
    job.compensationMax != null &&
    job.compensationCurrency &&
    /^[A-Za-z]{3}$/.test(job.compensationCurrency) &&
    unit
  ) {
    posting['baseSalary'] = {
      '@type': 'MonetaryAmount',
      currency: job.compensationCurrency.toUpperCase(),
      value: { '@type': 'QuantitativeValue', minValue: job.compensationMin, maxValue: job.compensationMax, unitText: unit },
    };
  }

  posting['directApply'] = !job.externalUrl;
  return posting;
}

/** Serialises for a `<script type="application/ld+json">`; "<" is escaped so no field can close the tag. */
export function serializeJsonLd(value: JsonLd): string {
  return JSON.stringify(value).replace(/</g, '\\u003c');
}

/** A short plain-text meta description: the summary, else the start of the description. */
export function metaDescription(job: PublicJobDetailModel): string | null {
  const text = (job.summary?.trim() || job.description?.trim() || '').replace(/\s+/g, ' ');
  if (!text) return null;
  return text.length > 160 ? `${text.slice(0, 157).trimEnd()}...` : text;
}

/**
 * Head management for the career site: the JobPosting JSON-LD script, the document title and the meta
 * description. Client-rendered (Google runs JavaScript, so it is indexed, only later than server-rendered
 * markup). Call clear() from ngOnDestroy so the tags do not leak onto other routes.
 */
@Injectable({ providedIn: 'root' })
export class JobPostingSchemaService {
  private readonly document = inject(DOCUMENT);
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private previousTitle: string | null = null;

  /** Adds or replaces the JobPosting script. */
  setJobPosting(job: PublicJobDetailModel, company: PublicCompanyModel | null): void {
    let el = this.document.getElementById(JOB_POSTING_SCRIPT_ID);
    if (!el) {
      el = this.document.createElement('script');
      el.setAttribute('type', 'application/ld+json');
      el.id = JOB_POSTING_SCRIPT_ID;
      this.document.head.appendChild(el);
    }
    el.textContent = serializeJsonLd(buildJobPosting(job, company));
  }

  /** Sets the page title and meta description; a null description removes the tag. */
  setPage(title: string, description: string | null): void {
    this.previousTitle ??= this.title.getTitle();
    this.title.setTitle(title);
    if (description) this.meta.updateTag({ name: 'description', content: description });
    else this.meta.removeTag('name="description"');
  }

  /** Removes the script and the description tag and restores the title that was there first. */
  clear(): void {
    this.document.getElementById(JOB_POSTING_SCRIPT_ID)?.remove();
    this.meta.removeTag('name="description"');
    if (this.previousTitle !== null) {
      this.title.setTitle(this.previousTitle);
      this.previousTitle = null;
    }
  }
}
