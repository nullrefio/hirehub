import { TicketDistanceModel } from '../../api/models/ticket-distance-model';
import { TicketDistanceStatusConstants } from '../../api/models/ticket-distance-status-constants';
import { NearbyOriginStatusConstants } from '../../api/models/nearby-origin-status-constants';

/** Chunk 68a: "about 34 mi" (a straight line between ZIP centres, never a driving distance), or "same ZIP" for 0. Mirrors the server's GeoPoints.DistanceText. */
export function distanceText(miles: number): string {
  return miles <= 0 ? 'same ZIP' : `about ${Math.round(miles)} mi`;
}

/** "Gresham, OR", "Gresham" or "OR"; empty when neither is recorded. */
export function homeAreaText(city?: string | null, state?: string | null): string {
  return [city?.trim(), state?.trim()].filter((p) => !!p).join(', ');
}

/** The ticket header line for GET tickets/{id}/distance. Words, not colour; the server's statuses each have their own wording. */
export function ticketDistanceLine(d: TicketDistanceModel): string {
  const area = homeAreaText(d.homeCity, d.homeState);
  switch (d.status) {
    case TicketDistanceStatusConstants.Known: {
      if (d.miles === null || d.miles === undefined) return '';
      const away = d.miles <= 0 ? 'same ZIP as' : `${distanceText(d.miles)} from`;
      const where = d.facilityName ? `${away} ${d.facilityName}` : `${away} the facility`;
      return area ? `Lives in ${area} · ${where}` : `Lives ${where}`;
    }
    case TicketDistanceStatusConstants.NoCandidateZip:
      return 'No home ZIP on file';
    case TicketDistanceStatusConstants.CandidateZipUnknown:
      return "Home ZIP not found: distance unknown";
    case TicketDistanceStatusConstants.NoFacility:
      return 'Job has no facility';
    case TicketDistanceStatusConstants.FacilityZipUnknown:
      return d.facilityName ? `No map point for the ZIP of ${d.facilityName}: distance unknown` : 'No map point for the facility ZIP: distance unknown';
    default:
      return '';
  }
}

/** Chunk 68c: the Local flag's wording, exactly as the plan fixes it. It points at the agency's own policy and says nothing more. */
export function localChipText(d: TicketDistanceModel | null | undefined): string | null {
  if (!d || d.isLocal !== true || d.miles === null || d.miles === undefined) return null;
  const how = d.miles <= 0 ? 'same ZIP' : `${Math.round(d.miles)} mi`;
  return `Local (${how}): check your agency's stipend policy`;
}

/** The chip's tooltip: which radius counted, and that the agency's policy decides what Local means. */
export function localChipTitle(d: TicketDistanceModel | null | undefined): string {
  const radius = d?.localRadiusMiles;
  const within = radius ? `Within your company's local radius of ${radius} miles` : "Within your company's local radius";
  return `${within} (ZIP centre to ZIP centre). Your agency's policy decides what this means for stipends.`;
}

/** The server's NearbyOriginStatusConstants, in words, for the job's "Nearby candidates" section. Null when the origin is known. */
export function nearbyOriginMessage(status: NearbyOriginStatusConstants, facilityName?: string | null): string | null {
  switch (status) {
    case NearbyOriginStatusConstants.NoFacility:
      return 'This job has no facility, so there is nothing to measure from.';
    case NearbyOriginStatusConstants.FacilityZipUnknown:
      return facilityName
        ? `${facilityName} has no ZIP we can place on the map, so there is nothing to measure from. Add its ZIP on the client page.`
        : 'The facility has no ZIP we can place on the map, so there is nothing to measure from. Add its ZIP on the client page.';
    default:
      return null;
  }
}

/** "9 candidates live within 50 miles of Riverside Medical." */
export function nearbySentence(total: number, withinMiles: number, facilityName: string | null | undefined): string {
  const count = total === 1 ? '1 candidate lives' : `${total} candidates live`;
  return `${count} within ${withinMiles} miles of ${facilityName ?? 'this job'}.`;
}

/** "12 more have no home location." (candidates the search cannot place); empty for none. */
export function noLocationText(count: number): string {
  if (count <= 0) return '';
  return count === 1 ? '1 more has no home location.' : `${count} more have no home location.`;
}

/** Chunk 68c: the candidate list's radius search failed in a way the person can fix: 404 facility_not_found, 422 facility_zip_unknown / zip_not_recognised. Null for anything else (the generic load error shows). */
export function nearSearchErrorMessage(err: unknown): string | null {
  const e = err as { error?: { code?: string } } | null | undefined;
  switch (e?.error?.code) {
    case 'facility_not_found':
      return 'That facility no longer exists. Pick another one.';
    case 'facility_zip_unknown':
      return 'That facility has no ZIP we can place on the map, so there is nothing to measure from. Add its ZIP on the client page, or search from a ZIP instead.';
    case 'zip_not_recognised':
      return 'That ZIP is not one we can place on the map. Check it, or search from a facility instead.';
    default:
      return null;
  }
}

/** A ZIP as the server accepts it for `NearZip`: 5 digits, or ZIP+4 with or without the dash. */
export function isWellFormedZip(zip: string): boolean {
  return /^\d{5}(-?\d{4})?$/.test(zip.trim());
}
