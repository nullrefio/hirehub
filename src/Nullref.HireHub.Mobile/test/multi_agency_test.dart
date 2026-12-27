// M19: several agencies per candidate: storage and migration, refresh isolation, deep links and
// pushes for another agency, the switcher and the add-agency flow.
import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hirehub_mobile/app/routing/navigation_coordinator.dart';
import 'package:hirehub_mobile/app/routing/redirect.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/core/api/api_exception.dart';
import 'package:hirehub_mobile/core/deeplink/deep_link.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:http/http.dart' as http;
import 'package:provider/provider.dart';
import 'package:hirehub_mobile/core/push/push_service.dart';
import 'package:hirehub_mobile/core/push/push_transport.dart';
import 'package:hirehub_mobile/core/services/device_api.dart';
import 'package:hirehub_mobile/core/session/session_service.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/multi_agency_fakes.dart';

Harness _session(MultiServer s, {Map<String, String>? stored}) => Harness(
      handler: (r) async => await s.call(r) ?? http.Response('', r.url.path.endsWith('auth/logout') ? 204 : 404),
      store: MemoryKeyValueStore(stored ?? multiTwoAgencies),
      biometrics: FakeBiometrics(available: false),
    );

Map<String, String> _values(Harness h) => (h.store as MemoryKeyValueStore).values;

List<Map<String, dynamic>> _stored(Harness h) =>
    [for (final e in jsonDecode(_values(h)['candidate_sessions']!) as List<dynamic>) e as Map<String, dynamic>];

