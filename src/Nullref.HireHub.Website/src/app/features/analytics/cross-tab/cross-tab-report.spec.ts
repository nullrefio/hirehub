import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { CrossTabReportModel } from '../../../api/models/cross-tab-report-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { CrossTabReportComponent } from './cross-tab-report';

const report = (over: Partial<CrossTabReportModel> = {}): CrossTabReportModel => ({
  reportType: ReportTypeConstants.Cohort,
  from: '2026-07-06',
  to: '2026-10-03',
  rowDimension: 'specialty',
  columnDimension: 'state',
  dimensions: [],
  ticketCount: 20,
  isSuppressed: false,
  minimumSampleSize: 5,
  withheldCellCount: 1,
  maxHeaders: 25,
  rows: [
    { key: 'icu', name: 'ICU', isCatchAll: false, isSuppressed: false, total: 14 },
    { key: 'er', name: 'ER', isCatchAll: false, isSuppressed: false, total: 6 },
  ],
  columns: [
    { key: 'TX', name: 'TX', isCatchAll: false, isSuppressed: false, total: 12 },
    { key: 'OR', name: 'OR', isCatchAll: false, isSuppressed: false, total: 8 },
  ],
  cells: [
    { rowKey: 'icu', columnKey: 'TX', isSuppressed: false, count: 10 },
    { rowKey: 'icu', columnKey: 'OR', isSuppressed: true },
    { rowKey: 'er', columnKey: 'OR', isSuppressed: false, count: 6 },
  ],
  ...over,
});

describe('CrossTabReportComponent', () => {
  let get: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<CrossTabReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const click = (testId: string) => {
    (el().querySelector(`[data-testid="${testId}"]`) as HTMLElement).click();
    fixture.detectChanges();
  };
  const choose = (testId: string, value: string) => {
    const select = el().querySelector(`[data-testid="${testId}"]`) as HTMLSelectElement;
    select.value = value;
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  };

  function create() {
    TestBed.configureTestingModule({
      imports: [CrossTabReportComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsCrossTabGet: get } },
      ],
    });
    fixture = TestBed.createComponent(CrossTabReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get = vi.fn(() => of(report()));
  });

  it('asks for the last 90 days of specialty by state, and draws the heat grid with a summary, a withheld cell and the note', () => {
    create();

    expect(get).toHaveBeenCalledTimes(1);
    expect(get.mock.calls[0][0]).toMatchObject({ groupBy: 'specialty,state' });
    expect(el().querySelector('app-heat-grid')).not.toBeNull();
    expect(el().querySelector('[data-testid="xt-summary"]')?.textContent).toContain('20 applications');
    expect(el().querySelector('[data-testid="hg-cell-0-0"]')?.textContent?.trim()).toBe('10');
    expect(el().querySelector('[data-testid="hg-cell-0-1"]')?.textContent?.trim()).toBe('<5');
    expect(el().querySelector('[data-testid="hg-grand-total"]')?.textContent?.trim()).toBe('20');
    expect(el().querySelector('[data-testid="xt-note"]')?.textContent).toContain('"<5"');
    // The grid only shows counts: its cells are not buttons.
    expect(el().querySelector('app-heat-grid button')).toBeNull();
  });

  it('shows the same numbers as a plain table, with <5 in words', () => {
    create();
    click('xt-view-table');

    const table = el().querySelector('[data-testid="xt-table"]') as HTMLElement;
    expect(table.textContent).toContain('ICU');
    expect(table.textContent).toContain('<5');
    expect(table.querySelectorAll('tbody tr').length).toBe(2);
    expect(el().querySelector('app-heat-grid')).toBeNull();
    expect(el().querySelector('[data-testid="xt-view-table"]')?.getAttribute('aria-pressed')).toBe('true');
  });

  it('reloads on a preset, a dimension, a swap and a range, and exports what is on screen', () => {
    const c = create();

    click('xt-preset-recruiter-stage');
    expect(get.mock.calls[1][0]).toMatchObject({ groupBy: 'recruiter,stage' });
    expect(el().querySelector('[data-testid="xt-preset-recruiter-stage"]')?.getAttribute('aria-pressed')).toBe('true');

    choose('xt-columns', 'source');
    expect(get.mock.calls[2][0]).toMatchObject({ groupBy: 'recruiter,source' });
    expect(el().querySelector('[data-testid="xt-preset-recruiter-stage"]')?.getAttribute('aria-pressed')).toBe('false');

    click('xt-swap');
    expect(get.mock.calls[3][0]).toMatchObject({ groupBy: 'source,recruiter' });

    click('xt-range-30');
    expect(get).toHaveBeenCalledTimes(5);
    expect(c.exportParams()).toMatchObject({ Report: 'cross-tab', GroupBy: 'source,recruiter' });
  });

  it('never asks for the same dimension twice: choosing the other side\'s dimension swaps them', () => {
    create();

    choose('xt-rows', 'state');

    expect(get.mock.calls[1][0]).toMatchObject({ groupBy: 'state,specialty' });
  });

  it('does not reload for the choice already made', () => {
    create();
    click('xt-preset-specialty-state');
    click('xt-range-90');
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('shows only the count when the whole range is under the minimum', () => {
    get.mockReturnValue(of(report({ isSuppressed: true, ticketCount: 3, rows: [], columns: [], cells: [] })));
    create();

    expect(el().querySelector('app-heat-grid')).toBeNull();
    expect(el().querySelector('[data-testid="xt-suppressed"]')?.textContent).toContain('Only 3 applications');
    expect(el().querySelector('[data-testid="xt-summary"]')?.textContent).toContain('withheld');
  });

  it('says so when there is nothing, and when the load fails', () => {
    get.mockReturnValue(of(report({ ticketCount: 0, isSuppressed: true, rows: [], columns: [], cells: [] })));
    create();
    expect(el().querySelector('[data-testid="xt-empty"]')).not.toBeNull();

    TestBed.resetTestingModule();
    get = vi.fn(() => throwError(() => new Error('x')));
    create();
    expect(el().querySelector('[data-testid="xt-error"]')?.textContent).toContain('could not be loaded');
  });

  it('ignores a late answer to an earlier request', () => {
    const first = new Subject<CrossTabReportModel>();
    get = vi.fn().mockReturnValueOnce(first.asObservable()).mockReturnValue(of(report({ ticketCount: 7 })));
    const c = create();

    c.setRange(30);
    first.next(report({ ticketCount: 99 }));

    expect(c.report()?.ticketCount).toBe(7);
  });
});
