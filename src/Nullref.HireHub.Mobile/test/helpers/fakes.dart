import 'dart:convert';

import 'package:hirehub_mobile/app/app.dart';
import 'package:hirehub_mobile/app/theme/app_typography.dart';
import 'package:hirehub_mobile/core/api/api_client.dart';
import 'package:hirehub_mobile/core/badge/badge_scanner.dart';
import 'package:hirehub_mobile/core/documents/document_capture.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import 'package:hirehub_mobile/core/push/push_transport.dart';
import 'package:hirehub_mobile/core/services/auth_api.dart';
import 'package:hirehub_mobile/core/session/biometric_authenticator.dart';
import 'package:hirehub_mobile/core/session/session_service.dart';
import 'package:hirehub_mobile/core/speech/speech_engine.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:hirehub_mobile/recruiter/services/contact_actions.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

/// Tests never download fonts.
void useTestFonts() => AppFonts.useGoogleFonts = false;

const baseUrl = 'http://test.local/api/v1';

class FakeBiometrics implements BiometricAuthenticator {
  FakeBiometrics({this.available = true, this.succeeds = true});

  bool available;
  bool succeeds;
  int prompts = 0;

  @override
  Future<bool> isAvailable() async => available;

  @override
  Future<bool> authenticate(String reason) async {
    prompts++;
    return succeeds;
  }
}

http.Response json(Object body, [int status = 200]) =>
    http.Response(jsonEncode(body), status, headers: {'content-type': 'application/json'});

Map<String, dynamic> tokensJson({String access = 'access-1', String refresh = 'slug.refresh-1'}) => {
      'accessToken': access,
      'accessTokenExpiresAtUtc': '2099-01-01T00:00:00Z',
      'refreshToken': refresh,
      'refreshTokenExpiresAtUtc': '2099-04-01T00:00:00Z',
    };

Map<String, dynamic> profileJson({List<String>? permissions}) => {
      'userId': '11111111-1111-1111-1111-111111111111',
      'email': 'rita@agency.test',
      'firstName': 'Rita',
      'lastName': 'Recruiter',
      'tenantId': '22222222-2222-2222-2222-222222222222',
      'tenantName': 'Acme Staffing',
      'tenantSlug': 'acme',
      'permissions': permissions ?? ['ViewCandidates', 'ViewKanbanBoard', 'MoveTicketStage'],
    };

Map<String, dynamic> staffLoginJson() => {...tokensJson(access: 'staff-access', refresh: 'acme.staff-refresh'), 'profile': profileJson()};

Map<String, dynamic> candidateLoginJson() => {
      ...tokensJson(access: 'cand-access', refresh: 'acme.cand-refresh'),
      'tenantSlug': 'acme',
      'tenantName': 'Acme Staffing',
      'email': 'nora@example.com',
    };

/// A record of the requests a [MockClient] received.
class RequestLog {
  final List<http.Request> requests = [];

  List<http.Request> where(String method, String pathEnd) =>
      requests.where((r) => r.method == method && r.url.path.endsWith(pathEnd)).toList();
}

class Harness {
  Harness({required this.handler, KeyValueStore? store, FakeBiometrics? biometrics, DateTime Function()? clock, this.contactLauncher, this.resumeOpener, this.documentCapture, this.documentPreparer, this.speechEngine, this.badgeScanner, this.demoLogin = false})
      : store = store ?? MemoryKeyValueStore(),
        biometrics = biometrics ?? FakeBiometrics() {
    api = ApiClient(
      baseUrl: baseUrl,
      httpClient: MockClient((request) async {
        log.requests.add(request);
        return handler(request);
      }),
    );
    authApi = AuthApi(api);
    session = SessionService(
      store: this.store,
      api: api,
      authApi: authApi,
      biometrics: this.biometrics,
      appVersion: '1.0.0',
      platform: 'Android',
      clock: clock,
    );
  }

  final Future<http.Response> Function(http.Request request) handler;
  final ContactLauncher? contactLauncher;
  final FileOpener? resumeOpener;
  final DocumentCapture? documentCapture;
  final DocumentPreparer? documentPreparer;
  final SpeechEngine? speechEngine;
  final BadgeScanner? badgeScanner;

  /// The demo login screens; off by default so the existing flows keep their real sign-in screens.
  final bool demoLogin;
  final KeyValueStore store;
  final FakeBiometrics biometrics;
  final RequestLog log = RequestLog();
  late final ApiClient api;
  late final AuthApi authApi;
  late final SessionService session;