void main() {
  setUpAll(useTestFonts);

  group('SessionService storage', () {
    test('a single-session device is migrated and stays signed in', () async {
      final h = _session(MultiServer(), stored: multiLegacy);
      await h.session.restore();
      expect(h.session.activeSide, AppSide.candidate);
      expect(h.session.candidate!.tenantSlug, 'acme');
      expect(h.session.candidate!.email, 'nora@example.com');
      expect(h.session.candidateSessions, hasLength(1));
      final values = _values(h);
      expect(values.containsKey('candidate_refresh'), isFalse);
      expect(values.containsKey('candidate_meta'), isFalse);
      expect(_stored(h).single['refreshToken'], 'acme.cand-refresh', reason: 'the same refresh token carries over');
      expect(values['active_candidate'], 'acme');

      // A second start reads the new format.
      final again = _session(MultiServer(), stored: values);
      await again.session.restore();
      expect(again.session.candidate!.tenantName, 'Acme Staffing');
      expect(again.session.candidateSessions, hasLength(1));
    });

    test('a migrated session refreshes with its old token', () async {
      final server = MultiServer();
      final h = _session(server, stored: multiLegacy);
      await h.session.restore();
      expect(await h.session.accessTokenForCandidate('acme'), 'acme-fresh1');
      expect(h.log.where('POST', 'auth/refresh').single.body, contains('acme.cand-refresh'));
      expect(_stored(h).single['refreshToken'], 'acme.rot1');
    });

    test('an unreadable old or new format signs the person out without crashing', () async {
      final bad = _session(MultiServer(), stored: {'candidate_sessions': 'not json', 'biometric_enabled': '0'});
      await bad.session.restore();
      expect(bad.session.hasCandidate, isFalse);
      final badLegacy = _session(MultiServer(), stored: {'candidate_refresh': 'x', 'candidate_meta': '{', 'biometric_enabled': '0'});
      await badLegacy.session.restore();
      expect(badLegacy.session.hasCandidate, isFalse);
      expect(badLegacy.session.isSignedIn, isFalse);
    });

    test('verifying another agency adds a session next to the first and makes it active', () async {
      final h = _session(MultiServer(), stored: multiLegacy);
      await h.session.restore();
      await h.session.signInCandidateWithCode(tenantSlug: 'beta', email: 'nora@example.com', code: '123456');
      expect(h.session.candidateSessions.map((s) => s.tenantSlug), ['acme', 'beta']);
      expect(h.session.candidate!.tenantSlug, 'beta');
      expect(_stored(h).map((s) => s['tenantSlug']), ['acme', 'beta']);
      expect(_values(h)['active_candidate'], 'beta');
      expect(_values(h).values.any((v) => v.contains('beta-access')), isFalse, reason: 'access tokens stay in memory');

      final again = _session(MultiServer(), stored: _values(h));
      await again.session.restore();
      expect(again.session.candidate!.tenantSlug, 'beta');
      expect(again.session.candidateSessions, hasLength(2));
    });

    test('the same agency again replaces its session instead of adding one', () async {
      final h = _session(MultiServer());
      await h.session.restore();
      await h.session.signInCandidateWithToken(tenantSlug: 'acme', token: 't');
      expect(h.session.candidateSessions, hasLength(2));
      expect(h.session.candidate!.accessToken, 'acme-access');
    });

    test('switching agency is remembered and refuses an agency this phone is not signed in to', () async {
      final h = _session(MultiServer());
      await h.session.restore();
      expect(await h.session.switchCandidateAgency('gamma'), isFalse);
      expect(await h.session.switchCandidateAgency('BETA'), isTrue);
      expect(h.session.candidate!.tenantSlug, 'beta');
      expect(_values(h)['active_candidate'], 'beta');
    });
  });

  group('SessionService refresh isolation', () {
    test('a rejected refresh removes only that agency', () async {
      final server = MultiServer()..revoked.add('beta');
      final h = _session(server);
      await h.session.restore();
      expect(await h.session.accessTokenForCandidate('beta'), isNull);
      expect(h.session.hasCandidateFor('beta'), isFalse);
      expect(h.session.hasCandidateFor('acme'), isTrue);
      expect(h.session.activeSide, AppSide.candidate);
      expect(_stored(h).single['tenantSlug'], 'acme');
      expect(await h.session.accessTokenForCandidate('acme'), 'acme-fresh1');
    });

    test('a network failure while refreshing signs nobody out', () async {
      final server = MultiServer()..offline.add('beta');
      final h = _session(server);
      await h.session.restore();
      await expectLater(h.session.accessTokenForCandidate('beta'), throwsA(isA<ApiException>()));
      expect(h.session.candidateSessions, hasLength(2));
      expect(_stored(h), hasLength(2));
    });

    test('a refused request of the active agency signs out only that agency, the other takes over', () async {
      final server = MultiServer()..revoked.add('acme');
      final h = _session(server);
      await h.session.restore();
      await expectLater(h.api.get('candidate/home'), throwsA(isA<ApiException>()));
      await Future<void>.delayed(const Duration(milliseconds: 20));
      expect(h.session.hasCandidateFor('acme'), isFalse);
      expect(h.session.candidate!.tenantSlug, 'beta');
      expect(h.session.activeSide, AppSide.candidate);
      expect(_values(h)['active_candidate'], 'beta');
      expect(h.log.where('POST', 'auth/refresh').single.body, contains('acme.cand-refresh'), reason: 'beta was never touched');
    });

    test('refreshing one agency does not rotate or write the others', () async {
      final h = _session(MultiServer());
      await h.session.restore();
      await h.session.accessTokenForCandidate('beta');
      final stored = {for (final s in _stored(h)) s['tenantSlug']: s['refreshToken']};
      expect(stored, {'acme': 'acme.cand-refresh', 'beta': 'beta.rot1'});
    });

    test('concurrent refreshes of one agency share a single request', () async {
      final h = _session(MultiServer());
      await h.session.restore();
      final tokens = await Future.wait([for (var i = 0; i < 4; i++) h.session.accessTokenForCandidate('beta')]);
      expect(tokens.toSet(), {'beta-fresh1'});
      expect(h.log.where('POST', 'auth/refresh'), hasLength(1));
    });

    test('callAsCandidate sends that agency\'s token and retries once after a 401', () async {
      var calls = 0;
      final h = _session(MultiServer());
      await h.session.restore();
      final seen = <String>[];
      final result = await h.session.callAsCandidate('beta', (token) async {
        seen.add(token);
        if (++calls == 1) throw const ApiException(401, 'expired');
        return 'ok';
      });
      expect(result, 'ok');
      expect(seen, ['beta-fresh1', 'beta-fresh2']);
      await expectLater(
        h.session.callAsCandidate('gamma', (_) async => 'never'),
        throwsA(isA<ApiException>().having((e) => e.status, 'status', 401)),
      );
    });
  });

  group('SessionService sign-out', () {
    test('signing out of one agency revokes its server session and keeps the others', () async {
      final h = _session(MultiServer());
      await h.session.restore();
      await h.session.switchCandidateAgency('beta');
      await h.session.signInCandidateWithCode(tenantSlug: 'acme', email: 'nora@example.com', code: '1');
      expect(h.session.candidate!.tenantSlug, 'acme');

      await h.session.signOutCandidate('acme');
      expect(h.log.where('POST', 'auth/logout').single.headers['Authorization'], 'Bearer acme-access');
      expect(h.session.candidateSessions.map((s) => s.tenantSlug), ['beta']);
      expect(h.session.candidate!.tenantSlug, 'beta', reason: 'the remaining agency becomes active');
      expect(h.session.activeSide, AppSide.candidate);
      expect(_stored(h).single['tenantSlug'], 'beta');
    });

    test('signing out of the last agency ends the candidate side', () async {
      final h = _session(MultiServer(), stored: multiLegacy);
      await h.session.restore();
      await h.session.signOutCandidate('acme');
      expect(h.session.isSignedIn, isFalse);
      expect(h.session.rememberedSide, isNull);
      expect(_values(h).containsKey('candidate_sessions'), isFalse);
      expect(_values(h).containsKey('active_candidate'), isFalse);
    });

    test('Sign out of all clears every agency, even when a server revoke fails', () async {
      final h = Harness(
        handler: (r) async => r.url.path.endsWith('auth/logout') ? http.Response('', 500) : (await MultiServer().call(r)) ?? http.Response('', 404),
        store: MemoryKeyValueStore(multiTwoAgencies),
        biometrics: FakeBiometrics(available: false),
      );
      await h.session.restore();
      await h.session.signInCandidateWithCode(tenantSlug: 'beta', email: 'nora@example.com', code: '1');
      await h.session.signOutAllCandidates();
      expect(h.session.hasCandidate, isFalse);
      expect(h.session.isSignedIn, isFalse);
      expect(_values(h).containsKey('candidate_sessions'), isFalse);
    });

    test('signOut(candidate) means every agency, and a recruiter session survives', () async {
      final h = _session(MultiServer(), stored: {...multiTwoAgencies, 'staff_refresh': 'acme.s'});
      await h.session.restore();
      await h.session.signOut(AppSide.candidate);
      expect(h.session.hasCandidate, isFalse);
      expect(h.session.hasStaff, isTrue);
      expect(h.session.activeSide, AppSide.staff);
    });
  });

  group('routes and redirect', () {
    test('a notification route carries its agency and maps to the same screen', () {
      final route = routeWithTenant('/candidate/offers/of1', 'beta');
      expect(route, '/candidate/offers/of1?tenant=beta');
      final target = mapNotificationRoute(route)!;
      expect(target.location, '/c/offers/of1');
      expect(target.tenantSlug, 'beta');
      expect(routeWithTenant('/candidate/home', null), '/candidate/home');
      expect(mapNotificationRoute('/candidate/home')!.tenantSlug, isNull);
    });

    test('add-another-agency is the one candidate sign-in a signed-in candidate may open', () async {
      final h = _session(MultiServer());
      await h.session.restore();
      String? go(String l) => appRedirect(h.session, Uri.parse(l), demo: false);
      expect(go(Routes.candidateAgency), Routes.home);
      expect(go(Routes.candidateAgencyAdd), isNull);
      expect(go(Routes.candidateEmailFor(slug: 'gamma', add: true)), isNull);
      expect(go(Routes.candidateCheckEmailFor(slug: 'gamma', email: 'a@b.c', add: true)), isNull);
      expect(go(Routes.candidateEmailFor(slug: 'gamma')), Routes.home);
      expect(go('/auth/candidate/verify/gamma'), isNull);
      expect(Routes.isDetail(Routes.candidateAgencyAdd), isTrue, reason: 'opens above the shell so Back returns to it');
      expect(Routes.isDetail(Routes.candidateAgency), isFalse);
    });
  });

  group('NavigationCoordinator', () {
    late MultiServer server;
    late Harness h;
    late List<String> went;
    late List<String> asked;
    late List<String> said;
    late bool answer;
    late NavigationCoordinator coordinator;

    Future<void> setUpWith([Map<String, String>? stored]) async {
      server = MultiServer();
      h = _session(server, stored: stored);
      went = [];
      asked = [];
      said = [];
      answer = true;
      coordinator = NavigationCoordinator(
        session: h.session,
        goTo: went.add,
        navigatorKey: GlobalKey<NavigatorState>(),
        agencyPrompter: (name) async {
          asked.add(name);
          return answer;
        },
        notify: said.add,
      );
      await h.session.restore();
    }

    test('an app link for the active agency does nothing', () async {
      await setUpWith();
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/acme'));
      await Future<void>.delayed(Duration.zero);
      expect(went, isEmpty);
      expect(asked, isEmpty);
    });

    test('an app link for another signed-in agency offers to switch and never switches silently', () async {
      await setUpWith();
      answer = false;
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/beta'));
      await Future<void>.delayed(Duration.zero);
      expect(asked, ['Beta Health']);
      expect(h.session.candidate!.tenantSlug, 'acme');
      expect(went, isEmpty);

      answer = true;
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/beta'));
      await Future<void>.delayed(const Duration(milliseconds: 10));
      expect(h.session.candidate!.tenantSlug, 'beta');
      expect(went, contains(Routes.home));
    });

    test('an app link for an agency not signed in opens the add flow, not a second sign-in screen stack', () async {
      await setUpWith();
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/gamma'));
      expect(went.single, Routes.candidateEmailFor(slug: 'gamma', add: true));
      expect(h.session.candidateSessions, hasLength(2), reason: 'nothing is signed out');
    });

    test('an app link while a recruiter is active (no candidate session for it) opens the plain sign-in', () async {
      await setUpWith({'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/gamma'));
      expect(went.single, Routes.candidateEmailFor(slug: 'gamma'));
    });

    test('a push for another agency asks first, then switches and opens its screen', () async {
      await setUpWith();
      answer = false;
      await coordinator.openNotificationRoute(routeWithTenant('/candidate/offers/of1', 'beta'));
      expect(asked, ['Beta Health']);
      expect(h.session.candidate!.tenantSlug, 'acme');
      expect(went, isEmpty);

      answer = true;
      await coordinator.openNotificationRoute(routeWithTenant('/candidate/offers/of1', 'beta'));
      expect(h.session.candidate!.tenantSlug, 'beta');
      expect(went.last, '/c/offers/of1');
    });

    test('a push for the active agency, or with no agency, opens straight away', () async {
      await setUpWith();
      await coordinator.openNotificationRoute(routeWithTenant('/candidate/messages/c1', 'acme'));
      await coordinator.openNotificationRoute('/candidate/applications/a1');
      expect(went, ['/c/messages/c1', '/c/applications/a1']);
      expect(asked, isEmpty);
    });

    test('a push for an agency this phone is not signed in to explains', () async {
      await setUpWith();
      await coordinator.openNotificationRoute(routeWithTenant('/candidate/offers/of1', 'gamma'));
      expect(went, isEmpty);
      expect(asked, isEmpty);
      expect(said.single, contains('not signed in'));
    });

    test('a push for another agency from the recruiter side switches side and agency with one question', () async {
      await setUpWith({...multiTwoAgencies, 'staff_refresh': 'acme.s', 'active_side': 'staff'});
      expect(h.session.activeSide, AppSide.staff);
      await coordinator.openNotificationRoute(routeWithTenant('/candidate/offers/of1', 'beta'));
      expect(asked, ['Beta Health']);
      expect(h.session.activeSide, AppSide.candidate);
      expect(h.session.candidate!.tenantSlug, 'beta');
    });

    test('a changed active agency returns to its Home, a side switch with the same agency does not', () async {
      await setUpWith({...multiTwoAgencies, 'staff_refresh': 'acme.s'});
      await h.session.switchCandidateAgency('beta');
      expect(went, [Routes.home]);
      went.clear();
      await h.session.switchSide(AppSide.staff);
      await h.session.switchSide(AppSide.candidate);
      expect(went, isEmpty);
      await h.session.signOutCandidate('beta');
      expect(went, [Routes.home], reason: 'the remaining agency takes over');
    });
  });

  group('PushService', () {
    test('registers the device for every agency, each with its own token, and for a new one when it is added', () async {
      final server = MultiServer();
      final h = _session(server);
      final push = PushService(
        transport: NoPushTransport(),
        deviceApi: DeviceApi(h.api),
        session: h.session,
        onOpenRoute: (_) {},
        timeZoneLookup: () async => 'Europe/Rome',
        localeLookup: () => 'en-US',
      );
      await h.session.restore();
      await push.start();
      var puts = h.log.where('PUT', 'devices/current');
      expect(puts.map((r) => r.headers['Authorization']).toSet(), {'Bearer acme-fresh1', 'Bearer beta-fresh1'});

      // Nothing changes: no more calls.
      await push.registerDevice();
      expect(h.log.where('PUT', 'devices/current'), hasLength(2));

      await h.session.signInCandidateWithCode(tenantSlug: 'gamma', email: 'nora@example.com', code: '1');
      await Future<void>.delayed(const Duration(milliseconds: 50));
      puts = h.log.where('PUT', 'devices/current');
      expect(puts, hasLength(3));
      expect(puts.last.headers['Authorization'], 'Bearer gamma-access');
      push.dispose();
    });

    test('an agency whose registration fails does not stop the others', () async {
      final server = MultiServer()..revoked.add('beta');
      final h = _session(server);
      final push = PushService(
        transport: NoPushTransport(),
        deviceApi: DeviceApi(h.api),
        session: h.session,
        onOpenRoute: (_) {},
        timeZoneLookup: () async => null,
        localeLookup: () => 'en-US',
      );
      await h.session.restore();
      await push.start();
      expect(h.log.where('PUT', 'devices/current').single.headers['Authorization'], 'Bearer acme-fresh1');
      expect(h.session.candidateSessions.map((s) => s.tenantSlug), ['acme'], reason: 'only the revoked agency is gone');
      push.dispose();
    });
  });

  group('switcher and add-agency screens', () {
    Future<(Harness, MultiServer)> pump(WidgetTester tester, {Map<String, String>? stored, MultiServer? server}) async {
      final s = server ?? MultiServer();
      final h = await pumpCandidateApp(tester, handler: s.call, stored: stored ?? multiTwoAgencies);
      return (h, s);
    }

    SessionService sessionOf(WidgetTester tester) => tester.element(find.byType(Navigator).first).read<SessionService>();

    String location(WidgetTester tester) => GoRouter.of(tester.element(find.byType(Navigator).first)).state.uri.path;

    testWidgets('Home shows the active agency and a dot when another agency has unread messages', (tester) async {
      await pump(tester);
      expect(find.byKey(const Key('agency-switcher')), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('agency-switcher')), matching: find.text('Acme Staffing')), findsOneWidget);
      expect(find.byKey(const Key('agency-switcher-dot')), findsOneWidget);
      expect(find.text('YOUR APPLICATIONS'), findsOneWidget, reason: 'the active agency still loads');
    });

    testWidgets('the sheet lists the agencies with the active check and unread counts', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      expect(find.text('Your agencies'), findsOneWidget);
      expect(find.byKey(const Key('agency-acme')), findsOneWidget);
      expect(find.byKey(const Key('agency-beta')), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('agency-acme')), matching: find.byIcon(Icons.check_circle_rounded)), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('agency-unread-beta')), matching: find.text('3')), findsOneWidget);
      expect(find.byKey(const Key('add-agency')), findsOneWidget);
    });

    testWidgets('tapping another agency switches to it: its Home loads and nothing is signed out', (tester) async {
      final (h, _) = await pump(tester);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('agency-beta')));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).candidate!.tenantSlug, 'beta');
      expect(sessionOf(tester).candidateSessions, hasLength(2));
      expect(find.descendant(of: find.byKey(const Key('agency-switcher')), matching: find.text('Beta Health')), findsOneWidget);
      expect(find.text('Beta Health'), findsWidgets);
      expect(find.byType(BottomSheet), findsNothing);
      final homes = h.log.where('GET', 'candidate/home');
      expect(homes.first.headers['Authorization'], startsWith('Bearer acme'));
      expect(homes.last.headers['Authorization'], startsWith('Bearer beta'), reason: 'reloaded with the other agency\'s session');
      expect(find.byKey(const Key('agency-switcher-dot')), findsNothing, reason: 'acme has nothing unread');
    });

    testWidgets('switching from the Profile tab lands on the new agency Home', (tester) async {
      await pump(tester);
      await tapTab(tester, 'Profile');
      expect(location(tester), Routes.profile);
      await tester.tap(find.byKey(const Key('agency-beta')));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).candidate!.tenantSlug, 'beta');
      expect(location(tester), Routes.home);
      expect(find.text('YOUR APPLICATIONS'), findsOneWidget);
    });

    testWidgets('Profile lists the agencies; each can be signed out alone, and Sign out of all clears them', (tester) async {
      await pump(tester);
      await tapTab(tester, 'Profile');
      expect(find.text('AGENCIES'), findsOneWidget);
      expect(find.byKey(const Key('add-agency-profile')), findsOneWidget);

      // Beta's own menu signs out of beta only.
      await tester.tap(find.byKey(const Key('agency-menu-beta')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('agency-sign-out-beta')));
      await tester.pumpAndSettle();
      expect(find.text('Sign out of Beta Health?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('sign-out-confirm')));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).candidateSessions.map((s) => s.tenantSlug), ['acme']);
      await tester.scrollUntilVisible(find.byKey(const Key('sign-out')), 300, scrollable: find.byType(Scrollable).first);
      expect(find.byKey(const Key('sign-out-all')), findsNothing, reason: 'one agency left: plain Sign out');
      expect(find.text('Sign out of Acme Staffing'), findsNothing);
    });

    testWidgets('with several agencies the account row names the active one', (tester) async {
      await pump(tester);
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('sign-out')), 300, scrollable: find.byType(Scrollable).first);
      expect(find.text('Sign out of Acme Staffing'), findsOneWidget);
      await tester.tap(find.byKey(const Key('sign-out')));
      await tester.pumpAndSettle();
      expect(find.text('Sign out of Acme Staffing?'), findsOneWidget);
      expect(find.textContaining('You stay signed in to your other agencies'), findsOneWidget);
      await tester.tap(find.byKey(const Key('sign-out-confirm')));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).candidate!.tenantSlug, 'beta');
      expect(location(tester), Routes.home);
    });

    testWidgets('Sign out of all agencies ends the candidate side and returns to the welcome flow', (tester) async {
      await pump(tester);
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('sign-out-all')), 300, scrollable: find.byType(Scrollable).first);
      await tester.tap(find.byKey(const Key('sign-out-all')));
      await tester.pumpAndSettle();
      expect(find.text('Sign out of all agencies?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('sign-out-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('Welcome to HireHub'), findsOneWidget);
    });

    testWidgets('a single agency: the pill still opens the sheet with Add another agency, and Sign out stays plain', (tester) async {
      await pump(tester, stored: multiLegacy);
      expect(find.byKey(const Key('agency-switcher-dot')), findsNothing);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('agency-acme')), findsOneWidget);
      expect(find.byKey(const Key('add-agency')), findsOneWidget);
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('sign-out')), 300, scrollable: find.byType(Scrollable).first);
      expect(find.text('Sign out'), findsOneWidget);
      expect(find.byKey(const Key('sign-out-all')), findsNothing);
    });

    testWidgets('Add another agency: search, email, code; the first agency stays signed in and the new one opens', (tester) async {
      final (h, server) = await pump(tester, stored: multiLegacy);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-agency')));
      await tester.pumpAndSettle();
      expect(find.text('Add another agency'), findsWidgets);
      expect(find.byTooltip('Back'), findsOneWidget);
      expect(find.text('Switch'), findsNothing, reason: 'no way back to the welcome screen from here');

      await tester.enterText(find.byKey(const Key('agency-search')), 'ga');
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pumpAndSettle();
      // Acme is already signed in.
      expect(find.text('Already signed in. Tap to switch.'), findsOneWidget);
      await tester.tap(find.text('Gamma Care'));
      await tester.pumpAndSettle();
      expect(find.text('Adding'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('candidate-email')), 'nora@example.com');
      await tester.tap(find.byKey(const Key('candidate-send')));
      await tester.pumpAndSettle();
      expect(h.log.where('POST', 'auth/candidate/request-link').single.body, contains('"tenantSlug":"gamma"'));
      expect(sessionOf(tester).candidateSessions, hasLength(1), reason: 'nothing changes until the code is verified');

      await tester.enterText(find.byType(EditableText).first, '123456');
      await tester.pumpAndSettle();
      expect(server.logins, 1);
      expect(sessionOf(tester).candidateSessions.map((s) => s.tenantSlug), ['acme', 'gamma']);
      expect(sessionOf(tester).candidate!.tenantSlug, 'gamma');
      expect(location(tester), Routes.home);
      expect(find.descendant(of: find.byKey(const Key('agency-switcher')), matching: find.text('Gamma Care')), findsOneWidget);
      expect(h.log.where('POST', 'auth/logout'), isEmpty, reason: 'the first agency was never signed out');
    });

    testWidgets('in the add flow an agency that is already signed in switches instead of asking for an email', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-agency')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('agency-search')), 'be');
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Beta Health'));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).candidate!.tenantSlug, 'beta');
      expect(location(tester), Routes.home);
    });

    testWidgets('Back from the add flow returns to Home with every agency intact', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-agency')));
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      expect(location(tester), Routes.home);
      expect(sessionOf(tester).candidateSessions, hasLength(2));
    });

    testWidgets('a revoked agency disappears quietly and the switcher keeps working', (tester) async {
      final server = MultiServer()..revoked.add('beta');
      await pump(tester, server: server);
      expect(sessionOf(tester).candidateSessions.map((s) => s.tenantSlug), ['acme']);
      expect(find.byKey(const Key('agency-switcher-dot')), findsNothing);
      expect(find.text('YOUR APPLICATIONS'), findsOneWidget);
    });

    testWidgets('a verify link for another agency adds it, switches to it and says so', (tester) async {
      await pump(tester);
      final c = tester.element(find.byType(Navigator).first).read<NavigationCoordinator>();
      c.handleUri(Uri.parse('https://hirehub.cc/careers/gamma/my/verify#token=abc'));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).candidateSessions.map((s) => s.tenantSlug), ['acme', 'beta', 'gamma']);
      expect(sessionOf(tester).candidate!.tenantSlug, 'gamma');
      expect(location(tester), Routes.home);
      expect(find.text('You are now in Gamma Care.'), findsOneWidget);
    });

    testWidgets('a push for another agency shows the switch sheet, then opens it', (tester) async {
      await pump(tester);
      final c = tester.element(find.byType(Navigator).first).read<NavigationCoordinator>();
      final opened = c.openNotificationRoute(routeWithTenant('/candidate/applications/a1', 'beta'));
      await tester.pumpAndSettle();
      expect(find.text('This is for Beta Health'), findsOneWidget);
      await tester.tap(find.byKey(const Key('switch-agency-confirm')));
      await tester.pumpAndSettle();
      await opened;
      expect(sessionOf(tester).candidate!.tenantSlug, 'beta');
      expect(location(tester), '/c/applications/a1');
    });

    testWidgets('declining the sheet leaves the active agency alone', (tester) async {
      await pump(tester);
      final c = tester.element(find.byType(Navigator).first).read<NavigationCoordinator>();
      final opened = c.openNotificationRoute(routeWithTenant('/candidate/applications/a1', 'beta'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Not now'));
      await tester.pumpAndSettle();
      await opened;
      expect(sessionOf(tester).candidate!.tenantSlug, 'acme');
      expect(location(tester), Routes.home);
    });

    testWidgets('large text: the pill and the sheet do not overflow', (tester) async {
      final h = await pumpCandidateApp(tester, handler: MultiServer().call, stored: multiTwoAgencies, textScale: 2);
      expect(h, isNotNull);
      expect(tester.takeException(), isNull);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('agency-switcher'))).height, greaterThanOrEqualTo(48));
    });
  });
}
