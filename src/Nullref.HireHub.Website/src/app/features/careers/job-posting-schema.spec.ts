import { TestBed } from '@angular/core/testing';
import { CompensationPeriodConstants } from '../../api/models/compensation-period-constants';
import { PublicCompanyModel, PublicJobDetailModel } from './careers.service';
import {
  JOB_POSTING_SCRIPT_ID,
  JobPostingSchemaService,
  buildJobPosting,
  mapEmploymentType,
  metaDescription,
  serializeJsonLd,
} from './job-posting-schema';

const company: PublicCompanyModel = {
  name: 'Brightwater',
  website: 'https://brightwater.example',
  logoUrl: 'https://brightwater.example/logo.png',
  primaryColorHex: null,
  headline: null,
  careerSiteDescription: null,
};

const job = (over: Partial<PublicJobDetailModel> = {}): PublicJobDetailModel => ({
  id: 'j1',
  title: 'Travel PT',
  location: 'Austin, TX',
  description: 'First line.\n\nSecond <b>line</b> & more.',
  postedAt: '2026-09-01T00:00:00Z',
  ...over,
});

describe('buildJobPosting', () => {
  it('maps a fully populated job', () => {
    const p = buildJobPosting(
      job({
        summary: 'Short',
        employmentType: 'Travel Contract',
        facility: 'Mercy Hospital',
        compensationMin: 40,
        compensationMax: 55,
        compensationCurrency: 'usd',
        compensationPeriod: CompensationPeriodConstants.Hourly,
      }),
      company,
    );
    expect(p['@context']).toBe('https://schema.org');
    expect(p['@type']).toBe('JobPosting');
    expect(p['title']).toBe('Travel PT');
    expect(p['description']).toBe('<p>First line.</p><p>Second &lt;b&gt;line&lt;/b&gt; &amp; more.</p>');
    expect(p['datePosted']).toBe('2026-09-01T00:00:00Z');
    expect(p['identifier']).toEqual({ '@type': 'PropertyValue', name: 'Brightwater', value: 'j1' });
    expect(p['hiringOrganization']).toEqual({
      '@type': 'Organization',
      name: 'Brightwater',
      sameAs: 'https://brightwater.example',
      logo: 'https://brightwater.example/logo.png',
    });
    expect(p['employmentType']).toBe('CONTRACTOR');
    expect(p['jobLocation']).toEqual({
      '@type': 'Place',
      name: 'Mercy Hospital',
      address: { '@type': 'PostalAddress', addressLocality: 'Austin', addressRegion: 'TX' },
    });
    expect(p['baseSalary']).toEqual({
      '@type': 'MonetaryAmount',
      currency: 'USD',
      value: { '@type': 'QuantitativeValue', minValue: 40, maxValue: 55, unitText: 'HOUR' },
    });
    expect(p['directApply']).toBe(true);
    expect('validThrough' in p).toBe(false);
    expect('jobLocationType' in p).toBe(false);
  });

  it('omits baseSalary without a full range and falls back to the summary for the description', () => {
    const p = buildJobPosting(job({ description: null, summary: 'Just a summary', compensationMin: 10 }), company);
    expect('baseSalary' in p).toBe(false);
    expect(p['description']).toBe('<p>Just a summary</p>');
  });

  it('omits baseSalary for a currency that is not a 3-letter code', () => {
    const p = buildJobPosting(
      job({ compensationMin: 1, compensationMax: 2, compensationCurrency: '12$', compensationPeriod: CompensationPeriodConstants.Annual }),
      company,
    );
    expect('baseSalary' in p).toBe(false);
  });

  it('maps each pay period', () => {
    const unit = (period: CompensationPeriodConstants) =>
      (
        (buildJobPosting(job({ compensationMin: 1, compensationMax: 2, compensationCurrency: 'USD', compensationPeriod: period }), company)[
          'baseSalary'
        ] as { value: { unitText: string } }).value.unitText
      );
    expect(unit(CompensationPeriodConstants.Hourly)).toBe('HOUR');
    expect(unit(CompensationPeriodConstants.Daily)).toBe('DAY');
    expect(unit(CompensationPeriodConstants.Weekly)).toBe('WEEK');
    expect(unit(CompensationPeriodConstants.Annual)).toBe('YEAR');
  });

  it('marks a remote job TELECOMMUTE with its region and no street location', () => {
    const p = buildJobPosting(job({ location: 'Remote — US' }), company);
    expect(p['jobLocationType']).toBe('TELECOMMUTE');
    expect(p['applicantLocationRequirements']).toEqual({ '@type': 'Country', name: 'US' });
    expect('jobLocation' in p).toBe(false);
  });

  it('marks a bare "Remote" TELECOMMUTE without inventing a region', () => {
    const p = buildJobPosting(job({ location: 'Remote' }), company);
    expect(p['jobLocationType']).toBe('TELECOMMUTE');
    expect('applicantLocationRequirements' in p).toBe(false);
  });

  it('omits location entirely when there is none, and organization when the company is unknown', () => {
    const p = buildJobPosting(job({ location: null }), null);
    expect('jobLocation' in p).toBe(false);
    expect('hiringOrganization' in p).toBe(false);
    expect('identifier' in p).toBe(false);
  });

  it('keeps a free-text location whole when it is not "City, ST"', () => {
    const p = buildJobPosting(job({ location: 'Greater Boston Area' }), company);
    expect((p['jobLocation'] as { address: { addressLocality: string } }).address.addressLocality).toBe('Greater Boston Area');
  });

  it('says directApply false and adds nothing apply-related for an externally managed job', () => {
    const p = buildJobPosting(job({ externalUrl: 'https://board.example/jobs/1', externalSourceLabel: 'Northwind Therapy' }), company);
    expect(p['directApply']).toBe(false);
    expect(JSON.stringify(p)).not.toContain('board.example');
    expect(JSON.stringify(p)).not.toContain('/apply');
  });
});