  AppDependencies dependencies() => AppDependencies(
        store: store,
        apiBaseUrl: baseUrl,
        appVersion: '1.0.0',
        biometrics: biometrics,
        pushTransport: NoPushTransport(),
        enableDeepLinks: false,
        api: api,
        timeZone: () async => 'Europe/Rome',
        contactLauncher: contactLauncher,
        resumeOpener: resumeOpener,
        documentCapture: documentCapture,
        documentPreparer: documentPreparer,
        speechEngine: speechEngine,
        badgeScanner: badgeScanner,
        demoLogin: demoLogin,
      );
}


/// A server that answers every endpoint the widget tests touch.
Future<http.Response> fakeServer(http.Request r) async {
  final path = r.url.path;
  if (path.endsWith('auth/staff/login')) {
    final body = jsonDecode(r.body) as Map<String, dynamic>;
    return body['password'] == 'secret' ? json(staffLoginJson()) : http.Response('', 401);
  }
  if (path.endsWith('auth/candidate/agencies')) {
    return json({
      'items': [
        {'name': 'Acme Staffing', 'slug': 'acme', 'logoUrl': null},
        {'name': 'Acorn Health', 'slug': 'acorn'},
      ],
    });
  }
  if (path.endsWith('auth/candidate/request-link')) return http.Response('', 202);
  if (path.endsWith('auth/candidate/verify-code')) {
    final body = jsonDecode(r.body) as Map<String, dynamic>;
    return body['code'] == '123456' ? json(candidateLoginJson()) : http.Response('', 400);
  }
  if (path.endsWith('auth/candidate/verify')) {
    final body = jsonDecode(r.body) as Map<String, dynamic>;
    return body['token'] == 'good-token' ? json(candidateLoginJson()) : http.Response('', 400);
  }
  if (path.endsWith('auth/refresh')) return json(tokensJson(access: 'refreshed', refresh: 'acme.rotated'));
  if (path.endsWith('candidate/home')) {
    return json({'firstName': 'Nora', 'companyName': 'Acme Staffing', 'tenantSlug': 'acme', 'needsAttention': [], 'activeApplications': []});
  }
  if (path.endsWith('candidate/messages/unread-count')) return json({'count': 0});
  if (path.endsWith('recruiter/me')) return json(profileJson());
  if (path.endsWith('recruiter/today')) return json(todayJson());
  if (path.endsWith('recruiter/jobs')) return json({'items': []});
  if (path.endsWith('recruiter/candidates')) return json({'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false});
  if (path.endsWith('recruiter/conversations/unread-count')) return json({'count': 0});
  if (path.endsWith('recruiter/conversations')) return json({'items': []});
  if (path.endsWith('recruiter/approvals')) return json({'offers': [], 'openings': [], 'kickoffs': [], 'total': 0});
  if (path.endsWith('recruiter/sessions')) return json({'items': []});
  if (path.endsWith('notification-preferences')) return json({'items': []});
  if (path.endsWith('/notifications')) return json({'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false, 'unreadCount': 0});
  if (path.endsWith('devices/current')) return json({});
  if (path.endsWith('meta/app-config')) {
    return json({'minSupportedVersion': '1.0.0', 'features': {}, 'supportEmail': 'support@hirehub.cc'});
  }
  if (path.endsWith('auth/logout')) return http.Response('', 204);
  return http.Response('', 404);
}

/// An empty `GET recruiter/today` answer.
Map<String, dynamic> todayJson({
  bool hiringManager = false,
  List<Map<String, dynamic>> newApplicants = const [],
  List<Map<String, dynamic>> stalled = const [],
  List<Map<String, dynamic>> toReview = const [],
  List<Map<String, dynamic>> scorecardsOwed = const [],
  List<Map<String, dynamic>> offerApprovals = const [],
  List<Map<String, dynamic>> interviewsToday = const [],
  List<Map<String, dynamic>> unreadMessages = const [],
  List<Map<String, dynamic>>? credentialsExpiring,
}) =>
    {
      'generatedAt': '2026-10-01T09:00:00Z',
      'isHiringManagerMode': hiringManager,
      'actionCount': newApplicants.length + stalled.length + toReview.length + scorecardsOwed.length + offerApprovals.length,
      'newApplicants': newApplicants,
      'newApplicantsTotal': newApplicants.length,
      'stalled': stalled,
      'stalledTotal': stalled.length,
      'toReview': toReview,
      'toReviewTotal': toReview.length,
      'scorecardsOwed': scorecardsOwed,
      'scorecardsOwedTotal': scorecardsOwed.length,
      'offerApprovals': offerApprovals,
      'offerApprovalsTotal': offerApprovals.length,
      'interviewsToday': interviewsToday,
      'interviewsTodayTotal': interviewsToday.length,
      'unreadMessages': unreadMessages,
      'unreadMessagesTotal': unreadMessages.length,
      'unreadMessagesConversations': unreadMessages.length,
      if (credentialsExpiring != null) ...{'credentialsExpiring': credentialsExpiring, 'credentialsExpiringTotal': credentialsExpiring.length},
    };
