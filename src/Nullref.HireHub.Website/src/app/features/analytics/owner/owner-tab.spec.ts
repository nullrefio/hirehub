import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { provideUsAtlasStub } from '../../../shared/components/us-map/us-map.testing';
import { CsvExportService } from '../../../shared/services/csv-export.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { client, listReport } from '../../clients/client-scorecard/client-scorecard-fixtures';
import { clearToStartReport, bookedGpReport, clinicianLtvReport, evaluationReport, fallOffReport, gpConcentrationReport, fileCompletenessReport, headsReport, placementMapReport, retentionReport } from './owner-fixtures';
import { ClearToStartService } from './clear-to-start.service';
import { OwnerTabComponent } from './owner-tab';

describe('OwnerTabComponent (Chunks 64a, 65b)', () => {
  let fixture: ComponentFixture<OwnerTabComponent>;
  let gpGet: ReturnType<typeof vi.fn>;
  let headsGet: ReturnType<typeof vi.fn>;
  let scorecardsGet: ReturnType<typeof vi.fn>;
  let concentrationGet: ReturnType<typeof vi.fn>;
  let fallOffsGet: ReturnType<typeof vi.fn>;
  let evaluationsGet: ReturnType<typeof vi.fn>;
  let download: ReturnType<typeof vi.fn>;
  let clearGet: ReturnType<typeof vi.fn>;
  let viewRates = true;
  let viewCandidates = true;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  async function settle() {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }
  async function create() {
    TestBed.configureTestingModule({
      imports: [OwnerTabComponent],
      providers: [
        provideRouter([]),
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsBookedGpGet: gpGet, apiV1AnalyticsHeadsOnBillingGet: headsGet, apiV1AnalyticsClientScorecardsGet: scorecardsGet, apiV1AnalyticsGpConcentrationGet: concentrationGet, apiV1AnalyticsFallOffsGet: fallOffsGet, apiV1AnalyticsEvaluationsGet: evaluationsGet, apiV1AnalyticsRetentionCohortsGet: () => of(retentionReport()), apiV1AnalyticsClinicianLtvGet: () => of(clinicianLtvReport()), apiV1AnalyticsPlacementMapGet: () => of(placementMapReport()), apiV1AnalyticsFileCompletenessGet: () => of(fileCompletenessReport()) } },
        { provide: ClearToStartService, useValue: { get: clearGet } },
        provideUsAtlasStub(),
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => (viewRates && p === Permission.ViewRates) || (viewCandidates && p === Permission.ViewCandidates) } },
        { provide: CsvExportService, useValue: { download } },
      ],
    });
    fixture = TestBed.createComponent(OwnerTabComponent);
    await settle();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    viewRates = true;
    viewCandidates = true;
    clearGet = vi.fn(() => of(clearToStartReport()));
    gpGet = vi.fn(() => of(bookedGpReport()));
    headsGet = vi.fn(() => of(headsReport()));
    scorecardsGet = vi.fn(() => of(listReport({ clients: [client('Aspen', 'a', {}, { startCount: 5 }), client('Birch', 'b', { SubmittalsPerStart: { value: 6 }, GpPerStart: { value: 900 } }, { startCount: 5, activeHeads: 8 })] })));
    concentrationGet = vi.fn(() => of(gpConcentrationReport()));
    fallOffsGet = vi.fn(() => of(fallOffReport()));
    evaluationsGet = vi.fn(() => of(evaluationReport()));
    download = vi.fn(() => of('file.csv'));
  });

  it('shows both cards with ViewRates: the sentence, the chart and the notes for revenue, and the heads chart', async () => {
    await create();
    expect(q('owner-gp-card')).not.toBeNull();
    expect(gpGet).toHaveBeenCalledWith({ weeks: 13 });
    expect(headsGet).toHaveBeenCalledTimes(1);
    expect(q('owner-gp-summary')?.textContent).toContain('$27,000 is contracted over the next 3 weeks');
    expect(el().querySelector('app-booked-gp-chart .bgc__svg')).not.toBeNull();
    expect(q('owner-gp-note')?.textContent).toBeTruthy();
    expect(q('owner-heads-summary')?.textContent).toContain('12 people are on billing this week');
    expect(el().querySelector('app-heads-chart .hc__svg')).not.toBeNull();
  });

  it('shows the Fall-offs section for every viewer, without ViewRates too (Chunk 67a)', async () => {
    viewRates = false;
    await create();
    expect(q('owner-falloffs-card')).not.toBeNull();
    expect(fallOffsGet).toHaveBeenCalledWith({ groupBy: 'recruiter' });
    expect(q('owner-falloffs-summary')?.textContent).toContain('12 of 140 placements due to start fell off (8.6%)');
  });

  it('shows the Retention section after Facility evaluations for every viewer (Chunk 67c)', async () => {
    await create();
    expect(q('owner-retention-summary')?.textContent).toContain('74%');
    const cards = Array.from(el().querySelectorAll('[data-testid="owner-evaluations-card"], [data-testid="owner-retention-card"]')).map((c) => c.getAttribute('data-testid'));
    expect(cards).toEqual(['owner-evaluations-card', 'owner-retention-card']);
  });

  it('shows the Placement map section after Retention for every viewer (Chunk 68d)', async () => {
    await create();
    expect(q('owner-placement-summary')?.textContent).toContain('14 clinicians on assignment at 4 facilities in 3 states');
    const cards = Array.from(el().querySelectorAll('[data-testid="owner-retention-card"], [data-testid="owner-placement-card"]')).map((c) => c.getAttribute('data-testid'));
    expect(cards).toEqual(['owner-retention-card', 'owner-placement-card']);
  });

  it('shows the Facility evaluations section after Fall-offs for every viewer (Chunk 67b-1)', async () => {
    viewRates = false;
    await create();
    expect(q('owner-evaluations-card')).not.toBeNull();
    expect(evaluationsGet).toHaveBeenCalledTimes(1);
    expect(q('owner-evaluations-summary')?.textContent).toContain('Clinicians rated 4 facilities');
    const cards = Array.from(el().querySelectorAll('[data-testid="owner-falloffs-card"], [data-testid="owner-evaluations-card"]')).map((c) => c.getAttribute('data-testid'));
    expect(cards).toEqual(['owner-falloffs-card', 'owner-evaluations-card']);
  });

  it('hides the revenue card, and never asks for it, without ViewRates, but still shows the heads card', async () => {
    viewRates = false;
    await create();
    expect(q('owner-gp-card')).toBeNull();
    expect(gpGet).not.toHaveBeenCalled();
    expect(q('owner-heads-card')).not.toBeNull();
    expect(q('owner-heads-summary')).not.toBeNull();
  });

  it('reloads revenue for 26 weeks and marks the pressed choice', async () => {
    const c = await create();
    expect(q('owner-weeks-13')?.getAttribute('aria-pressed')).toBe('true');
    q('owner-weeks-26')!.click();
    await settle();
    expect(gpGet).toHaveBeenLastCalledWith({ weeks: 26 });
    expect(q('owner-weeks-26')?.getAttribute('aria-pressed')).toBe('true');
    expect(c.gpExportParams()).toEqual({ Report: 'booked-gp', Weeks: 26 });
    q('owner-weeks-26')!.click();
    await settle();
    expect(gpGet).toHaveBeenCalledTimes(2);
  });

  it('exports with the weeks on screen, and the range the heads report came back with', async () => {
    const c = await create();
    expect(c.headsExportParams()).toEqual({ Report: 'heads-on-billing', From: '2026-10-12', To: '2026-11-22' });
    const buttons = Array.from(el().querySelectorAll('app-export-csv-button button')).filter((b) => !b.closest('app-fall-offs-report') && !b.closest('app-evaluations-report') && !b.closest('app-retention-report') && !b.closest('app-placement-map-report') && !b.closest('app-file-completeness-card'));
    expect(buttons).toHaveLength(4);
    (buttons[0] as HTMLButtonElement).click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'booked-gp', Weeks: 13 }, 'booked-gp');
    (buttons[1] as HTMLButtonElement).click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'heads-on-billing', From: '2026-10-12', To: '2026-11-22' }, 'heads-on-billing');
  });

  it('shows the data tables only when asked, with the same numbers as the charts', async () => {
    await create();
    expect(q('owner-gp-table')).toBeNull();
    q('owner-gp-table-toggle')!.click();
    q('owner-heads-table-toggle')!.click();
    await settle();
    expect(q('owner-gp-table-toggle')?.getAttribute('aria-expanded')).toBe('true');
    expect(q('owner-gp-table')?.querySelectorAll('tbody tr')).toHaveLength(3);
    expect(q('owner-gp-table')?.textContent).toContain('$27,760');
    expect(q('owner-heads-table')?.querySelectorAll('tbody tr')).toHaveLength(6);
    expect(q('owner-heads-table')?.textContent).toContain('Booked ahead');
    q('owner-gp-table-toggle')!.click();
    await settle();
    expect(q('owner-gp-table')).toBeNull();
  });

  it('shows skeletons while loading', async () => {
    gpGet = vi.fn(() => new Subject());
    headsGet = vi.fn(() => new Subject());
    scorecardsGet = vi.fn(() => new Subject());
    concentrationGet = vi.fn(() => new Subject());
    await create();
    expect(el().querySelectorAll('[aria-busy="true"]')).toHaveLength(4);
    expect(q('owner-gp-summary')).toBeNull();
  });

  it('shows an error with Try again on each card, and retries', async () => {
    gpGet = vi.fn(() => throwError(() => new Error('x')));
    headsGet = vi.fn(() => throwError(() => new Error('x')));
    await create();
    expect(q('owner-gp-error')?.textContent).toContain('could not be loaded');
    expect(q('owner-heads-error')?.getAttribute('role')).toBe('alert');
    gpGet.mockReturnValue(of(bookedGpReport()));
    headsGet.mockReturnValue(of(headsReport()));
    q('owner-gp-retry')!.click();
    q('owner-heads-retry')!.click();
    await settle();
    expect(q('owner-gp-error')).toBeNull();
    expect(q('owner-gp-summary')).not.toBeNull();
    expect(q('owner-heads-summary')).not.toBeNull();
  });

  it('ignores a slow answer to an earlier request (stale-response guard)', async () => {
    const first = new Subject<ReturnType<typeof bookedGpReport>>();
    const second = new Subject<ReturnType<typeof bookedGpReport>>();
    gpGet = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
    const c = await create();
    c.setWeeks(26);
    second.next(bookedGpReport({ weekCount: 26, totalContracted: 99000 }));
    first.next(bookedGpReport({ weekCount: 13, totalContracted: 1000 }));
    await settle();
    expect(c.gp()?.totalContracted).toBe(99000);
    expect(q('owner-gp-summary')?.textContent).toContain('$99,000');
  });

  it('shows withheld money and the dashes in the table when the report is suppressed', async () => {
    gpGet = vi.fn(() => of(bookedGpReport({ isSuppressed: true, assignmentCount: 3, totalContracted: null, totalUpside: null, totalExpected: null, weeks: [] })));
    await create();
    expect(q('owner-gp-summary')?.textContent).toContain('fewer than 5');
    expect(q('bgc-empty')).not.toBeNull();
    expect(q('owner-gp-table-toggle')).toBeNull();
  });

  it('shows the count without a chart or table when the weekly heads are withheld', async () => {
    headsGet = vi.fn(() => of(headsReport({ isSuppressed: true, candidateCount: 3, weeks: [{ weekStart: '2026-10-12', weekEnd: '2026-10-18', heads: null, isCurrent: true, isFuture: false }] })));
    await create();
    expect(q('owner-heads-summary')?.textContent).toContain('3 people were on billing');
    expect(q('hc-empty')).not.toBeNull();
    expect(q('owner-heads-table-toggle')).toBeNull();
  });

  describe('starts not clear card (Chunk 64b)', () => {
    it('shows the table in words, with the total in the header and the GP column with ViewRates', async () => {
      await create();
      expect(clearGet).toHaveBeenCalledTimes(1);
      expect(q('owner-clear-card')).not.toBeNull();
      expect(q('owner-clear-total')?.textContent).toContain('$11,400 GP at risk');
      expect(q('owner-clear-summary')?.textContent).toContain('2 assignments start in the next 14 days');
      const rows = Array.from(el().querySelectorAll('[data-testid="owner-clear-row"]'));
      expect(rows).toHaveLength(2);
      expect(rows[0].textContent).toContain('Hannah Brandt');
      expect(rows[0].textContent).toContain('Starts in 5 days');
      expect(rows[0].textContent).toContain('BLS (missing)');
      expect(rows[0].textContent).toContain('$7,200');
      expect(rows[1].textContent).toContain('State licence (expires before the job ends)');
      expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/candidates/p1');
      expect(q('owner-clear-card')?.querySelector('app-export-csv-button')).toBeNull();
    });

    it('leaves out the GP column and the total when the server withheld rates', async () => {
      clearGet = vi.fn(() => of(clearToStartReport({ ratesHidden: true, totalGpAtRisk: null })));
      await create();
      expect(q('owner-clear-total')).toBeNull();
      expect(Array.from(q('owner-clear-table')!.querySelectorAll('th')).map((h) => h.textContent?.trim())).not.toContain('GP');
      expect(q('owner-clear-card')?.textContent).not.toContain('$');
    });

    it('is absent, and never asked for, without ViewCandidates', async () => {
      viewCandidates = false;
      await create();
      expect(q('owner-clear-card')).toBeNull();
      expect(clearGet).not.toHaveBeenCalled();
    });

    it('says so when every start is clear', async () => {
      clearGet = vi.fn(() => of(clearToStartReport({ items: [], totalGpAtRisk: 0 })));
      await create();
      expect(q('owner-clear-summary')?.textContent).toContain('has its required credentials verified');
      expect(q('owner-clear-table')).toBeNull();
    });

    it('shows an error with Try again, and retries', async () => {
      clearGet = vi.fn().mockReturnValueOnce(throwError(() => new Error('boom'))).mockReturnValueOnce(of(clearToStartReport()));
      await create();
      expect(q('owner-clear-error')?.textContent).toContain('could not be loaded');
      q('owner-clear-retry')!.click();
      await settle();
      expect(q('owner-clear-error')).toBeNull();
      expect(q('owner-clear-table')).not.toBeNull();
    });

    it('ignores a slow answer to an earlier request (stale-response guard)', async () => {
      const first = new Subject<ReturnType<typeof clearToStartReport>>();
      const second = new Subject<ReturnType<typeof clearToStartReport>>();
      clearGet = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
      const c = await create();
      c.loadClearToStart();
      second.next(clearToStartReport({ totalGpAtRisk: 99000 }));
      first.next(clearToStartReport({ totalGpAtRisk: 1000 }));
      await settle();
      expect(c.clearToStart()?.totalGpAtRisk).toBe(99000);
      expect(q('owner-clear-total')?.textContent).toContain('$99,000');
    });
  });

  describe('client cards (Chunk 65b)', () => {
    const bounds = () => {
      const to = new Date().toISOString().slice(0, 10);
      return to;
    };

    it('loads both client cards for the default 90 days and renders the quadrant and the treemap', async () => {
      await create();
      expect(scorecardsGet).toHaveBeenCalledTimes(1);
      const args = scorecardsGet.mock.calls[0][0] as { from: string; to: string };
      expect(args.to).toBe(bounds());
      expect(concentrationGet).toHaveBeenCalledWith(args);
      expect(q('owner-range-90')?.getAttribute('aria-pressed')).toBe('true');
      expect(q('owner-quadrant-summary')?.textContent).toContain('plots 2 of 2 clients');
      expect(el().querySelector('app-quadrant-chart .qc__svg')).not.toBeNull();
      expect(q('owner-treemap-callout')?.textContent).toContain('Top client = 41% of GP');
      expect(el().querySelector('app-treemap .tm__svg')).not.toBeNull();
    });

    it('without ViewRates shows the quadrant in volume mode and neither renders nor asks for the treemap', async () => {
      viewRates = false;
      await create();
      expect(q('owner-treemap-card')).toBeNull();
      expect(concentrationGet).not.toHaveBeenCalled();
      expect(scorecardsGet).toHaveBeenCalledTimes(1);
      expect(q('owner-quadrant-summary')?.textContent).toContain('starts');
      expect(q('qc-corner-bottomLeft')?.textContent).toBe('Win more orders');
    });

    it('reloads both cards with one shared range when a chip is pressed, and marks the pressed chip', async () => {
      await create();
      q('owner-range-30')!.click();
      await settle();
      expect(scorecardsGet).toHaveBeenCalledTimes(2);
      expect(concentrationGet).toHaveBeenCalledTimes(2);
      const a = scorecardsGet.mock.calls[1][0] as { from: string; to: string };
      expect(concentrationGet).toHaveBeenLastCalledWith(a);
      const days = (Date.parse(a.to) - Date.parse(a.from)) / 86400000 + 1;
      expect(days).toBe(30);
      expect(q('owner-range-30')?.getAttribute('aria-pressed')).toBe('true');
      expect(q('owner-range-90')?.getAttribute('aria-pressed')).toBe('false');
      q('owner-range-30')!.click();
      await settle();
      expect(scorecardsGet).toHaveBeenCalledTimes(2);
    });

    it('exports the existing client-scorecards report and the gp-concentration report with the range of each report', async () => {
      await create();
      const buttons = el().querySelectorAll('app-export-csv-button button');
      (buttons[2] as HTMLButtonElement).click();
      expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'client-scorecards', From: '2026-08-01', To: '2026-10-29' }, 'client-scorecards');
      (buttons[3] as HTMLButtonElement).click();
      expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'gp-concentration', From: '2026-08-01', To: '2026-10-29' }, 'gp-concentration');
    });

    it('lists the clients left out under the quadrant and shows the tables only when asked', async () => {
      scorecardsGet = vi.fn(() => of(listReport()));
      await create();
      expect(q('owner-quadrant-leftout')?.textContent).toContain('Aspen Clinic: no starts in this range.');
      expect(q('owner-quadrant-leftout')?.textContent).toContain('No client');
      expect(q('owner-quadrant-table')).toBeNull();
      q('owner-quadrant-table-toggle')!.click();
      q('owner-treemap-table-toggle')!.click();
      await settle();
      expect(q('owner-quadrant-table')?.querySelectorAll('tbody tr')).toHaveLength(2);
      expect(q('owner-treemap-table')?.querySelectorAll('tbody tr')).toHaveLength(8);
      expect(q('owner-treemap-table')?.textContent).toContain('North Campus');
    });

    it('shows the count and the reason instead of a chart when the concentration is withheld', async () => {
      concentrationGet = vi.fn(() => of(gpConcentrationReport({ isSuppressed: true, assignmentCount: 3, clients: [], totalGp: null, topClientShare: null, topClientName: null, topThreeShare: null })));
      await create();
      expect(q('owner-treemap-suppressed')?.textContent).toContain('3 assignments counted, fewer than 5');
      expect(q('owner-treemap-callout')).toBeNull();
      expect(el().querySelector('app-treemap')).toBeNull();
      expect(q('owner-treemap-table-toggle')).toBeNull();
    });

    it('shows an error with Try again on each client card, and retries', async () => {
      scorecardsGet = vi.fn(() => throwError(() => new Error('x')));
      concentrationGet = vi.fn(() => throwError(() => new Error('x')));
      await create();
      expect(q('owner-quadrant-error')?.getAttribute('role')).toBe('alert');
      expect(q('owner-treemap-error')?.textContent).toContain('could not be loaded');
      scorecardsGet.mockReturnValue(of(listReport()));
      concentrationGet.mockReturnValue(of(gpConcentrationReport()));
      q('owner-quadrant-retry')!.click();
      q('owner-treemap-retry')!.click();
      await settle();
      expect(q('owner-quadrant-error')).toBeNull();
      expect(q('owner-quadrant-summary')).not.toBeNull();
      expect(q('owner-treemap-summary')).not.toBeNull();
    });

    it('ignores a slow answer to an earlier range (stale-response guard) on both cards', async () => {
      const s1 = new Subject<ReturnType<typeof listReport>>();
      const s2 = new Subject<ReturnType<typeof listReport>>();
      const g1 = new Subject<ReturnType<typeof gpConcentrationReport>>();
      const g2 = new Subject<ReturnType<typeof gpConcentrationReport>>();
      scorecardsGet = vi.fn().mockReturnValueOnce(s1).mockReturnValueOnce(s2);
      concentrationGet = vi.fn().mockReturnValueOnce(g1).mockReturnValueOnce(g2);
      const c = await create();
      c.setRange(180);
      s2.next(listReport({ to: '2026-10-28' }));
      g2.next(gpConcentrationReport({ totalGp: 99000 }));
      s1.next(listReport({ to: '2026-01-01' }));
      g1.next(gpConcentrationReport({ totalGp: 1000 }));
      await settle();
      expect(c.scorecards()?.to).toBe('2026-10-28');
      expect(c.concentration()?.totalGp).toBe(99000);
    });
  });
});
