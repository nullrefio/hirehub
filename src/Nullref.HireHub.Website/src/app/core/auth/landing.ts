import { StaffLandingPageConstants } from '../../api/models/staff-landing-page-constants';
import { CurrentUser } from './auth.models';

/**
 * Where a staff sign-in lands (Chunk 55a): My Desk by default, the board when the user chose it as their start page (Edit profile). A user cached by an older build, or one that
 * is not loaded yet, has no setting and gets the desk. The board stays one click away in the sidebar either way.
 */
export function landingRoute(user: Pick<CurrentUser, 'landingPage'> | null | undefined): string {
  return user?.landingPage === StaffLandingPageConstants.Board ? '/board' : '/desk';
}
