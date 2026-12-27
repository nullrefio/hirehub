/**
 * Chunk 68b: the pure model behind the outline US map (`app-us-map`): the FIPS table of the us-atlas file, the Albers projection the file was cut with, point projection for dots and rings, the zoomed
 * view box of the job dialog, dot sizes and the keyboard order of dots. No Angular, no DOM.
 *
 * The outline data is `us-atlas@3.0.1` `states-albers-10m.json` (pre-projected to a 975 x 610 viewport, 51 features: 50 states and DC, FIPS ids, Census cartographic boundaries). Puerto Rico and the other
 * territories are not in the file; a place there cannot be drawn and is listed as text ("Not on the map").
 */
import { geoAlbersUsa } from 'd3-geo';

/** The 51 FIPS ids of the file ('01' to '56', no '72') and their postal codes. */
export const US_FIPS_TO_CODE: Readonly<Record<string, string>> = {
  '01': 'AL', '02': 'AK', '04': 'AZ', '05': 'AR', '06': 'CA', '08': 'CO', '09': 'CT', '10': 'DE', '11': 'DC', '12': 'FL',
  '13': 'GA', '15': 'HI', '16': 'ID', '17': 'IL', '18': 'IN', '19': 'IA', '20': 'KS', '21': 'KY', '22': 'LA', '23': 'ME',
  '24': 'MD', '25': 'MA', '26': 'MI', '27': 'MN', '28': 'MS', '29': 'MO', '30': 'MT', '31': 'NE', '32': 'NV', '33': 'NH',
  '34': 'NJ', '35': 'NM', '36': 'NY', '37': 'NC', '38': 'ND', '39': 'OH', '40': 'OK', '41': 'OR', '42': 'PA', '44': 'RI',
  '45': 'SC', '46': 'SD', '47': 'TN', '48': 'TX', '49': 'UT', '50': 'VT', '51': 'VA', '53': 'WA', '54': 'WV', '55': 'WI',
  '56': 'WY',
};

/** The viewport the file's geometry is already projected into. */
export const ALBERS_VIEWPORT = { width: 975, height: 610 } as const;

/** The smallest projected state area (square pixels) that still gets its code and mark written on it; smaller states are named in the focus line and the table only. */
export const MIN_LABEL_AREA_PX = 900;

/** The projection the file was cut with (so points land on the right place). */
export function albersProjection() {
  return geoAlbersUsa().scale(1300).translate([ALBERS_VIEWPORT.width / 2, ALBERS_VIEWPORT.height / 2]);
}

let projection: ReturnType<typeof albersProjection> | null = null;

/** Latitude and longitude as a point in the 975 x 610 viewport, or null where the projection has no place for it (Puerto Rico, the sea). */
export function projectPoint(lat: number, lon: number): [number, number] | null {
  if (!Number.isFinite(lat) || !Number.isFinite(lon)) return null;
  projection ??= albersProjection();
  return projection([lon, lat]) ?? null;
}

/** Pixels in the viewport that `miles` span north of a point (one degree of latitude is about 69 miles); 0 when the point cannot be projected. */
export function ringRadiusPx(lat: number, lon: number, miles: number): number {
  const a = projectPoint(lat, lon);
  const b = projectPoint(lat + miles / 69.0, lon);
  if (!a || !b) return 0;
  return Math.hypot(b[0] - a[0], b[1] - a[1]);
}

/** A view box ("x y w h") around projected points with padding, never smaller than 120 px each way and kept inside the viewport. No points: the whole viewport. */
export function focusViewBox(points: readonly (readonly [number, number])[], paddingPx: number): string {
  const whole = `0 0 ${ALBERS_VIEWPORT.width} ${ALBERS_VIEWPORT.height}`;
  if (points.length === 0) return whole;
  const xs = points.map((p) => p[0]);
  const ys = points.map((p) => p[1]);
  const w = Math.min(ALBERS_VIEWPORT.width, Math.max(120, Math.max(...xs) - Math.min(...xs) + 2 * paddingPx));
  const h = Math.min(ALBERS_VIEWPORT.height, Math.max(120, Math.max(...ys) - Math.min(...ys) + 2 * paddingPx));
  const cx = (Math.max(...xs) + Math.min(...xs)) / 2;
  const cy = (Math.max(...ys) + Math.min(...ys)) / 2;
  const x = Math.min(ALBERS_VIEWPORT.width - w, Math.max(0, cx - w / 2));
  const y = Math.min(ALBERS_VIEWPORT.height - h, Math.max(0, cy - h / 2));
  return `${round(x)} ${round(y)} ${round(w)} ${round(h)}`;
}