describe('mapEmploymentType', () => {
  it.each([
    ['Full-time', ['FULL_TIME']],
    ['part time', ['PART_TIME']],
    ['Per Diem', ['PER_DIEM']],
    ['PRN', ['PER_DIEM']],
    ['Travel Contract', ['CONTRACTOR']],
    ['Temporary', ['TEMPORARY']],
    ['Contract to hire, temp', ['CONTRACTOR', 'TEMPORARY']],
    ['Travel', []],
    [null, []],
  ])('%s', (input, expected) => {
    expect(mapEmploymentType(input as string | null)).toEqual(expected);
  });
});

describe('serializeJsonLd and metaDescription', () => {
  it('escapes "<" so a field cannot close the script tag', () => {
    const text = serializeJsonLd({ title: '</script><script>alert(1)</script>' });
    expect(text).not.toContain('<');
    expect(JSON.parse(text).title).toBe('</script><script>alert(1)</script>');
  });

  it('uses the summary, else a truncated description, else null', () => {
    expect(metaDescription(job({ summary: ' Short  summary ' }))).toBe('Short summary');
    const long = metaDescription(job({ summary: null, description: 'x'.repeat(300) }))!;
    expect(long.length).toBe(160);
    expect(long.endsWith('...')).toBe(true);
    expect(metaDescription(job({ summary: null, description: null }))).toBeNull();
  });
});

describe('JobPostingSchemaService', () => {
  it('adds one script, replaces it on a second call and removes it (and restores the title) on clear', () => {
    const service = TestBed.inject(JobPostingSchemaService);
    document.title = 'HireHub';
    service.setJobPosting(job(), company);
    service.setPage('Travel PT at Brightwater', 'desc');
    service.setJobPosting(job({ title: 'Renamed' }), company);

    const scripts = document.head.querySelectorAll(`script#${JOB_POSTING_SCRIPT_ID}`);
    expect(scripts.length).toBe(1);
    expect(scripts[0].getAttribute('type')).toBe('application/ld+json');
    expect(JSON.parse(scripts[0].textContent!).title).toBe('Renamed');
    expect(document.title).toBe('Travel PT at Brightwater');
    expect(document.head.querySelector('meta[name="description"]')?.getAttribute('content')).toBe('desc');

    service.clear();
    expect(document.getElementById(JOB_POSTING_SCRIPT_ID)).toBeNull();
    expect(document.head.querySelector('meta[name="description"]')).toBeNull();
    expect(document.title).toBe('HireHub');
  });
});
