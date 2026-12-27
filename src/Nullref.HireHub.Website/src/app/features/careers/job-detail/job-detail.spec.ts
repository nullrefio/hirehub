import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { CareersService } from '../careers.service';
import { JobDetailComponent } from './job-detail';

describe('JobDetailComponent', () => {
  const careers = { getCompany: vi.fn(), listJobs: vi.fn(), getJob: vi.fn() };

  function create(query: Record<string, string> = {}) {
    TestBed.configureTestingModule({
      imports: [JobDetailComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ tenantSlug: 'acme', jobId: 'j1' }),
              queryParamMap: convertToParamMap(query),
            },
          },
        },
        { provide: CareersService, useValue: careers },
      ],
    });
    const fixture = TestBed.createComponent(JobDetailComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    sessionStorage.clear();
    careers.getCompany.mockReset().mockReturnValue(NEVER);
    careers.listJobs.mockReset().mockReturnValue(NEVER);
    careers.getJob.mockReset().mockReturnValue(NEVER);
  });

  it('shows a busy skeleton and no not-found message while loading', () => {
    const fixture = create();
    const el = fixture.nativeElement as HTMLElement;
    expect(fixture.componentInstance.loading()).toBe(true);
    expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
    expect(el.textContent).not.toContain('could not be found');
  });

  const detail = (over = {}) => ({ id: 'j1', title: 'Travel PT', location: null, description: 'd', postedAt: null, ...over });

  it('links a native job to the in-app apply form', () => {
    careers.getJob.mockReturnValue(of(detail()));
    const el = create().nativeElement as HTMLElement;
    const link = el.querySelector('.careers-page__apply-btn') as HTMLAnchorElement;
    expect(link.textContent).toContain('Apply for this Position');
    expect(link.getAttribute('href')).toBe('/careers/acme/jobs/j1/apply');
  });

  it('keeps ?src=flyer on the apply link so a flyer applicant is reported as such', () => {
    careers.getJob.mockReturnValue(of(detail()));
    const el = create({ src: 'flyer' }).nativeElement as HTMLElement;
    const link = el.querySelector('.careers-page__apply-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/careers/acme/jobs/j1/apply?src=flyer');
  });

  it('drops an unknown ?src value from the apply link', () => {
    careers.getJob.mockReturnValue(of(detail()));
    const el = create({ src: 'evil' }).nativeElement as HTMLElement;
    const link = el.querySelector('.careers-page__apply-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/careers/acme/jobs/j1/apply');
  });

  it('keeps a referral ?ref= on the apply link, next to the flyer source, so the apply form still knows it', () => {
    careers.getJob.mockReturnValue(of(detail()));
    const el = create({ ref: 'ABCDEFGHJKLM', src: 'flyer' }).nativeElement as HTMLElement;
    const link = el.querySelector('.careers-page__apply-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/careers/acme/jobs/j1/apply?src=flyer&ref=ABCDEFGHJKLM');
  });

  it('drops a ?ref= value that cannot be a code from the apply link', () => {
    careers.getJob.mockReturnValue(of(detail()));
    const el = create({ ref: 'x y' }).nativeElement as HTMLElement;
    const link = el.querySelector('.careers-page__apply-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/careers/acme/jobs/j1/apply');
  });

  it('shows "Apply on {source}" linking to the external URL for a client-owned job', () => {
    careers.getJob.mockReturnValue(of(detail({ externalUrl: 'https://board.example/jobs/1', externalSourceLabel: 'Northwind Therapy' })));
    const el = create().nativeElement as HTMLElement;
    const link = el.querySelector('.careers-page__apply-btn') as HTMLAnchorElement;
    expect(link.textContent).toContain('Apply on Northwind Therapy');
    expect(link.getAttribute('href')).toBe('https://board.example/jobs/1');
    expect(link.getAttribute('rel')).toContain('noopener');
    expect(el.textContent).not.toContain('Apply for this Position');
  });

  it('removes the skeleton and shows the not-found state when loading fails', () => {
    careers.getJob.mockReturnValue(throwError(() => ({ status: 404 })));
    const fixture = create();
    const el = fixture.nativeElement as HTMLElement;
    expect(fixture.componentInstance.loading()).toBe(false);
    expect(el.textContent).toContain('could not be found');
    expect(el.querySelector('[aria-busy="true"]')).toBeNull();
  });

  it('adds the JobPosting script and page title once loaded, and removes them on destroy', () => {
    careers.getCompany.mockReturnValue(of({ name: 'Acme', website: null, logoUrl: null, primaryColorHex: null, headline: null, careerSiteDescription: null }));
    careers.getJob.mockReturnValue(of(detail({ summary: 'A summary' })));
    const fixture = create();
    fixture.detectChanges();
    const script = document.getElementById('hh-jobposting');
    expect(script?.getAttribute('type')).toBe('application/ld+json');
    const data = JSON.parse(script!.textContent!);
    expect(data['@type']).toBe('JobPosting');
    expect(data.hiringOrganization.name).toBe('Acme');
    expect(data.directApply).toBe(true);
    expect(document.title).toBe('Travel PT at Acme');
    expect(document.head.querySelector('meta[name="description"]')?.getAttribute('content')).toBe('A summary');

    fixture.destroy();
    expect(document.getElementById('hh-jobposting')).toBeNull();
    expect(document.head.querySelector('meta[name="description"]')).toBeNull();
  });

  it('reports directApply false for an external job', () => {
    careers.getJob.mockReturnValue(of(detail({ externalUrl: 'https://board.example/jobs/1', externalSourceLabel: 'Board' })));
    const fixture = create();
    fixture.detectChanges();
    expect(JSON.parse(document.getElementById('hh-jobposting')!.textContent!).directApply).toBe(false);
    fixture.destroy();
  });

  it('adds no script when the job is not found', () => {
    careers.getJob.mockReturnValue(throwError(() => ({ status: 404 })));
    create().detectChanges();
    expect(document.getElementById('hh-jobposting')).toBeNull();
  });
});
