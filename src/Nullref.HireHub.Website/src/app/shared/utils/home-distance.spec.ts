import { NearbyOriginStatusConstants } from '../../api/models/nearby-origin-status-constants';
import { TicketDistanceModel } from '../../api/models/ticket-distance-model';
import { TicketDistanceStatusConstants } from '../../api/models/ticket-distance-status-constants';
import { CHANGELOG_ENTRIES } from '../../features/marketing/changelog/changelog.config';
import { FILTER_FIELD_LABELS, describeWithinMiles, filterValueHint, withinMilesValueError } from './within-miles-filter';
import { isWellFormedZip, localChipText, localChipTitle, nearSearchErrorMessage, nearbyOriginMessage, nearbySentence, noLocationText } from './home-distance';

const known = (over: Partial<TicketDistanceModel> = {}): TicketDistanceModel => ({ status: TicketDistanceStatusConstants.Known, miles: 34, isLocal: true, localRadiusMiles: 50, ...over });

describe('Local chip wording (Chunk 68c)', () => {
  it('uses the exact wording with whole miles', () => {
    expect(localChipText(known())).toBe("Local (34 mi): check your agency's stipend policy");
    expect(localChipText(known({ miles: 33.6 }))).toBe("Local (34 mi): check your agency's stipend policy");
  });

  it('says same ZIP for zero miles', () => {
    expect(localChipText(known({ miles: 0 }))).toBe("Local (same ZIP): check your agency's stipend policy");
  });

  it('shows only when the server says isLocal is true', () => {
    expect(localChipText(known({ isLocal: false }))).toBeNull();
    expect(localChipText(known({ isLocal: null }))).toBeNull();
    expect(localChipText(known({ isLocal: undefined }))).toBeNull();
    expect(localChipText(known({ miles: null }))).toBeNull();
    expect(localChipText(null)).toBeNull();
  });

  it('explains the radius in the tooltip and leaves the meaning to the agency', () => {
    expect(localChipTitle(known())).toBe("Within your company's local radius of 50 miles (ZIP centre to ZIP centre). Your agency's policy decides what this means for stipends.");
    expect(localChipTitle(known({ localRadiusMiles: null }))).toContain("local radius (ZIP centre");
  });
});

describe('nearby wording (Chunk 68c)', () => {
  it('writes the summary sentence and the no-location line', () => {
    expect(nearbySentence(9, 50, 'Riverside')).toBe('9 candidates live within 50 miles of Riverside.');
    expect(nearbySentence(1, 25, 'Riverside')).toBe('1 candidate lives within 25 miles of Riverside.');
    expect(nearbySentence(0, 25, null)).toBe('0 candidates live within 25 miles of this job.');
    expect(noLocationText(12)).toBe('12 more have no home location.');
    expect(noLocationText(1)).toBe('1 more has no home location.');
    expect(noLocationText(0)).toBe('');
  });

  it('words the origin problems and says nothing when the origin is known', () => {
    expect(nearbyOriginMessage(NearbyOriginStatusConstants.Known)).toBeNull();
    expect(nearbyOriginMessage(NearbyOriginStatusConstants.NoFacility)).toContain('no facility');
    expect(nearbyOriginMessage(NearbyOriginStatusConstants.FacilityZipUnknown, 'Riverside')).toContain('Riverside has no ZIP');
    expect(nearbyOriginMessage(NearbyOriginStatusConstants.FacilityZipUnknown)).toContain('Add its ZIP on the client page');
  });
});

describe('radius search errors (Chunk 68c)', () => {
  it.each([
    ['facility_not_found', 'no longer exists'],
    ['facility_zip_unknown', 'no ZIP we can place'],
    ['zip_not_recognised', 'not one we can place'],
  ])('words %s', (code, text) => expect(nearSearchErrorMessage({ error: { code } })).toContain(text));

  it('leaves anything else to the generic failure', () => {
    expect(nearSearchErrorMessage({ error: { code: 'other' } })).toBeNull();
    expect(nearSearchErrorMessage({ status: 500 })).toBeNull();
    expect(nearSearchErrorMessage(null)).toBeNull();
  });

  it('accepts ZIP and ZIP+4 only', () => {
    for (const z of ['97201', '97201-1234', '972011234', ' 97201 ']) expect(isWellFormedZip(z)).toBe(true);
    for (const z of ['9720', '972011', 'abcde', '']) expect(isWellFormedZip(z)).toBe(false);
  });
});

describe('words kept out of the geography UI (Chunk 68c)', () => {
  // The Local flag must never read as tax advice: it points at the agency's own stipend policy and says nothing more.
  const FORBIDDEN = /\b(tax|taxes|taxable|irs|per diem rules?|tax home)\b/i;

  it('has none in any new string produced by the helpers, the filter labels or the changelog entry', () => {
    const strings = [
      localChipText(known()),
      localChipText(known({ miles: 0 })),
      localChipTitle(known()),
      localChipTitle(null),
      nearbySentence(3, 50, 'A facility'),
      noLocationText(4),
      nearbyOriginMessage(NearbyOriginStatusConstants.NoFacility),
      nearbyOriginMessage(NearbyOriginStatusConstants.FacilityZipUnknown, 'A facility'),
      nearSearchErrorMessage({ error: { code: 'facility_not_found' } }),
      nearSearchErrorMessage({ error: { code: 'facility_zip_unknown' } }),
      nearSearchErrorMessage({ error: { code: 'zip_not_recognised' } }),
      withinMilesValueError('x'),
      filterValueHint('WithinMilesOf'),
      describeWithinMiles('LessThanOrEqual', '50'),
      describeWithinMiles('GreaterThan', '50@97201'),
      ...Object.values(FILTER_FIELD_LABELS),
      ...CHANGELOG_ENTRIES.filter((e) => e.title.startsWith('Radius search')).flatMap((e) => [e.title, e.body]),
    ];
    expect(strings.filter((s): s is string => !!s).length).toBeGreaterThan(15);
    for (const s of strings) if (s) expect(s).not.toMatch(FORBIDDEN);
  });

  it('would catch a forbidden word', () => {
    expect('Local: check your tax home').toMatch(FORBIDDEN);
    expect('see the IRS rules').toMatch(FORBIDDEN);
    expect('per diem rules apply').toMatch(FORBIDDEN);
  });
});
