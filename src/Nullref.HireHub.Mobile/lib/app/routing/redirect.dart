import '../config.dart';
import '../../core/models/auth_models.dart';
import '../../core/session/session_service.dart';
import 'routes.dart';

/// Where someone with this session state starts: their shell, else the sign-in of the remembered
/// side, else the welcome screen.
String entryLocation(SessionService s, {bool demo = AppConfigDefaults.demoLogin}) {
  switch (s.activeSide) {
    case AppSide.staff:
      return Routes.today;
    case AppSide.candidate:
      return Routes.home;
    case null:
      switch (s.rememberedSide) {
        case AppSide.staff:
          return demo ? Routes.demoStaff : Routes.staffSignIn;
        case AppSide.candidate:
          return demo ? Routes.demoCandidateAgency : Routes.candidateAgency;
        case null:
          return Routes.welcome;
      }
  }
}

bool _isUnder(String path, String prefix) => path == prefix || path.startsWith('$prefix/');

/// The "two apps in one" guard (MOBILE-APP-PLAN.md 4.3). Returns null to stay, else the new
/// location. Pure, so it is unit tested without a widget tree.
///
/// With [demo] the typed sign-in entries (staff sign-in, agency search) are replaced by the demo
/// lists; with it off the demo routes lead back to the real screens.
String? appRedirect(SessionService s, Uri location, {bool demo = AppConfigDefaults.demoLogin}) {
  final path = location.path;
  if (!s.initialized) return path == Routes.splash ? null : Routes.splash;
  if (path == Routes.splash || path == '/' || path.isEmpty) return entryLocation(s, demo: demo);

  final entry = _entryFor(location, demo);
  if (entry != null) return entry;

  // /r/* is the recruiter shell and /c/* the candidate shell; anything for the other side (or
  // without a session) goes to the active side's start.
  if (_isUnder(path, Routes.recruiterPrefix)) {
    return s.activeSide == AppSide.staff ? null : entryLocation(s, demo: demo);
  }
  if (_isUnder(path, Routes.candidatePrefix)) {
    return s.activeSide == AppSide.candidate ? null : entryLocation(s, demo: demo);
  }
  if (path == Routes.notifications || path == Routes.notificationPreferences) {
    return s.isSignedIn ? null : entryLocation(s, demo: demo);
  }

  // Sign-in screens: someone already signed in on that side has nothing to do there. The verify
  // deep link is always allowed (it signs a candidate in even from the recruiter side).
  if ((path == Routes.staffSignIn || path == Routes.demoStaff) && s.hasStaff && s.activeSide == AppSide.staff) return Routes.today;
  // "Add another agency" (add=1) is the one sign-in a signed-in candidate may open.
  if (_isUnder(path, '/auth/candidate') &&
      !_isUnder(path, Routes.candidateVerifyBase) &&
      location.queryParameters['add'] != '1' &&
      s.hasCandidate &&
      s.activeSide == AppSide.candidate) {
    return Routes.home;
  }
  return null;
}

/// Swaps the real sign-in entries and the demo ones depending on the flag (query kept, so
/// `add=1` survives). Null when [location] is not one of them or already the right one.
String? _entryFor(Uri location, bool demo) {
  final path = location.path;
  final query = location.queryParameters;
  String build(String to) => Uri(path: to, queryParameters: query.isEmpty ? null : query).toString();
  if (demo) {
    if (path == Routes.staffSignIn) return build(Routes.demoStaff);
    if (path == Routes.candidateAgency) return build(Routes.demoCandidateAgency);
    return null;
  }
  if (path == Routes.demoStaff) return build(Routes.staffSignIn);
  if (path == Routes.demoCandidateAgency || path == Routes.demoCandidateAccounts) return build(Routes.candidateAgency);
  return null;
}
