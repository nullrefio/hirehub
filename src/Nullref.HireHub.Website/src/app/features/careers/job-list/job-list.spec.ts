import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { CareersService } from '../careers.service';
import { JobListComponent } from './job-list';

describe('JobListComponent', () => {
  const careers = { getCompany: vi.fn(), listJobs: vi.fn(), getJob: vi.fn() };

  function create(query: Record<string, string> = {}) {
    TestBed.configureTestingModule({
      imports: [JobListComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme', jobId: 'j1' }), queryParamMap: convertToParamMap(query) } },
        },
        { provide: CareersService, useValue: careers },
      ],
    });
    const fixture = TestBed.createComponent(JobListComponent);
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

  it('marks client-owned jobs with "Apply on {source}" and leaves native jobs alone', () => {
    careers.listJobs.mockReturnValue(
      of([
        { id: 'a', title: 'Native', location: null, postedAt: null },
        { id: 'b', title: 'External', location: null, postedAt: null, externalUrl: 'https://board.example/1', externalSourceLabel: 'Northwind Therapy' },
      ]),
    );
    const el = create().nativeElement as HTMLElement;
    const sources = el.querySelectorAll('.careers-page__job-source');
    expect(sources).toHaveLength(1);
    expect(sources[0].textContent).toContain('Apply on Northwind Therapy');
  });

  it('remembers a ?ref= referral code for the apply form', () => {
    create({ ref: 'ABCDEFGHJKLM' });
    expect(sessionStorage.getItem('hirehub.referral.acme')).toBe('ABCDEFGHJKLM');
  });

  it('removes the skeleton and shows the not-found state when loading fails', () => {
    careers.listJobs.mockReturnValue(throwError(() => ({ status: 404 })));
    const fixture = create();
    const el = fixture.nativeElement as HTMLElement;
    expect(fixture.componentInstance.loading()).toBe(false);
    expect(el.textContent).toContain('could not be found');
    expect(el.querySelector('[aria-busy="true"]')).toBeNull();
  });

  it('sets the page title and description from the company and restores them on destroy', () => {
    document.title = 'HireHub';
    careers.getCompany.mockReturnValue(of({ name: 'Acme', website: null, logoUrl: null, primaryColorHex: null, headline: 'Join us', careerSiteDescription: null }));
    const fixture = create();
    fixture.detectChanges();
    expect(document.title).toBe('Acme careers');
    expect(document.head.querySelector('meta[name="description"]')?.getAttribute('content')).toBe('Join us');
    expect(document.getElementById('hh-jobposting')).toBeNull();
    fixture.destroy();
    expect(document.title).toBe('HireHub');
    expect(document.head.querySelector('meta[name="description"]')).toBeNull();
  });
});
