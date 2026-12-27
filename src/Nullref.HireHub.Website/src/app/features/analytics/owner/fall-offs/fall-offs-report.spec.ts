import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { FallOffReportModel } from '../../../../api/models/fall-off-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CsvExportService } from '../../../../shared/services/csv-export.service';
import { HelpPreferencesService } from '../../../../shared/tours/help-preferences.service';
import { fallOffReport } from '../owner-fixtures';
import { FallOffsReportComponent } from './fall-offs-report';

describe('FallOffsReportComponent (Chunk 67a)', () => {
  let fixture: ComponentFixture<FallOffsReportComponent>;
  let get: ReturnType<typeof vi.fn>;
  let download: ReturnType<typeof vi.fn>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const qa = (selector: string) => Array.from(el().querySelectorAll(selector)) as HTMLElement[];

  function create() {
    TestBed.configureTestingModule({
      imports: [FallOffsReportComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsFallOffsGet: get } },
        { provide: CsvExportService, useValue: { download } },
      ],
    });
    fixture = TestBed.createComponent(FallOffsReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get = vi.fn(() => of(fallOffReport()));
    download = vi.fn(() => of('file.csv'));
  });

  it('asks for the default grouping (recruiter) and shows the sentence, the tile and the chart', () => {
    create();
    expect(get).toHaveBeenCalledWith({ groupBy: 'recruiter' });
    expect(q('owner-falloffs-summary')?.textContent).toContain('12 of 140 placements due to start fell off (8.6%): 7 before the start, 5 during.');
    expect(q('kpi-value')?.textContent).toBe('8.6%');
    expect(q('kpi-note')?.textContent).toContain('12 of 140 fell off');
    expect(el().querySelector('app-stacked-bar-chart svg')).not.toBeNull();
  });

  it('draws the withheld months as gaps and says so in the sparkline description', () => {
    create();
    const line = q('sparkline-line')?.getAttribute('d') ?? '';
    expect(line.match(/M/g)).toHaveLength(2);
    expect(el().querySelector('app-sparkline desc')?.textContent).toContain('Nov 2025 <5 (withheld)');
  });

  it('keeps the tables in the page without any toggle, with <5 where figures are withheld', () => {
    create();
    const group = q('owner-falloffs-table')!;
    expect(group).not.toBeNull();
    expect(qa('[data-testid="owner-falloffs-row"]')).toHaveLength(3);
    expect(qa('[data-testid="owner-falloffs-row"]')[2].textContent).toContain('<5');
    expect(group.querySelectorAll('tfoot td')[4].textContent).toBe('8.6%');
    expect(q('owner-falloffs-reasons')?.querySelectorAll('tbody tr')).toHaveLength(4);
    expect(q('owner-falloffs-months')?.querySelectorAll('tbody tr')).toHaveLength(12);
    expect(q('owner-falloffs-months')?.textContent).toContain('<5');
  });

  it('gives the grouping as a real labelled select and reloads on a change', () => {
    const c = create();
    const select = q('owner-falloffs-group') as HTMLSelectElement;
    expect(select.tagName).toBe('SELECT');
    expect(select.closest('label')?.textContent).toContain('Group by');
    expect(Array.from(select.options).map((o) => o.textContent?.trim())).toEqual(['Recruiter', 'Client', 'Specialty']);
    get.mockReturnValue(of(fallOffReport({ groupBy: 'client', groups: [{ key: 'c1', label: 'Cedar Grove', dueToStart: 40, beforeStart: 2, afterStart: 1, rate: 0.075, isSuppressed: false }] })));
    select.value = 'client';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(c.groupBy()).toBe('client');
    expect(get).toHaveBeenLastCalledWith({ groupBy: 'client' });
    expect(q('owner-falloffs-row')?.textContent).toContain('Cedar Grove');
    expect(el().textContent).toContain('By client');
  });

  it('ignores a slow answer to an earlier request', () => {
    const first = new Subject<FallOffReportModel>();
    const second = new Subject<FallOffReportModel>();
    get = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
    const c = create();
    c.setGroup('client');
    second.next(fallOffReport({ groupBy: 'client', summary: 'Client answer.' }));
    first.next(fallOffReport({ summary: 'Stale answer.' }));
    fixture.detectChanges();
    expect(q('owner-falloffs-summary')?.textContent).toBe('Client answer.');
  });

  it('filters the party x reason table to the bar that was pressed, and back', () => {
    create();
    (q('sbc-bar-Facility') as unknown as SVGElement).dispatchEvent(new MouseEvent('click', { bubbles: true }));
    fixture.detectChanges();
    expect(q('owner-falloffs-reasons')?.querySelectorAll('tbody tr')).toHaveLength(1);
    expect(q('owner-falloffs-reasons')?.textContent).toContain('Census low');
    (q('owner-falloffs-clear') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(q('owner-falloffs-reasons')?.querySelectorAll('tbody tr')).toHaveLength(4);
  });

  it('has two CSV buttons that send the report keys, the grouping and the range on screen', () => {
    create();
    const buttons = qa('app-export-csv-button button');
    expect(buttons).toHaveLength(2);
    buttons[0].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'fall-offs', GroupBy: 'recruiter', From: '2025-11-01', To: '2026-10-31' }, 'fall-offs');
    buttons[1].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'fall-off-reasons', GroupBy: 'recruiter', From: '2025-11-01', To: '2026-10-31' }, 'fall-off-reasons');
  });

  it('shows a withheld report as a count and <5, with no chart of nothing', () => {
    const months = fallOffReport().months.map((m) => ({ ...m, dueToStart: 1, fallOffs: null, rate: null, isSuppressed: true }));
    get.mockReturnValue(of(fallOffReport({ isSuppressed: true, dueToStart: 3, fallOffs: null, beforeStart: null, afterStart: null, rate: null, byParty: [], months, groups: [], summary: '3 placements were due to start: fewer than 5, so the figures are withheld.' })));
    create();
    expect(q('kpi-value')?.textContent).toBe('3');
    expect(q('owner-falloffs-nochart')?.textContent).toContain('withheld');
    expect(el().querySelector('app-sparkline')).toBeNull();
    expect(q('owner-falloffs-table')?.querySelector('tfoot')?.textContent).toContain('<5');
    expect(q('owner-falloffs-note')?.textContent).toContain('withheld');
  });

  it('says it could not load and tries again', () => {
    get.mockReturnValueOnce(throwError(() => new Error('boom')));
    create();
    expect(q('owner-falloffs-error')?.textContent).toContain('could not be loaded');
    (q('owner-falloffs-retry') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(q('owner-falloffs-error')).toBeNull();
    expect(q('owner-falloffs-summary')).not.toBeNull();
  });
});
