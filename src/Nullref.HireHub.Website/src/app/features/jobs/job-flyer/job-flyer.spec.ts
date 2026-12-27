import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { AuthService } from '../../../core/auth/auth.service';
import { CareersService, PublicCompanyModel, PublicJobDetailModel } from '../../careers/careers.service';
import { JobFlyerComponent, capText } from './job-flyer';
import { QrCodeService } from './qr-code.service';

const company: PublicCompanyModel = {
  name: 'Acme Health',
  website: null,
  logoUrl: 'https://cdn.example/logo.png',
  primaryColorHex: '#aa2200',
  headline: null,
  careerSiteDescription: null,
};
const job = (over: Partial<PublicJobDetailModel> = {}): PublicJobDetailModel => ({
  id: 'j1',
  title: 'Travel ICU Nurse',
  location: 'Austin, TX',
  description: 'Long description',
  postedAt: null,
  employmentType: 'Contract',
  shift: 'Nights',
  summary: 'Join our ICU team.',
  compensationMin: 2000,
  compensationMax: 2400,
  compensationCurrency: 'USD',
  compensationPeriod: CompensationPeriodConstants.Weekly,
  ...over,
});

describe('capText', () => {
  it('returns null for empty input and short text unchanged', () => {
    expect(capText(null, 10)).toBeNull();
    expect(capText('  ', 10)).toBeNull();
    expect(capText('  a   b ', 10)).toBe('a b');
  });
  it('cuts long text at a word boundary with an ellipsis, within the cap', () => {
    const out = capText('word '.repeat(200), 400)!;
    expect(out.length).toBeLessThanOrEqual(400);
    expect(out.endsWith('word…')).toBe(true);
  });
});

describe('JobFlyerComponent', () => {
  const careers = { getCompany: vi.fn(), getJob: vi.fn() };
  const symbol = vi.fn((text: string) => new QrCodeService().symbol(text));

  function create(slug: string | null = 'acme') {
    TestBed.configureTestingModule({
      imports: [JobFlyerComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'j1' }) } } },
        { provide: CareersService, useValue: careers },
        { provide: QrCodeService, useValue: { symbol } },
        { provide: AuthService, useValue: { currentUser: () => (slug ? { tenantSlug: slug } : null) } },
      ],
    });
    const fixture = TestBed.createComponent(JobFlyerComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    careers.getCompany.mockReset().mockReturnValue(of(company));
    careers.getJob.mockReset().mockReturnValue(of(job()));
    symbol.mockClear();
  });

  afterEach(() => {
    document.body.classList.remove('flyer-printing');
    document.getElementById('flyer-page-size')?.remove();
  });

  it('encodes the career-site job URL with ?src=flyer and prints it without the tracking query', () => {
    const fixture = create();
    const c = fixture.componentInstance;
    const expected = `${window.location.origin}/careers/acme/jobs/j1?src=flyer`;
    expect(c.qrUrl()).toBe(expected);
    expect(symbol).toHaveBeenCalledWith(expected);
    // the drawn symbol is the one qrcode makes for exactly that URL
    const drawn = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="flyer-qr"] path')!;
    expect(drawn.getAttribute('d')).toBe(new QrCodeService().symbol(expected).path);
    const printed = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="flyer-url"]')!;
    expect(printed.textContent?.trim()).toBe(`${window.location.host}/careers/acme/jobs/j1`);
  });

  it('shows company, headline, title, details, pay, summary and the call to action', () => {
    const el = create().nativeElement as HTMLElement;
    const text = el.querySelector('[data-testid="flyer-sheet"]')!.textContent!;
    expect(text).toContain('Acme Health');
    expect(text).toContain("We're hiring");
    expect(text).toContain('Travel ICU Nurse');
    expect(text).toContain('Austin, TX');
    expect(text).toContain('Contract');
    expect(text).toContain('Nights');
    expect(text).toContain('per week');
    expect(text).toContain('Join our ICU team.');
    expect(text).toContain('Scan to apply');
    expect(text).toContain('under 5 minutes');
    expect(el.querySelector('img')?.getAttribute('src')).toBe('https://cdn.example/logo.png');
  });

  it('omits pay and details that are not set, and falls back to the description when there is no summary', () => {
    careers.getJob.mockReturnValue(
      of(job({ compensationMin: null, compensationMax: null, employmentType: null, shift: null, location: null, summary: null })),
    );
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('.flyer-sheet__pay')).toBeNull();
    expect(el.querySelector('.flyer-sheet__details')).toBeNull();
    expect(el.querySelector('.flyer-sheet__blurb')?.textContent).toContain('Long description');
  });

  it('caps a long summary at about 400 characters', () => {
    careers.getJob.mockReturnValue(of(job({ summary: 'lorem ipsum '.repeat(100) })));
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('.flyer-sheet__blurb')!.textContent!.length).toBeLessThanOrEqual(400);
  });

  it('for an externally-managed job still points the QR at the career-site page, not the external URL', () => {
    careers.getJob.mockReturnValue(
      of(job({ externalUrl: 'https://board.example/jobs/9', externalSourceLabel: 'Northwind Therapy' })),
    );
    const fixture = create();
    expect(fixture.componentInstance.qrUrl()).toContain('/careers/acme/jobs/j1?src=flyer');
    expect(fixture.componentInstance.qrUrl()).not.toContain('board.example');
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Scan to see the job and apply');
    expect(text).not.toContain('under 5 minutes');
  });

  it('switches the paper size (A4 / US Letter), writing the matching @page rule', () => {
    const fixture = create();
    const sheet = () => (fixture.nativeElement as HTMLElement).querySelector('[data-testid="flyer-sheet"]')!;
    const page = () => document.getElementById('flyer-page-size')!.textContent;
    expect(fixture.componentInstance.paper()).toBe('letter');
    expect(sheet().classList).toContain('flyer-sheet--letter');
    expect(page()).toContain('size: letter');

    const buttons = (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.flyer-toolbar__paper-btn');
    buttons[0].click(); // A4
    fixture.detectChanges();
    expect(sheet().classList).toContain('flyer-sheet--a4');
    expect(page()).toContain('size: A4');
  });

  it('prints with window.print()', () => {
    const print = vi.spyOn(window, 'print').mockImplementation(() => undefined);
    const fixture = create();
    fixture.componentInstance.print();
    expect(print).toHaveBeenCalledTimes(1);
    print.mockRestore();
  });

  it('marks the body for the print stylesheet while open and cleans up on destroy', () => {
    const fixture = create();
    expect(document.body.classList).toContain('flyer-printing');
    expect(document.getElementById('flyer-page-size')).not.toBeNull();
    fixture.destroy();
    expect(document.body.classList).not.toContain('flyer-printing');
    expect(document.getElementById('flyer-page-size')).toBeNull();
  });

  it('says there is nothing to print when the public API does not know the job', () => {
    careers.getJob.mockReturnValue(throwError(() => ({ status: 404 })));
    const fixture = create();
    const el = fixture.nativeElement as HTMLElement;
    expect(fixture.componentInstance.unavailable()).toBe(true);
    expect(el.querySelector('[data-testid="flyer-sheet"]')).toBeNull();
    expect(el.textContent).toContain('nothing to put on a flyer');
  });

  it('shows a busy state while loading and offers no Print yet', () => {
    careers.getJob.mockReturnValue(NEVER);
    const el = create().nativeElement as HTMLElement;
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it('is unavailable (no request) without a tenant slug', () => {
    const c = create(null).componentInstance;
    expect(c.unavailable()).toBe(true);
    expect(careers.getJob).not.toHaveBeenCalled();
  });
});
