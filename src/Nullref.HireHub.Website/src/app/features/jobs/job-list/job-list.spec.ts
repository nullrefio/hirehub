import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { Job } from '../../../shared/models/job';
import { JobService } from '../../../shared/services/job.service';
import { JobListComponent } from './job-list';

@Component({ standalone: true, template: '' })
class BlankComponent {}

const job = (id: string, title: string, extra: Partial<Job> = {}): Job => ({
  id,
  title,
  isOpen: true,
  isConfidential: false,
  pipelineId: 'p1',
  isPosted: false,
  ...extra,
});

describe('JobListComponent', () => {
  const list = vi.fn<() => Observable<Job[]>>();

  function create() {
    TestBed.configureTestingModule({
      imports: [JobListComponent],
      providers: [provideRouter([]), { provide: JobService, useValue: { list } }],
    });
    const fixture = TestBed.createComponent(JobListComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => list.mockReset());

  it('loads and renders the jobs', () => {
    list.mockReturnValue(of([job('1', 'Engineer'), job('2', 'Designer')]));
    const fixture = create();
    const c = fixture.componentInstance;
    expect(c.jobs().length).toBe(2);
    expect(c.loading()).toBe(false);
    expect(c.loadError()).toBe(false);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Engineer');
    expect(text).toContain('Designer');
  });

  it('shows location and salary summary under the title when both are set', () => {
    list.mockReturnValue(
      of([
        job('1', 'Engineer', {
          location: 'Kyiv, Remote',
          compensationMin: 90000,
          compensationMax: 120000,
          compensationCurrency: 'USD',
          compensationPeriod: CompensationPeriodConstants.Annual,
        }),
      ]),
    );
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('.jobs-page__meta-location')?.textContent?.trim()).toBe('Kyiv, Remote');
    expect(el.querySelector('.jobs-page__meta-salary')?.textContent?.trim()).toBe(
      '$90,000 - $120,000 per year',
    );
  });

  it('omits the missing part, and the whole row when both are missing', () => {
    list.mockReturnValue(
      of([
        job('1', 'LocOnly', { location: 'Lviv' }),
        job('2', 'SalaryOnly', {
          compensationMin: 28,
          compensationMax: 34,
          compensationCurrency: 'USD',
          compensationPeriod: CompensationPeriodConstants.Hourly,
        }),
        job('3', 'Neither', { location: '  ' }),
      ]),
    );
    const el = create().nativeElement as HTMLElement;
    const rows = Array.from(el.querySelectorAll('.jobs-page__job-link'));
    expect(rows[0].querySelector('.jobs-page__meta-location')?.textContent).toContain('Lviv');
    expect(rows[0].querySelector('.jobs-page__meta-salary')).toBeNull();
    expect(rows[1].querySelector('.jobs-page__meta-location')).toBeNull();
    expect(rows[1].querySelector('.jobs-page__meta-salary')?.textContent).toContain('per hour');
    expect(rows[2].querySelector('.jobs-page__meta')).toBeNull();
  });

  it('offers "Print flyer" only for jobs the career site shows (posted, open, not confidential)', () => {
    list.mockReturnValue(
      of([
        job('1', 'Posted', { isPosted: true }),
        job('2', 'Draft', { isPosted: false }),
        job('3', 'ClosedPosted', { isPosted: true, isOpen: false }),
        job('4', 'Secret', { isPosted: true, isConfidential: true }),
      ]),
    );
    const el = create().nativeElement as HTMLElement;
    const links = Array.from(el.querySelectorAll<HTMLAnchorElement>('.jobs-page__job-row')).map((r) =>
      Array.from(r.querySelectorAll('a')).find((a) => a.textContent?.trim() === 'Print flyer')?.getAttribute('href') ?? null,
    );
    expect(links).toEqual(['/jobs/1/flyer', null, null, null]);
  });

  it('links to the candidates licensed in the state at the end of the job location, and only when there is one (Chunk 53c)', () => {
    list.mockReturnValue(
      of([
        job('1', 'Portland', { location: 'Portland, OR' }),
        job('2', 'Remote', { location: 'Remote - US' }),
        job('3', 'Spelled out', { location: 'Portland, Oregon' }),
        job('4', 'No location', { location: null }),
      ]),
    );
    const el = create().nativeElement as HTMLElement;
    const links = Array.from(el.querySelectorAll<HTMLAnchorElement>('.jobs-page__job-row')).map((r) => {
      const a = r.querySelector<HTMLAnchorElement>('[data-testid="job-licensed-link"]');
      return a ? `${a.textContent?.trim()} ${a.getAttribute('href')}` : null;
    });
    expect(links).toEqual(['Licensed in OR /candidates?licensedIn=OR', null, null, null]);
  });

  it('uses the shared centered .page wrapper', () => {
    list.mockReturnValue(of([]));
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('.page.jobs-page')).not.toBeNull();
  });

  it('sets loadError and an empty list when loading fails', () => {
    list.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create().componentInstance;
    expect(c.loadError()).toBe(true);
    expect(c.jobs()).toEqual([]);
    expect(c.loading()).toBe(false);
  });

  it('shows a skeleton (not text or the empty state) while loading', () => {
    list.mockReturnValue(NEVER);
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('app-skeleton-list[aria-busy="true"]')).not.toBeNull();
    expect(el.textContent).not.toContain('No jobs yet.');
    expect(el.textContent).not.toContain('Loading jobs…');
  });

  describe('filter from the query string (Chunk 55d)', () => {
    async function createAt(url: string, jobs: Job[]) {
      list.mockReturnValue(of(jobs));
      TestBed.configureTestingModule({
        imports: [JobListComponent],
        providers: [provideRouter([{ path: '**', component: BlankComponent }]), { provide: JobService, useValue: { list } }],
      });
      const fixture = TestBed.createComponent(JobListComponent);
      await TestBed.inject(Router).navigateByUrl(url);
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
      return fixture;
    }

    const titles = (el: HTMLElement) => Array.from(el.querySelectorAll('.jobs-page__job-title')).map((n) => n.textContent?.trim());

    const jobs = [
      job('1', 'ICU Nurse', { specialty: 'Critical Care (ICU)', location: 'Portland, OR' }),
      job('2', 'ICU Travel', { specialty: 'critical care (icu)', location: 'Seattle, WA' }),
      job('3', 'ICU Closed', { specialty: 'Critical Care (ICU)', location: 'Portland, OR', isOpen: false }),
      job('4', 'Remote ICU', { specialty: 'Critical Care (ICU)', location: 'Remote - US' }),
      job('5', 'Front Desk', { location: 'Gresham, OR' }),
    ];

    it('shows every job and no banner when there is no filter', async () => {
      const fixture = await createAt('/jobs', jobs);
      const el = fixture.nativeElement as HTMLElement;

      expect(titles(el).length).toBe(5);
      expect(el.querySelector('[data-testid="jobs-filter-banner"]')).toBeNull();
    });

    it('narrows the list to open jobs of a specialty in a state, and says so', async () => {
      const fixture = await createAt('/jobs?open=1&specialty=Critical%20Care%20(ICU)&state=OR', jobs);
      const el = fixture.nativeElement as HTMLElement;

      expect(titles(el)).toEqual(['ICU Nurse']);
      const banner = el.querySelector('[data-testid="jobs-filter-banner"]')?.textContent?.replace(/\s+/g, ' ');
      expect(banner).toContain('Showing 1 of 5 jobs');
      expect(banner).toContain('open jobs, Critical Care (ICU), OR');
      expect(el.querySelector('[data-testid="jobs-filter-clear"]')?.getAttribute('href')).toBe('/jobs');
    });

    it('lists the jobs whose state cannot be read under "unknown state", and those with no specialty under "no specialty"', async () => {
      const unknown = await createAt('/jobs?open=1&specialty=Critical%20Care%20(ICU)&state=unknown', jobs);
      expect(titles(unknown.nativeElement as HTMLElement)).toEqual(['Remote ICU']);

      TestBed.resetTestingModule();
      const none = await createAt('/jobs?open=1&specialty=~none~&state=OR', jobs);
      expect(titles(none.nativeElement as HTMLElement)).toEqual(['Front Desk']);
    });

    it('says so when nothing matches', async () => {
      const fixture = await createAt('/jobs?open=1&specialty=Dermatology', jobs);
      const el = fixture.nativeElement as HTMLElement;

      expect(titles(el)).toEqual([]);
      expect(el.querySelector('[data-testid="jobs-filter-empty"]')?.textContent).toContain('No jobs match this filter.');
    });
  });

  it('opens the summary of a job from its row', () => {
    list.mockReturnValue(of([job('1', 'Engineer')]));
    const fixture = create();
    ((fixture.nativeElement as HTMLElement).querySelector('[data-testid="job-summary-open"]') as HTMLButtonElement).click();
    expect(fixture.componentInstance.summaryJob()?.id).toBe('1');
  });
});
