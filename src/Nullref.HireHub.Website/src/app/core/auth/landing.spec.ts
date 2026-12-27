import { StaffLandingPageConstants } from '../../api/models/staff-landing-page-constants';
import { landingRoute } from './landing';

describe('landingRoute', () => {
  it('lands on My Desk by default', () => {
    expect(landingRoute({ landingPage: StaffLandingPageConstants.Desk })).toBe('/desk');
  });

  it('lands on the board when the user chose it', () => {
    expect(landingRoute({ landingPage: StaffLandingPageConstants.Board })).toBe('/board');
  });

  it('falls back to My Desk for a cached user without the setting, or no user', () => {
    expect(landingRoute({})).toBe('/desk');
    expect(landingRoute(null)).toBe('/desk');
    expect(landingRoute(undefined)).toBe('/desk');
  });
});
