import 'dart:async';

import 'package:app_links/app_links.dart';

import '../badge/badge_payload.dart';
import '../models/auth_models.dart';

/// What an incoming universal link, app link or `hirehub://` link asks the app to do.
sealed class DeepLink {
  const DeepLink();
}

/// `https://hirehub.cc/careers/{slug}/my/verify#token=...`: sign the candidate in.
class CandidateVerifyLink extends DeepLink {
  const CandidateVerifyLink({required this.slug, required this.token});
  final String slug;
  final String token;
}

/// `https://hirehub.cc/app/{slug}`: open the candidate sign-in with the agency preselected.
class AgencyPrefillLink extends DeepLink {
  const AgencyPrefillLink({required this.slug});
  final String slug;
}

/// `https://hirehub.cc/app/badge/{code}` or `hirehub://badge/{code}`: a candidate's "My QR". A recruiter signed in opens the badge scan with it.
class BadgeLink extends DeepLink {
  const BadgeLink({required this.code});
  final String code;
}

const _hosts = {'hirehub.cc', 'www.hirehub.cc'};

/// Parses a link, or returns null when it is not one the app handles.
///
/// The verify token travels in the URL fragment (it never reaches a server log); a `token` query
/// parameter is accepted as a fallback.
DeepLink? parseDeepLink(Uri uri) {
  final isWeb = uri.scheme == 'https' || uri.scheme == 'http';
  if (isWeb && !_hosts.contains(uri.host)) return null;
  if (!isWeb && uri.scheme != 'hirehub') return null;

  // For hirehub://careers/x/my/verify the first segment is the "host".
  final segments = [
    if (!isWeb && uri.host.isNotEmpty) uri.host,
    ...uri.pathSegments.where((s) => s.isNotEmpty),
  ];
  final badge = badgeCodeFromUri(uri);
  if (badge != null) return BadgeLink(code: badge);
  if (segments.length >= 2 && segments[0] == 'app') {
    return AgencyPrefillLink(slug: segments[1]);
  }
  if (segments.length >= 4 && segments[0] == 'careers' && segments[2] == 'my' && segments[3] == 'verify') {
    final slug = segments[1];
    final token = _fragmentParam(uri.fragment, 'token') ?? uri.queryParameters['token'];
    if (token == null || token.isEmpty) return AgencyPrefillLink(slug: slug);
    return CandidateVerifyLink(slug: slug, token: token);
  }
  return null;
}

String? _fragmentParam(String fragment, String name) {
  if (fragment.isEmpty) return null;
  try {
    return Uri.splitQueryString(fragment)[name];
  } catch (_) {
    return null;
  }
}

/// Where a notification's `route` (see the server's `NotificationRoutes`) lands in the app.
class NotificationTarget {
  const NotificationTarget({required this.side, required this.location, this.tenantSlug});
  final AppSide side;
  final String location;

  /// The agency the notification belongs to (the push carries `tenantSlug`), when known. A
  /// candidate signed in to several agencies is asked to switch to it first.
  final String? tenantSlug;
}

/// A server route with the push's agency attached (`?tenant=slug`), so the one route string a
/// transport hands over still says which agency the notification is for. Server routes never carry
/// a query themselves.
String routeWithTenant(String route, String? tenantSlug) {
  if (tenantSlug == null || tenantSlug.isEmpty) return route;
  final uri = Uri.parse(route);
  return uri.replace(queryParameters: {...uri.queryParameters, 'tenant': tenantSlug}).toString();
}

/// Maps the server routes onto the app's screens. Recruiter job boards, candidate cards,
/// approvals, scorecards, interviews and conversations open their own screens (M8, M9), and so do
/// the candidate's applications, interview invitations, offers and conversations (M11).
NotificationTarget? mapNotificationRoute(String? route) {
  if (route == null || route.isEmpty) return null;
  final parsed = Uri.parse(route);
  final segments = parsed.pathSegments;
  if (segments.isEmpty) return null;
  final tenant = parsed.queryParameters['tenant']?.toLowerCase();
  switch (segments[0]) {
    case 'recruiter':
      final area = segments.length > 1 ? segments[1] : 'today';
      final id = segments.length > 2 ? segments[2] : null;
      final location = switch (area) {
        'jobs' => id == null ? '/r/pipeline' : '/r/jobs/$id',
        'candidates' => id == null ? '/r/candidates' : '/r/candidates/$id',
        'conversations' => id == null ? '/r/messages' : '/r/messages/$id',
        'approvals' => '/r/approvals',
        'scorecards' => id == null ? '/r/interviews' : '/r/scorecards/$id',
        'interviews' => '/r/interviews',
        _ => '/r/today',
      };
      return NotificationTarget(side: AppSide.staff, location: location, tenantSlug: tenant);
    case 'candidate':
      final area = segments.length > 1 ? segments[1] : 'home';
      // /candidate/interviews/slot-offers/{id} has one more segment than the others.
      final id = area == 'interviews' ? (segments.length > 3 ? segments[3] : null) : (segments.length > 2 ? segments[2] : null);
      final location = switch (area) {
        'applications' => id == null ? '/c/applications' : '/c/applications/$id',
        'interviews' => id == null ? '/c/applications' : '/c/interviews/$id',
        'offers' => id == null ? '/c/applications' : '/c/offers/$id',
        'messages' => id == null ? '/c/messages' : '/c/messages/$id',
        'credentials' => id == null ? '/c/documents' : '/c/documents/$id',
        'availability' => '/c/availability',
        'job-matches' => '/c/job-matches',
        'referrals' => '/c/referrals',
        _ => '/c/home',
      };
      return NotificationTarget(side: AppSide.candidate, location: location, tenantSlug: tenant);
  }
  return null;
}

/// Listens for links in one place (initial link plus the live stream) and hands them on.
class DeepLinkService {
  DeepLinkService({this._appLinks});

  AppLinks? _appLinks;
  StreamSubscription<Uri>? _sub;

  /// Starts listening. Never throws: a platform without link support just gets no links.
  Future<void> start(void Function(Uri uri) onLink) async {
    try {
      final links = _appLinks ??= AppLinks();
      final initial = await links.getInitialLink();
      if (initial != null) onLink(initial);
      _sub = links.uriLinkStream.listen(onLink, onError: (Object _) {});
    } catch (_) {
      // Unsupported platform or plugin failure: deep links are a convenience, never a crash.
    }
  }

  void dispose() => _sub?.cancel();
}
