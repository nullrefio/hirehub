import { signal } from '@angular/core';
import { provideUsAtlasStub } from '../../../shared/components/us-map/us-map.testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { SupplyDemandReportModel } from '../../../api/models/supply-demand-report-model';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { supplyDemand } from './supply-demand-fixtures';
import { SupplyDemandReportComponent } from './supply-demand-report';

describe('SupplyDemandReportComponent', () => {
  let get: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<SupplyDemandReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = <T extends Element = HTMLElement>(testId: string) => el().querySelector(`[data-testid="${testId}"]`) as T | null;
  const text = (testId: string) => q(testId)?.textContent?.replace(/\s+/g, ' ').trim();
  const click = async (testId: string) => {
    q<HTMLButtonElement>(testId)!.click();
    fixture.detectChanges();
    await fixture.whenStable();
  };

  async function create(result: unknown = of(supplyDemand()), permissions: Permission[] = [Permission.ViewCandidates, Permission.ManageJobs]) {
    get = vi.fn(() => result);
    navigate = vi.fn(() => Promise.resolve(true));
    TestBed.configureTestingModule({
      imports: [SupplyDemandReportComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsSupplyDemandGet: get } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => permissions.includes(p) } },
        { provide: Router, useValue: { navigate } },
        provideUsAtlasStub(),
      ],
    });
    fixture = TestBed.createComponent(SupplyDemandReportComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture.componentInstance;
  }

  it('asks for the default 30 days and shows the live summary sentence and the diverging grid', async () => {
    await create();

    expect(get).toHaveBeenCalledWith({ horizonDays: 30 });
    expect(text('sd-summary')).toContain('19 people are free to start within 30 days against 12 open openings');
    expect(q('sd-summary')?.getAttribute('aria-live')).toBe('polite');
    expect(q('hg-cell-0-0')?.textContent?.trim()).toBe('+7');
    expect(el().querySelector('[data-testid="hg-col-NV"]')).toBeNull();
  });

  it('reloads for another horizon and passes it to the CSV export', async () => {
    const c = await create();

    await click('sd-horizon-60');

    expect(get).toHaveBeenLastCalledWith({ horizonDays: 60 });
    expect(c.exportParams()).toEqual({ Report: 'supply-demand', HorizonDays: 60 });
    expect(q('sd-horizon-60')?.getAttribute('aria-pressed')).toBe('true');
    expect(q('sd-horizon-30')?.getAttribute('aria-pressed')).toBe('false');
  });

  it('ignores a slow answer for a horizon that is no longer selected', async () => {
    const first = new Subject<SupplyDemandReportModel>();
    const second = new Subject<SupplyDemandReportModel>();
    const c = await create(first);
    get.mockReturnValue(second);

    await click('sd-horizon-14');
    second.next(supplyDemand({ horizonDays: 14, benchCount: 8 }));
    first.next(supplyDemand({ horizonDays: 30, benchCount: 99 }));
    fixture.detectChanges();

    expect(c.report()?.benchCount).toBe(8);
  });

  it('switches between grid, table and map with aria-pressed, and the map between Gap and Bench coverage', async () => {
    await create();

    await click('sd-view-table');
    expect(q('sd-view-table')?.getAttribute('aria-pressed')).toBe('true');
    expect(q('sd-table')).not.toBeNull();
    expect(q('hg-cell-0-0')).toBeNull();
    expect(el().querySelector('[data-testid="sd-table"] tbody tr th')?.textContent?.trim()).toBe('Critical Care (ICU)');

    await click('sd-view-map');
    expect(el().querySelector('app-us-map [data-state="TX"]')?.getAttribute('data-style')).toBe('gap-surplus');
    expect(q('sd-map-gap')?.getAttribute('aria-pressed')).toBe('true');

    await click('sd-map-coverage');
    expect(q('sd-map-coverage')?.getAttribute('aria-pressed')).toBe('true');
    expect(el().querySelector('app-us-map [data-state="NV"]')?.getAttribute('data-style')).toBe('l3');
    expect(el().querySelector('app-us-map [data-state="WA"]')?.getAttribute('data-style')).toBe('withheld');
  });

  it('selects a cell with the keyboard (Enter) and shows the detail line with both links', async () => {
    await create();
    const cell = q<HTMLButtonElement>('hg-cell-0-0')!;

    cell.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();
    expect((document.activeElement as HTMLElement | null)?.getAttribute('data-testid')).toBe('hg-cell-0-1');

    cell.focus();
    cell.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(text('sd-detail-text')).toBe('Critical Care (ICU) · TX: 7 on the bench, 0 open openings: surplus of 7.');
    expect(text('sd-see-candidates')).toBe('See the 7 candidates');
    expect(q('sd-see-jobs')).toBeNull();
  });

  it('opens the candidate list with the horizon, specialty and state, and the job list for a cell with openings', async () => {
    await create();

    (q<HTMLButtonElement>('hg-cell-0-0'))!.click();
    fixture.detectChanges();
    await click('sd-see-candidates');
    expect(navigate).toHaveBeenCalledWith(['/candidates'], { queryParams: { availableWithinDays: 30, specialty: 'Critical Care (ICU)', benchState: 'TX' } });

    q<HTMLButtonElement>('hg-cell-1-2')!.click();
    fixture.detectChanges();
    expect(q('sd-see-candidates')).toBeNull();
    await click('sd-see-jobs');
    expect(navigate).toHaveBeenCalledWith(['/jobs'], { queryParams: { open: '1', specialty: 'Med/Surg', state: 'WA' } });
  });

  it('hides the links the viewer may not follow', async () => {
    await create(of(supplyDemand()), []);
    q<HTMLButtonElement>('hg-cell-1-1')!.click();
    fixture.detectChanges();

    expect(q('sd-detail')).not.toBeNull();
    expect(q('sd-see-candidates')).toBeNull();
    expect(q('sd-see-jobs')).toBeNull();
  });

  it('selects a state of the map and opens the jobs of that state only', async () => {
    await create();
    await click('sd-view-map');

    (el().querySelector('app-us-map [data-state="OR"]') as SVGElement).dispatchEvent(new MouseEvent('click', { bubbles: true }));
    fixture.detectChanges();
    expect(text('sd-detail-text')).toBe('OR: 5 on the bench, 4 open openings: surplus of 1.');
    await click('sd-see-jobs');
    expect(navigate).toHaveBeenCalledWith(['/jobs'], { queryParams: { open: '1', state: 'OR' } });
  });

  it('shows a clear reason and the openings, not supply figures, for a suppressed report', async () => {
    await create(of(supplyDemand({ isSuppressed: true, benchCount: null })));

    expect(text('sd-suppressed')).toContain('Fewer than 5 people are free to start within 30 days');
    expect(q('sd-demand-only-table')).not.toBeNull();
    expect(q('heat-grid')).toBeNull();
    expect(q('sd-view-grid')).not.toBeNull();
  });

  it('says so when nothing is on the bench and nothing is open', async () => {
    await create(of(supplyDemand({ cells: [], openOpeningCount: 0, benchCount: 6 })));

    expect(q('sd-empty')).not.toBeNull();
  });

  it('fails on its own with a retry that loads again', async () => {
    const c = await create(throwError(() => new Error('boom')));
    expect(q('sd-error')?.getAttribute('role')).toBe('alert');

    get.mockReturnValue(of(supplyDemand()));
    await click('sd-retry');

    expect(q('sd-error')).toBeNull();
    expect(c.report()).not.toBeNull();
  });

  it('explains supply as people, demand as openings, the <5 rule and the staleness rule', async () => {
    await create();

    const how = el().querySelector('details.demand-how')?.textContent ?? '';
    expect(how).toContain('Supply is people, not candidate records');
    expect(how).toContain('<5');
    expect(how).toContain('last 30 days');
  });
});
