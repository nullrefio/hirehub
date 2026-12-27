import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { geoPath } from 'd3-geo';
import { feature } from 'topojson-client';
import type { GeometryCollection, Topology } from 'topojson-specification';
import { US_TILE_GRID } from '../us-state-map/us-state-map-model';
import {
  ALBERS_VIEWPORT,
  DOT_RADIUS_PX,
  US_FIPS_TO_CODE,
  albersProjection,
  arcPath,
  arcWidth,
  dotRadius,
  focusViewBox,
  orderDotsForKeyboard,
  projectPoint,
  ringRadiusPx,
  ringViewBox,
} from './us-map-model';

// the real outline file, as shipped in public/geo (ng test runs from the Website folder)
const topology = JSON.parse(readFileSync(join(process.cwd(), 'public/geo/states-albers-10m.json'), 'utf8')) as Topology;
const states = feature(topology, topology.objects['states'] as GeometryCollection).features;

function contains(code: string, point: [number, number]): boolean {
  const fips = Object.keys(US_FIPS_TO_CODE).find((k) => US_FIPS_TO_CODE[k] === code);
  const f = states.find((s) => s.id === fips)!;
  const [[x0, y0], [x1, y1]] = geoPath().bounds(f);
  return point[0] >= x0 && point[0] <= x1 && point[1] >= y0 && point[1] <= y1;
}

describe('us-map-model', () => {
  it('maps the 51 FIPS ids of the file to exactly the tile-grid codes', () => {
    expect(Object.values(US_FIPS_TO_CODE).sort()).toEqual(US_TILE_GRID.map((t) => t.code).sort());
    expect(Object.keys(US_FIPS_TO_CODE).length).toBe(51);
    expect(US_FIPS_TO_CODE['72']).toBeUndefined();
  });

  it('knows every feature of the shipped file and no other', () => {
    expect(states.length).toBe(51);
    expect(states.every((s) => US_FIPS_TO_CODE[String(s.id)])).toBe(true);
  });

  it('uses the projection the file was cut with: Portland lands in Oregon, Austin in Texas, Honolulu in Hawaii', () => {
    const portland = projectPoint(45.52, -122.68)!;
    const austin = projectPoint(30.27, -97.74)!;
    const honolulu = projectPoint(21.31, -157.86)!;
    expect(contains('OR', portland)).toBe(true);
    expect(contains('TX', austin)).toBe(true);
    expect(contains('HI', honolulu)).toBe(true);
    expect(contains('TX', portland)).toBe(false);
    expect(portland[0]).toBeLessThan(ALBERS_VIEWPORT.width / 3);
    expect(albersProjection()([-122.68, 45.52])).toEqual(portland);
  });

  it('has no place for Puerto Rico or a bad number', () => {
    expect(projectPoint(18.2208, -66.5901)).toBeNull();
    expect(projectPoint(Number.NaN, -100)).toBeNull();
  });

  it('draws a ring that grows with the miles and is zero where there is no place', () => {
    const small = ringRadiusPx(45.52, -122.68, 25);
    const big = ringRadiusPx(45.52, -122.68, 100);
    expect(small).toBeGreaterThan(0);
    expect(big).toBeGreaterThan(small * 3.5);
    expect(ringRadiusPx(18.2208, -66.5901, 50)).toBe(0);
  });

  describe('focusViewBox', () => {
    it('is the whole viewport without points', () => {
      expect(focusViewBox([], 20)).toBe('0 0 975 610');
    });

    it('is never smaller than 120 px each way and stays inside the viewport', () => {
      expect(focusViewBox([[500, 300]], 10)).toBe('440 240 120 120');
      expect(focusViewBox([[5, 5]], 10)).toBe('0 0 120 120');
      expect(focusViewBox([[970, 605]], 10)).toBe('855 490 120 120');
    });

    it('wraps points with the padding', () => {
      expect(focusViewBox([[100, 100], [300, 250]], 20)).toBe('80 80 240 190');
    });

    it('zooms to a circle of miles around a point', () => {
      const [x, y, w, h] = ringViewBox(45.52, -122.68, 60).split(' ').map(Number);
      const p = projectPoint(45.52, -122.68)!;
      expect(p[0]).toBeGreaterThan(x);
      expect(p[0]).toBeLessThan(x + w);
      expect(p[1]).toBeGreaterThan(y);
      expect(p[1]).toBeLessThan(y + h);
      expect(w).toBeLessThan(ALBERS_VIEWPORT.width);
      expect(ringViewBox(18.2208, -66.5901, 60)).toBe('0 0 975 610');
    });
  });

  describe('dots', () => {
    it('sizes in five area-proportional steps', () => {
      expect(dotRadius(100, 100)).toBe('xl');
      expect(dotRadius(81, 100)).toBe('xl');
      expect(dotRadius(80, 100)).toBe('l');
      expect(dotRadius(61, 100)).toBe('l');
      expect(dotRadius(60, 100)).toBe('m');
      expect(dotRadius(41, 100)).toBe('m');
      expect(dotRadius(40, 100)).toBe('s');
      expect(dotRadius(21, 100)).toBe('s');
      expect(dotRadius(20, 100)).toBe('xs');
      expect(dotRadius(1, 100)).toBe('xs');
      expect(dotRadius(0, 100)).toBe('xs');
      expect(dotRadius(5, 0)).toBe('xs');
      const px = Object.values(DOT_RADIUS_PX);
      expect([...px].sort((a, b) => a - b)).toEqual(px);
      // area (radius squared) rises in roughly equal steps, the first step being a fifth of the last
      const area = px.map((r) => r * r);
      expect(area[0] / area[4]).toBeCloseTo(0.2, 1);
      expect(area[2] / area[4]).toBeCloseTo(0.6, 1);
    });

    it('orders west to east, then north to south, and puts unplaceable dots last', () => {
      const dots = [
        { id: 'austin', lat: 30.27, lon: -97.74 },
        { id: 'pr', lat: 18.22, lon: -66.59 },
        { id: 'portland', lat: 45.52, lon: -122.68 },
        { id: 'seattle', lat: 47.6, lon: -122.33 },
        { id: 'boise', lat: 43.6, lon: -116.2 },
      ];
      expect(orderDotsForKeyboard(dots).map((d) => d.id)).toEqual(['portland', 'seattle', 'boise', 'austin', 'pr']);
    });
  });

  it('bows an arc to one side and widens it with the count', () => {
    expect(arcPath([0, 0], [100, 0])).toBe('M0,0Q50,20 100,0');
    expect(arcWidth(1, 100)).toBeLessThan(arcWidth(25, 100));
    expect(arcWidth(100, 100)).toBe(7);
    expect(arcWidth(0, 100)).toBe(1.5);
  });
});
