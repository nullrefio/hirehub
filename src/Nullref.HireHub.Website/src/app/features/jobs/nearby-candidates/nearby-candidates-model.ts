import { NearbyCandidatesModel } from '../../../api/models/nearby-candidates-model';
import { NearbyOriginStatusConstants } from '../../../api/models/nearby-origin-status-constants';
import { UsMapDot, UsMapRing } from '../../../shared/components/us-map/us-map-model';
import { UsMapLayout, buildCountMap } from '../../../shared/components/us-state-map/us-state-map-model';
import { distanceText, homeAreaText, nearbyOriginMessage, noLocationText, nearbySentence } from '../../../shared/utils/home-distance';

/** The radius chips, in miles; the server accepts only these four. */
export const NEARBY_RADII: readonly number[] = [25, 50, 100, 250];
export const NEARBY_DEFAULT_RADIUS = 50;

export interface NearbyRow {
  candidateId: string;
  name: string;
  area: string;
  distance: string;
  isLocal: boolean;
  hasLiveApplication: boolean;
}

export interface NearbyView {
  /** Why there is nothing to measure from, or null when the facility is placed. */
  originMessage: string | null;
  sentence: string;
  noLocation: string;
  /** "Showing the nearest 25" when the list is shorter than the number within. */
  truncated: string;
  rows: NearbyRow[];
  mapLabel: string;
  /** The tile layout behind the outline map: candidates counted by home state. */
  layout: UsMapLayout;
  dots: UsMapDot[];
  rings: UsMapRing[];
  focus: { lat: number; lon: number; miles: number } | null;
  hasMap: boolean;
}

/** Everything the "Nearby candidates" section shows, from one server answer. Pure. Only the ZIP centre of each candidate is on the wire; the map draws those centres, never an address. */
export function buildNearbyView(data: NearbyCandidatesModel, selectedRadius: number): NearbyView {
  const originMessage = data.originStatus === NearbyOriginStatusConstants.Known ? null : nearbyOriginMessage(data.originStatus, data.facilityName);
  const rows: NearbyRow[] = data.items.map((i) => ({
    candidateId: i.candidateId,
    name: i.name,
    area: homeAreaText(i.homeCity, i.homeState),
    distance: distanceText(i.miles),
    isLocal: i.isLocal,
    hasLiveApplication: i.hasLiveApplication,
  }));
  const hasFacilityPoint = data.facilityLatitude != null && data.facilityLongitude != null;
  const known = originMessage === null && hasFacilityPoint;
  const lat = data.facilityLatitude ?? 0;
  const lon = data.facilityLongitude ?? 0;

  const byState: Record<string, number> = {};
  for (const i of data.items) if (i.homeState) byState[i.homeState.toUpperCase()] = (byState[i.homeState.toUpperCase()] ?? 0) + 1;

  const dots: UsMapDot[] = [];
  if (known) {
    dots.push({ id: 'facility', lat, lon, radius: 'm', shape: 'square', mark: '', ariaLabel: `${data.facilityName ?? 'The job\'s facility'}`, actionable: false });
    data.items.forEach((i, n) =>
      dots.push({ id: `c${n}`, lat: i.latitude, lon: i.longitude, radius: 'xs', shape: 'circle', mark: '', ariaLabel: `A nearby candidate, ${distanceText(i.miles)} away`, actionable: false }),
    );
  }
  const rings: UsMapRing[] = known ? NEARBY_RADII.filter((r) => r <= selectedRadius).map((miles) => ({ lat, lon, miles, label: `${miles} mi` })) : [];

  return {
    originMessage,
    sentence: originMessage ? '' : nearbySentence(data.totalWithin, data.withinMiles, data.facilityName),
    noLocation: noLocationText(data.noLocationCount),
    truncated: data.totalWithin > rows.length ? `Showing the nearest ${rows.length}.` : '',
    rows,
    mapLabel: `Map of where the ${rows.length} nearby ${rows.length === 1 ? 'candidate lives' : 'candidates live'}`,
    layout: buildCountMap(byState, { unit: ['nearby candidate', 'nearby candidates'] }),
    dots,
    rings,
    focus: known ? { lat, lon, miles: selectedRadius } : null,
    hasMap: known && rows.length > 0,
  };
}
