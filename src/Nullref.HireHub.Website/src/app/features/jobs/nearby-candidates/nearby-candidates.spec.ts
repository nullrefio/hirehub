import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { NearbyCandidateModel } from '../../../api/models/nearby-candidate-model';
import { NearbyCandidatesModel } from '../../../api/models/nearby-candidates-model';
import { NearbyOriginStatusConstants } from '../../../api/models/nearby-origin-status-constants';
import { provideUsAtlasStub } from '../../../shared/components/us-map/us-map.testing';
import { JobService } from '../../../shared/services/job.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { NearbyCandidatesComponent } from './nearby-candidates';
import { NEARBY_RADII, buildNearbyView } from './nearby-candidates-model';

const item = (id: string, over: Partial<NearbyCandidateModel> = {}): NearbyCandidateModel => ({
  candidateId: id,
  name: `Name ${id}`,
  homeCity: 'Gresham',
  homeState: 'OR',
  miles: 12,
  isLocal: true,
  hasLiveApplication: false,
  latitude: 45.5,
  longitude: -122.4,
  ...over,
});

const data = (over: Partial<NearbyCandidatesModel> = {}): NearbyCandidatesModel => ({
  facilityName: 'Riverside',
  facilityLatitude: 45.52,
  facilityLongitude: -122.68,
  originStatus: NearbyOriginStatusConstants.Known,
  withinMiles: 50,
  localRadiusMiles: 50,
  totalWithin: 2,
  noLocationCount: 0,
  items: [item('a'), item('b', { miles: 0, isLocal: true, hasLiveApplication: true, homeCity: null, homeState: null })],
  ...over,
});

describe('buildNearbyView (Chunk 68c)', () => {
  it('words the sentence, rows, rings and focus for a placed facility', () => {
    const v = buildNearbyView(data({ noLocationCount: 12, totalWithin: 30 }), 100);
    expect(v.originMessage).toBeNull();
    expect(v.sentence).toBe('30 candidates live within 50 miles of Riverside.');
    expect(v.noLocation).toBe('12 more have no home location.');
    expect(v.truncated).toBe('Showing the nearest 2.');
    expect(v.rows.map((r) => [r.name, r.area, r.distance, r.isLocal, r.hasLiveApplication])).toEqual([
      ['Name a', 'Gresham, OR', 'about 12 mi', true, false],
      ['Name b', '', 'same ZIP', true, true],
    ]);
    expect(v.rings.map((r) => r.miles)).toEqual([25, 50, 100]);
    expect(v.focus).toEqual({ lat: 45.52, lon: -122.68, miles: 100 });
    expect(v.dots[0]).toMatchObject({ id: 'facility', shape: 'square' });
    expect(v.dots.length).toBe(3);
    expect(v.dots.every((d) => d.ariaLabel && !d.ariaLabel.includes('Name'))).toBe(true);
    expect(v.mapLabel).toBe('Map of where the 2 nearby candidates live');
    expect(v.hasMap).toBe(true);
  });

  it.each([NearbyOriginStatusConstants.NoFacility, NearbyOriginStatusConstants.FacilityZipUnknown])('gives the reason and no map for %s', (status) => {
    const v = buildNearbyView(data({ originStatus: status, facilityLatitude: null, facilityLongitude: null, items: [] }), 50);
    expect(v.originMessage).not.toBeNull();
    expect(v.sentence).toBe('');
    expect(v.hasMap).toBe(false);
    expect(v.dots).toEqual([]);
    expect(v.rings).toEqual([]);
  });

  it('counts candidates by home state for the shading', () => {
    const v = buildNearbyView(data(), 50);
    expect(v.layout.table.map((t) => t.code)).toEqual(['OR']);
  });
});