/** The view box of a "within N miles of here" circle (the job dialog's zoomed map); the whole viewport when the point cannot be projected. */
export function ringViewBox(lat: number, lon: number, miles: number, paddingPx = 24): string {
  const c = projectPoint(lat, lon);
  if (!c) return focusViewBox([], 0);
  const r = ringRadiusPx(lat, lon, miles);
  return focusViewBox([[c[0] - r, c[1] - r], [c[0] + r, c[1] + r]], paddingPx);
}

function round(n: number): number {
  return Math.round(n * 10) / 10;
}

export type UsMapDotSize = 'xs' | 's' | 'm' | 'l' | 'xl';
export type UsMapDotShape = 'circle' | 'triangle' | 'square' | 'ring';

/** One mark on the map at a latitude and longitude (a facility, a candidate cluster). Size and shape carry the meaning, never colour alone. */
export interface UsMapDot {
  id: string;
  lat: number;
  lon: number;
  radius: UsMapDotSize;
  shape: UsMapDotShape;
  /** A short text beside the dot (a count); may be empty. */
  mark: string;
  ariaLabel: string;
  actionable: boolean;
}

/** A dashed "within N miles" circle around a point. */
export interface UsMapRing {
  lat: number;
  lon: number;
  miles: number;
  label: string;
}

/** A flow between two states (state codes), drawn between the state centres with a width by count. */
export interface UsMapArc {
  from: string;
  to: string;
  count: number;
  ariaLabel: string;
}

/** Dot radius in viewport pixels for each size step (area-proportional: radius grows with the square root of the step). */
export const DOT_RADIUS_PX: Readonly<Record<UsMapDotSize, number>> = { xs: 5.8, s: 8.2, m: 10.1, l: 11.6, xl: 13 };

const DOT_STEPS: readonly UsMapDotSize[] = ['xs', 's', 'm', 'l', 'xl'];

/** Five area-proportional steps: a count of the maximum is 'xl', a fifth of it 'xs'; zero, negative or an empty maximum is 'xs'. */
export function dotRadius(count: number, max: number): UsMapDotSize {
  if (!(count > 0) || !(max > 0)) return 'xs';
  const step = Math.min(5, Math.max(1, Math.ceil((count / max) * 5)));
  return DOT_STEPS[step - 1];
}

/** West to east, then north to south (by projected position; dots that cannot be projected go last, in the order given). */
export function orderDotsForKeyboard<T extends { id: string; lat: number; lon: number }>(dots: readonly T[]): T[] {
  const placed = dots.map((d, i) => ({ d, i, p: projectPoint(d.lat, d.lon) }));
  return placed
    .sort((a, b) => {
      if (!a.p || !b.p) return a.p ? -1 : b.p ? 1 : a.i - b.i;
      return a.p[0] - b.p[0] || a.p[1] - b.p[1] || a.i - b.i;
    })
    .map((x) => x.d);
}

/** A quadratic curve between two points, bowed to one side by a fraction of its length. */
export function arcPath(from: readonly [number, number], to: readonly [number, number], bow = 0.2): string {
  const mx = (from[0] + to[0]) / 2;
  const my = (from[1] + to[1]) / 2;
  const dx = to[0] - from[0];
  const dy = to[1] - from[1];
  const cx = mx - dy * bow;
  const cy = my + dx * bow;
  return `M${round(from[0])},${round(from[1])}Q${round(cx)},${round(cy)} ${round(to[0])},${round(to[1])}`;
}

/** Stroke width in pixels for an arc: 1.5 for the smallest, up to 7 for the largest. */
export function arcWidth(count: number, max: number): number {
  if (!(count > 0) || !(max > 0)) return 1.5;
  return Math.round((1.5 + 5.5 * Math.sqrt(Math.min(1, count / max))) * 10) / 10;
}

/** A small triangle path centred on a point (for the triangle dot). */
export function trianglePath(x: number, y: number, r: number): string {
  return `M${round(x)},${round(y - r)}L${round(x + r * 0.95)},${round(y + r * 0.7)}L${round(x - r * 0.95)},${round(y + r * 0.7)}Z`;
}
