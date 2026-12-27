import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { Topology } from 'topojson-specification';
import { US_ATLAS_URL, UsAtlasService, UsAtlasShapes, toShapes } from './us-atlas.service';

/** Oregon ('41') and Washington ('53') as two squares sharing an edge, plus a feature with an id the map does not know ('72'). */
const topology = (): Topology => ({
  type: 'Topology',
  arcs: [
    [[100, 0], [0, 0], [0, 100], [100, 100]], // 0: the outer sides of OR
    [[100, 100], [100, 0]], // 1: the edge OR and WA share
    [[100, 0], [200, 0], [200, 100], [100, 100]], // 2: the outer sides of WA
    [[300, 0], [310, 0], [310, 10], [300, 10], [300, 0]], // 3: PR
  ],
  objects: {
    states: {
      type: 'GeometryCollection',
      geometries: [
        { type: 'Polygon', id: '41', arcs: [[0, 1]] },
        { type: 'Polygon', id: '53', arcs: [[2, 1]] },
        { type: 'Polygon', id: '72', arcs: [[3]] },
      ],
    },
  },
});

describe('UsAtlasService', () => {
  let http: HttpTestingController;
  let service: UsAtlasService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(UsAtlasService);
  });

  afterEach(() => http.verify());

  it('fetches the static asset from the site root, not the API, and turns it into paths', () => {
    let shapes: UsAtlasShapes | undefined;
    service.states().subscribe((s) => (shapes = s));

    const req = http.expectOne(US_ATLAS_URL);
    expect(req.request.url).toBe('/geo/states-albers-10m.json');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush(topology());

    expect(shapes!.states.map((s) => s.code)).toEqual(['OR', 'WA']);
    const or = shapes!.states[0];
    expect(or.path).toMatch(/^M/);
    expect(or.area).toBe(10000);
    expect(or.centroid).toEqual([50, 50]);
    expect(shapes!.borders).toMatch(/^M/);
  });

  it('shares one download between every map on the page', () => {
    const seen: number[] = [];
    service.states().subscribe(() => seen.push(1));
    service.states().subscribe(() => seen.push(2));
    http.expectOne(US_ATLAS_URL).flush(topology());
    service.states().subscribe(() => seen.push(3));

    expect(seen).toEqual([1, 2, 3]);
    http.expectNone(US_ATLAS_URL);
  });

  it('passes a failed download on, and tries again for the next subscriber', () => {
    let failed = false;
    service.states().subscribe({ error: () => (failed = true) });
    http.expectOne(US_ATLAS_URL).flush('nope', { status: 404, statusText: 'Not Found' });
    expect(failed).toBe(true);

    let shapes: UsAtlasShapes | undefined;
    service.states().subscribe((s) => (shapes = s));
    http.expectOne(US_ATLAS_URL).flush(topology());
    expect(shapes!.states.length).toBe(2);
  });

  it('draws only the shared edges as borders', () => {
    const shapes = toShapes(topology());
    expect(shapes.borders).toMatch(/^M100,(100L100,0|0L100,100)$/);
  });
});