describe('NearbyCandidatesComponent (Chunk 68c)', () => {
  const nearby = vi.fn();

  function create(facilityId: string | null = 'f1') {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideUsAtlasStub(),
        { provide: JobService, useValue: { nearbyCandidates: nearby } },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    const fixture = TestBed.createComponent(NearbyCandidatesComponent);
    fixture.componentRef.setInput('jobId', 'j1');
    fixture.componentRef.setInput('facilityId', facilityId);
    fixture.detectChanges();
    return fixture;
  }
  const q = (f: { nativeElement: HTMLElement }, id: string) => f.nativeElement.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  beforeEach(() => nearby.mockReset().mockReturnValue(of(data())));

  it('asks for 50 miles first and shows the sentence, a real table and the markers', () => {
    const f = create();
    expect(nearby).toHaveBeenCalledWith('j1', 50);
    expect(q(f, 'nc-sentence')?.textContent).toContain('2 candidates live within 50 miles of Riverside.');
    const table = q(f, 'nc-table') as HTMLTableElement;
    expect(table.querySelector('caption')).not.toBeNull();
    expect(table.querySelectorAll('thead th[scope="col"]').length).toBe(4);
    expect(table.querySelectorAll('tbody tr').length).toBe(2);
    expect(table.querySelector('tbody th a')?.getAttribute('href')).toBe('/candidates/a');
    expect(table.textContent).toContain('about 12 mi');
    expect(table.textContent).toContain('same ZIP');
    expect(table.querySelectorAll('[data-testid="nc-local"]').length).toBe(2);
    expect(table.querySelectorAll('[data-testid="nc-applied"]').length).toBe(1);
    expect(q(f, 'nc-map')).not.toBeNull();
  });

  it('shows "N more have no home location"', () => {
    nearby.mockReturnValue(of(data({ noLocationCount: 3 })));
    expect(q(create(), 'nc-no-location')?.textContent).toBe('3 more have no home location.');
  });

  it('has four radius chips with aria-pressed, and a click reloads with that radius', () => {
    const f = create();
    const chips = Array.from(f.nativeElement.querySelectorAll('.nc__chip')) as HTMLButtonElement[];
    expect(chips.map((c) => c.textContent?.trim())).toEqual(NEARBY_RADII.map((r) => `${r} mi`));
    expect(chips.map((c) => c.getAttribute('aria-pressed'))).toEqual(['false', 'true', 'false', 'false']);
    chips[3].click();
    f.detectChanges();
    expect(nearby).toHaveBeenLastCalledWith('j1', 250);
    expect(f.nativeElement.querySelectorAll('.nc__chip')[3].getAttribute('aria-pressed')).toBe('true');
    chips[3].click();
    expect(nearby).toHaveBeenCalledTimes(2);
  });

  it('links to the candidate list with the facility and radius, and leaves the link out without a facility', () => {
    const f = create('f1');
    const href = q(f, 'nc-see-all')?.getAttribute('href');
    expect(href).toContain('/candidates');
    expect(href).toContain('nearFacilityId=f1');
    expect(href).toContain('withinMiles=50');
  });

  it('leaves the candidate-list link out when the job has no facility id', () => {
    expect(q(create(null), 'nc-see-all')).toBeNull();
  });

  it.each([NearbyOriginStatusConstants.NoFacility, NearbyOriginStatusConstants.FacilityZipUnknown])('shows the reason for %s and no list or map', (status) => {
    nearby.mockReturnValue(of(data({ originStatus: status, facilityLatitude: null, facilityLongitude: null, items: [] })));
    const f = create();
    expect(q(f, 'nc-origin')?.textContent).toBeTruthy();
    expect(q(f, 'nc-table')).toBeNull();
    expect(q(f, 'nc-map')).toBeNull();
  });

  it('hides the whole section quietly when the load fails', () => {
    nearby.mockReturnValue(throwError(() => ({ status: 500 })));
    const f = create();
    expect(q(f, 'nearby-candidates')).toBeNull();
    expect(f.nativeElement.querySelector('[role="alert"]')).toBeNull();
  });

  it('drops a late answer for an older radius (stale-response guard)', () => {
    const first = new Subject<NearbyCandidatesModel>();
    const second = new Subject<NearbyCandidatesModel>();
    nearby.mockReturnValueOnce(first).mockReturnValueOnce(second);
    const f = create();
    f.componentInstance.pick(100);
    second.next(data({ withinMiles: 100, totalWithin: 7 }));
    first.next(data({ withinMiles: 50, totalWithin: 2 }));
    f.detectChanges();
    expect(q(f, 'nc-sentence')?.textContent).toContain('7 candidates live within 100 miles');
    // an old failure must not hide a newer answer either
    first.error({ status: 500 });
    f.detectChanges();
    expect(q(f, 'nearby-candidates')).not.toBeNull();
  });

  it('never uses tax wording', () => {
    const text = create().nativeElement.textContent ?? '';
    expect(text).not.toMatch(/\b(tax|irs|per diem rules?|tax home)\b/i);
  });
});
