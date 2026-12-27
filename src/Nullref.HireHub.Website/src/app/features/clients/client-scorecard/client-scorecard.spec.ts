import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of } from 'rxjs';
import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { ClientScorecardReportModel } from '../../../api/models/client-scorecard-report-model';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ClientService } from '../../../shared/services/client.service';
import { addDays } from '../../analytics/flow/date-range';
import { ClientScorecardComponent } from './client-scorecard';
import { client, scorecardReport } from './client-scorecard-fixtures';

describe('ClientScorecardComponent', () => {
  let scorecard: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<ClientScorecardComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (selector: string) => el().querySelector(selector) as HTMLElement | null;
  const tileText = () => Array.from(el().querySelectorAll('app-kpi-tile')).map((t) => t.textContent?.replace(/\s+/g, ' ').trim() ?? '');

  function create(result: unknown = of(scorecardReport())) {
    scorecard = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [ClientScorecardComponent],
      providers: [
        { provide: ClientService, useValue: { scorecard } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    fixture = TestBed.createComponent(ClientScorecardComponent);
    fixture.componentRef.setInput('clientId', 'c1');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('asks for the trailing 90 days of the client when it opens', async () => {
    create();
    await fixture.whenStable();

    expect(scorecard).toHaveBeenCalledTimes(1);
    const [id, from, to] = scorecard.mock.calls[0];
    expect(id).toBe('c1');
    expect(to).toBe(new Date().toISOString().slice(0, 10));
    expect(addDays(to, -89)).toBe(from);
    expect(q('[data-testid="scorecard-preset-90"]')!.getAttribute('aria-pressed')).toBe('true');
  });

  it('draws six tiles with the agency beside each figure, and the agency note', async () => {
    create();
    await fixture.whenStable();
    fixture.detectChanges();

    const tiles = tileText();
    expect(tiles).toHaveLength(6);
    expect(tiles[0]).toContain('Response time');
    expect(tiles[0]).toContain('0.9 days');
    expect(tiles[0]).toContain('faster than the agency (agency 1.6 days)');
    expect(tiles[5]).toContain('GP per hour');
    expect(tiles[5]).toContain('$14.20/hr');
    expect(q('[data-testid="scorecard-agency-note"]')!.textContent).toContain('Agency figures include this client.');
    expect(q('[data-testid="scorecard-summary"]')!.textContent).toContain('answered submittals in 0.9 days (agency 1.6 days)');
    // A figure with a trend gets a sparkline, one without does not.
    expect(el().querySelectorAll('app-kpi-tile app-sparkline').length).toBeGreaterThan(0);
  });

  it('swaps GP per hour for submittals per start, and hides every money row, without ViewRates', async () => {
    create(of(scorecardReport({ canViewRates: false })));
    await fixture.whenStable();
    fixture.detectChanges();

    const tiles = tileText();
    expect(tiles).toHaveLength(6);
    expect(tiles[5]).toContain('Submittals per start');
    expect(tiles.join(' ')).not.toContain('GP per hour');
    const names = Array.from(el().querySelectorAll('[data-testid="scorecard-table"] tbody th')).map((th) => th.textContent!.trim());
    expect(names.some((n) => n.startsWith('Total GP'))).toBe(false);
    expect(q('[data-testid="scorecard-strip"]')!.textContent).not.toContain('<5');
    expect(q('[data-testid="scorecard-table"]')!.textContent).not.toContain('<5');
  });

  it('prints <5 and the reason for a withheld figure, with no sparkline', async () => {
    const withheld = client('Cedar Grove Health', 'c1', { [F.ResponseDays]: { value: null, isSuppressed: true, sampleSize: 3 } });
    create(of(scorecardReport({}, withheld)));
    await fixture.whenStable();
    fixture.detectChanges();

    const first = el().querySelector('app-kpi-tile')!;
    expect(first.textContent).toContain('<5');
    expect(first.textContent).toContain('Fewer than 5');
    expect(first.querySelector('app-sparkline')).toBeNull();
    const row = q('[data-testid="scorecard-table"] tbody tr')!;
    expect(row.textContent).toContain('<5');
  });

  it('lists all ten figures with N and the agency in the All figures table', async () => {
    create();
    await fixture.whenStable();
    fixture.detectChanges();

    const head = Array.from(el().querySelectorAll('[data-testid="scorecard-table"] thead th')).map((c) => c.textContent?.trim());
    expect(head).toEqual(['Figure', 'This client', 'N', 'Agency', 'Agency N', 'Compared with the agency']);
    expect(el().querySelectorAll('[data-testid="scorecard-table"] tbody tr')).toHaveLength(10);
    const cells = Array.from(q('[data-testid="scorecard-table"] tbody tr')!.querySelectorAll('td')).map((c) => c.textContent?.trim());
    expect(cells).toEqual(['0.9 days', '12', '1.6 days', '90', 'faster than the agency']);
  });

  it('reloads for 30 days, once, when that is chosen', async () => {
    create();
    await fixture.whenStable();
    q('[data-testid="scorecard-preset-30"]')!.click();
    fixture.detectChanges();
    q('[data-testid="scorecard-preset-30"]')!.click();

    expect(scorecard).toHaveBeenCalledTimes(2);
    const [, from, to] = scorecard.mock.calls[1];
    expect(addDays(to, -29)).toBe(from);
    expect(q('.scorecard__sub')!.textContent).toContain('last 30 days');
  });

  it('sends the export query with the client and the range', async () => {
    const component = create();
    await fixture.whenStable();
    const params = component.exportParams();
    expect(params['Report']).toBe('client-scorecard');
    expect(params['ClientId']).toBe('c1');
    expect(params['To']).toBe(new Date().toISOString().slice(0, 10));
  });

  it('says so when the client had nothing in the range', async () => {
    const empty = client('Cedar Grove Health', 'c1', {}, { submittalCount: 0, startCount: 0 });
    empty.figures.forEach((f) => (f.sampleSize = 0));
    create(of(scorecardReport({}, empty)));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(q('[data-testid="scorecard-empty"]')!.textContent).toContain('No submittals or openings for this client in the last 90 days.');
    expect(q('[data-testid="scorecard-strip"]')).toBeNull();
  });

  it('shows an error with Try again, and a skeleton while loading', async () => {
    const pending = new Subject<ClientScorecardReportModel>();
    create(pending);
    expect(q('[data-testid="scorecard-loading"]')).not.toBeNull();
    pending.error(new Error('x'));
    fixture.detectChanges();
    expect(q('[data-testid="scorecard-error"]')).not.toBeNull();

    scorecard.mockReturnValue(of(scorecardReport()));
    q('[data-testid="scorecard-retry"]')!.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(q('[data-testid="scorecard-error"]')).toBeNull();
    expect(q('[data-testid="scorecard-strip"]')).not.toBeNull();
  });

  it('can be reached with the keyboard in reading order: range buttons, export, then the table region', async () => {
    create();
    await fixture.whenStable();
    fixture.detectChanges();

    const focusable = Array.from(el().querySelectorAll<HTMLElement>('button, [tabindex="0"]')).map((n) => n.tagName.toLowerCase() + (n.getAttribute('data-testid') ?? n.getAttribute('aria-label') ?? ''));
    expect(focusable.slice(0, 3)).toEqual(['buttonscorecard-preset-30', 'buttonscorecard-preset-90', 'buttonscorecard-preset-180']);
    expect(focusable[focusable.length - 1]).toContain('All scorecard figures data table');
  });
});
