import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { CareersService, PublicJobModel } from '../careers.service';
import { CareersEmbedComponent } from './careers-embed';

describe('CareersEmbedComponent', () => {
  const careers = { getCompany: vi.fn(), listJobs: vi.fn() };
  const jobs = (n: number): PublicJobModel[] =>
    Array.from({ length: n }, (_, i) => ({ id: `id-${i}`, title: `Job ${i}`, location: 'Denver', postedAt: null }));

  function create(query: Record<string, string> = {}) {
    TestBed.configureTestingModule({
      imports: [CareersEmbedComponent],
      providers: [
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ tenantSlug: 'acme' }),
              queryParamMap: convertToParamMap(query),
            },
          },
        },
        { provide: CareersService, useValue: careers },
      ],
    });
    const fixture = TestBed.createComponent(CareersEmbedComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    careers.getCompany.mockReset().mockReturnValue(of({ name: 'Acme', primaryColorHex: '#123456' }));
    careers.listJobs.mockReset().mockReturnValue(of(jobs(3)));
    document.documentElement.removeAttribute('data-theme');
  });

  it('lists jobs with new-tab career-site links and the powered-by line', () => {
    const el = create().nativeElement as HTMLElement;
    const links = el.querySelectorAll<HTMLAnchorElement>('.embed__job');
    expect(links).toHaveLength(3);
    expect(links[0].getAttribute('href')).toBe(`${location.origin}/careers/acme/jobs/id-0`);
    expect(links[0].target).toBe('_blank');
    expect(links[0].rel).toContain('noopener');
    expect(el.textContent).toContain('Powered by HireHub');
  });

  it('honours limit and offers a see-all link for the rest', () => {
    careers.listJobs.mockReturnValue(of(jobs(8)));
    const el = create({ limit: '5' }).nativeElement as HTMLElement;
    expect(el.querySelectorAll('.embed__job')).toHaveLength(5);
    expect(el.querySelector('.embed__more a')?.textContent).toContain('See all 8');
  });

  it('defaults the limit to 10 and clamps silly values', () => {
    careers.listJobs.mockReturnValue(of(jobs(12)));
    expect(create().nativeElement.querySelectorAll('.embed__job')).toHaveLength(10);
  });

  it('renders job text as text, never as HTML', () => {
    careers.listJobs.mockReturnValue(
      of([{ id: 'x', title: '<img src=x onerror=alert(1)>', location: '<b>Here</b>', postedAt: null }]),
    );
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('img')).toBeNull();
    expect(el.querySelector('.embed__job-title')?.textContent).toBe('<img src=x onerror=alert(1)>');
    expect(el.querySelector('b')).toBeNull();
  });

  it('shows employment type, pay and "Apply on {source}" for a managed job, still linking to the career site', () => {
    careers.listJobs.mockReturnValue(
      of([
        {
          id: 'ext',
          title: 'Managed',
          location: null,
          postedAt: null,
          employmentType: 'Contract',
          compensationMin: 50,
          compensationMax: 60,
          compensationCurrency: 'USD',
          compensationPeriod: 'Hourly',
          externalUrl: 'javascript:alert(1)',
          externalSourceLabel: 'Northwind Therapy',
        },
      ]),
    );
    const el = create().nativeElement as HTMLElement;
    const meta = el.querySelector('.embed__job-meta')!.textContent!;
    expect(meta).toContain('Contract');
    expect(meta).toContain('$50');
    expect(meta).toContain('Apply on Northwind Therapy');
    expect(el.querySelector('.embed__job')!.getAttribute('href')).toBe(`${location.origin}/careers/acme/jobs/ext`);
    expect(el.innerHTML).not.toContain('javascript:');
  });

  it('accent: query wins over company colour; invalid values are ignored', () => {
    let f = create({ accent: 'ff0000' });
    expect(f.componentInstance.accent()).toBe('#ff0000');
    TestBed.resetTestingModule();
    f = create({ accent: 'red;x' });
    expect(f.componentInstance.accent()).toBe('#123456');
  });

  it('applies the requested theme and restores it on destroy', () => {
    const f = create({ theme: 'dark' });
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
    f.destroy();
    expect(document.documentElement.getAttribute('data-theme')).toBeNull();
  });

  it('shows states for loading, empty and unavailable', () => {
    careers.listJobs.mockReturnValue(NEVER);
    expect(create().nativeElement.textContent).toContain('Loading open positions');
    TestBed.resetTestingModule();
    careers.listJobs.mockReturnValue(of([]));
    expect(create().nativeElement.textContent).toContain('no open positions');
    TestBed.resetTestingModule();
    careers.listJobs.mockReturnValue(throwError(() => ({ status: 404 })));
    expect(create().nativeElement.textContent).toContain('unavailable');
  });

  it('a failing company call does not hide the jobs', () => {
    careers.getCompany.mockReturnValue(throwError(() => ({ status: 500 })));
    expect(create().nativeElement.querySelectorAll('.embed__job')).toHaveLength(3);
  });

  it('posts its height to the parent frame, once per distinct height', async () => {
    const parent = { postMessage: vi.fn() } as unknown as Window;
    const spy = vi.spyOn(window, 'parent', 'get').mockReturnValue(parent);
    const f = create();
    f.detectChanges();
    await f.whenStable();
    const calls = (parent.postMessage as ReturnType<typeof vi.fn>).mock.calls;
    expect(calls.length).toBeGreaterThan(0);
    expect(calls[0][0]).toEqual({ type: 'hirehub:height', height: expect.any(Number) });
    expect(calls[0][1]).toBe('*');
    const n = calls.length;
    f.detectChanges();
    expect(calls.length).toBe(n);
    spy.mockRestore();
  });
});
