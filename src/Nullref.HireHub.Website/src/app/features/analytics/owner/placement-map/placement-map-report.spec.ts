import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { PlacementMapReportModel } from '../../../../api/models/placement-map-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { provideUsAtlasStub } from '../../../../shared/components/us-map/us-map.testing';
import { CsvExportService } from '../../../../shared/services/csv-export.service';
import { HelpPreferencesService } from '../../../../shared/tours/help-preferences.service';
import { placementFlows, placementMapReport } from '../owner-fixtures';
import { PlacementMapReportComponent } from './placement-map-report';

describe('PlacementMapReportComponent (Chunk 68d)', () => {
  let fixture: ComponentFixture<PlacementMapReportComponent>;
  let get: ReturnType<typeof vi.fn>;
  let download: ReturnType<typeof vi.fn>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const qa = (id: string) => Array.from(el().querySelectorAll(`[data-testid="${id}"]`)) as HTMLElement[];

  function create() {
    TestBed.configureTestingModule({
      imports: [PlacementMapReportComponent],
      providers: [
        provideRouter([]),
        provideUsAtlasStub(),
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsPlacementMapGet: get } },
        { provide: CsvExportService, useValue: { download } },
      ],
    });
    fixture = TestBed.createComponent(PlacementMapReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get = vi.fn((p?: { includeFlows?: boolean }) => of(placementMapReport(p?.includeFlows ? { flows: placementFlows() } : {})));
    download = vi.fn(() => of('file.csv'));
  });

  it('loads itself without flows and shows the sentence, the dots, the legend and the always-present table', () => {
    create();
    expect(get).toHaveBeenCalledTimes(1);
    expect(get).toHaveBeenCalledWith({});
    expect(q('owner-placement-summary')?.textContent).toContain('14 clinicians on assignment at 4 facilities in 3 states');
    expect(el().querySelectorAll('[data-dot]')).toHaveLength(4);
    expect(el().querySelector('[data-dot="f1"]')?.getAttribute('data-shape')).toBe('square');
    expect(el().querySelector('[data-dot="f4"]')?.getAttribute('data-shape')).toBe('ring');
    expect(q('placement-legend')?.textContent).toContain('Hollow ring');
    expect(qa('owner-placement-row')).toHaveLength(5);
    expect(qa('owner-placement-row')[0].textContent).toContain('$11,000');
    expect(qa('owner-placement-gp').map((c) => c.textContent)).toContain('Fewer than 5: GP withheld');
    expect(q('owner-placement-unmapped')?.textContent).toContain('Mobile Clinic Unit');
  });

  it('shows no GP text when the viewer cannot see rates', () => {
    get = vi.fn(() => of(placementMapReport({ canViewRates: false, totalGrossProfitPerWeek: null, facilities: placementMapReport().facilities.map((f) => ({ ...f, grossProfitPerWeek: null })) })));
    create();
    const gp = qa('owner-placement-gp').map((c) => c.textContent);
    expect(gp.every((t) => t === 'Needs the View Rates permission')).toBe(true);
    expect(el().textContent).not.toMatch(/\$\d/);
    expect(el().querySelector('[data-dot="f1"]')?.getAttribute('aria-label')).not.toMatch(/gross profit|\$/i);
  });

  it('exports with the placement-map key', () => {
    const c = create();
    expect(c.exportParams()).toEqual({ Report: 'placement-map' });
    (el().querySelector('app-export-csv-button button') as HTMLButtonElement).click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'placement-map' }, 'placement-map');
  });

  it('asks for the flows only when the box is ticked, draws two arcs and prints the table and the notes', () => {
    create();
    expect(q('owner-placement-flows')).toBeNull();
    (q('owner-placement-flows-toggle') as HTMLInputElement).click();
    fixture.detectChanges();
    expect(get).toHaveBeenCalledTimes(2);
    expect(get).toHaveBeenLastCalledWith({ includeFlows: true });
    expect(el().querySelectorAll('.usmap__arc')).toHaveLength(2);
    expect(qa('owner-placement-flow-row')[0].textContent).toContain('Oregon (OR)');
    expect(qa('owner-placement-flow-row')[0].textContent).toContain('6');
    expect(qa('owner-placement-flow-note').map((n) => n.textContent).join(' ')).toContain('3 smaller flows');
    // unticking hides, ticking again does not ask again
    (q('owner-placement-flows-toggle') as HTMLInputElement).click();
    fixture.detectChanges();
    expect(el().querySelectorAll('.usmap__arc')).toHaveLength(0);
    expect(q('owner-placement-flows')).toBeNull();
    (q('owner-placement-flows-toggle') as HTMLInputElement).click();
    fixture.detectChanges();
    expect(get).toHaveBeenCalledTimes(2);
    expect(el().querySelectorAll('.usmap__arc')).toHaveLength(2);
  });

  it('writes the reason and disables the box when too few clinicians have a home state', () => {
    get = vi.fn((p?: { includeFlows?: boolean }) =>
      of(placementMapReport(p?.includeFlows ? { flows: placementFlows({ available: false, arcs: [], unavailableReason: 'Only 41% of clinicians on assignment have a home state (60% needed).' }) } : {})),
    );
    create();
    (q('owner-placement-flows-toggle') as HTMLInputElement).click();
    fixture.detectChanges();
    expect(q('owner-placement-flows-reason')?.textContent).toContain('Only 41%');
    expect((q('owner-placement-flows-toggle') as HTMLInputElement).disabled).toBe(true);
    expect(q('owner-placement-flows')).toBeNull();
    expect(el().querySelectorAll('.usmap__arc')).toHaveLength(0);
  });

  it('opens the client when a dot with a client is pressed, and does nothing for one without', () => {
    create();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    (el().querySelector('[data-dot="f1"]') as SVGElement).dispatchEvent(new Event('click'));
    expect(navigate).toHaveBeenCalledWith(['/clients', 'c1']);
    fixture.componentInstance.onDot('nope');
    expect(navigate).toHaveBeenCalledTimes(1);
  });

  it('re-sorts the table', () => {
    const c = create();
    c.setSort('open');
    fixture.detectChanges();
    expect(qa('owner-placement-row')[0].textContent).toContain('Summit Boise Clinic');
    c.setSort('nonsense');
    expect(c.sortKey()).toBe('open');
  });

  it('shows an error with a retry, and ignores a slow answer to an earlier request', () => {
    get = vi.fn(() => throwError(() => new Error('x')));
    create();
    expect(q('owner-placement-error')?.textContent).toContain('could not be loaded');
    const first = new Subject<PlacementMapReportModel>();
    const second = new Subject<PlacementMapReportModel>();
    get.mockReturnValueOnce(first).mockReturnValueOnce(second);
    fixture.componentInstance.load();
    fixture.componentInstance.load();
    second.next(placementMapReport({ totalOpenOpenings: 9 }));
    first.next(placementMapReport({ totalOpenOpenings: 1 }));
    expect(fixture.componentInstance.report()?.totalOpenOpenings).toBe(9);
  });
});
