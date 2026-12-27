// Demo login: ready lists of demo people and agencies instead of the typed sign-in screens.
import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hirehub_mobile/app/app.dart';
import 'package:hirehub_mobile/app/routing/redirect.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/core/session/session_service.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:http/http.dart' as http;
import 'package:provider/provider.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/multi_agency_fakes.dart';

const _demoAccountsJson = {
  'items': [
    {'key': 'nora', 'displayName': 'Nora Vance', 'headline': 'Travel ICU nurse'},
    {'key': 'sam', 'displayName': 'Sam Ito', 'headline': null},
  ],
};

Map<String, dynamic> _demoLoginJson(String slug, String name, {String? tokenPrefix}) => {
      ...tokensJson(access: '${tokenPrefix ?? slug}-access', refresh: '${tokenPrefix ?? slug}.demo-refresh'),
      'tenantSlug': slug,
      'tenantName': name,
      'email': 'nora.vance@example.com',
    };

/// A server with the demo endpoints of the MobileApi on top of [fakeServer].
Future<http.Response> _demoServer(http.Request r, {bool candidatesEnabled = true, bool staffSeeded = true}) async {
  final path = r.url.path;
  if (path.endsWith('auth/staff/login')) {
    final body = jsonDecode(r.body) as Map<String, dynamic>;
    final ok = staffSeeded && body['email'] == 'riley.chen@brightwater.example' && body['password'] == 'test123456';
    return ok ? json(staffLoginJson()) : http.Response('', 401);
  }
  if (path.endsWith('auth/candidate/demo-accounts')) {
    if (!candidatesEnabled || r.url.queryParameters['tenantSlug'] == 'unknown') return http.Response('', 404);
    return json(_demoAccountsJson);
  }
  if (path.endsWith('auth/candidate/demo-login')) {
    if (!candidatesEnabled) return http.Response('', 404);
    final slug = (jsonDecode(r.body) as Map<String, dynamic>)['tenantSlug'] as String;
    return json(_demoLoginJson(slug, slug == 'cedar-grove-health' ? 'Cedar Grove Health' : 'Brightwater Analytics'));
  }
  return fakeServer(r);
}

Future<Harness> _pump(
  WidgetTester tester, {
  Future<http.Response> Function(http.Request)? handler,
  Map<String, String>? stored,
  bool demo = true,
  double textScale = 1,
}) async {
  tester.view.physicalSize = const Size(1170, 2532);
  tester.view.devicePixelRatio = 3;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearAllTestValues);
  final h = Harness(
    handler: handler ?? _demoServer,
    store: MemoryKeyValueStore(stored),
    biometrics: FakeBiometrics(available: false),
    demoLogin: demo,
  );
  await tester.pumpWidget(HireHubApp(dependencies: h.dependencies()));
  await tester.pumpAndSettle();
  return h;
}

SessionService _session(WidgetTester tester) => tester.element(find.byType(Navigator).first).read<SessionService>();

String _path(WidgetTester tester) => GoRouter.of(tester.element(find.byType(Navigator).first)).state.uri.path;

void main() {
  setUpAll(useTestFonts);

  group('redirect and entry', () {
    Future<Harness> harness({Map<String, String>? stored}) async {
      final h = Harness(handler: (r) async => json({}, 404), store: MemoryKeyValueStore(stored), biometrics: FakeBiometrics(available: false));
      await h.session.restore();
      return h;
    }

    test('a remembered side starts at the demo list when the flag is on, the real screen when off', () async {
      final staff = await harness(stored: {'remembered_side': 'staff'});
      final candidate = await harness(stored: {'remembered_side': 'candidate'});
      expect(appRedirect(staff.session, Uri.parse('/'), demo: true), Routes.demoStaff);
      expect(appRedirect(candidate.session, Uri.parse('/'), demo: true), Routes.demoCandidateAgency);
      expect(appRedirect(staff.session, Uri.parse('/'), demo: false), Routes.staffSignIn);
      expect(appRedirect(candidate.session, Uri.parse('/'), demo: false), Routes.candidateAgency);
    });

    test('the demo routes need no session and the real entries lead to them (and back with the flag off)', () async {
      final h = await harness();
      expect(appRedirect(h.session, Uri.parse(Routes.demoStaff), demo: true), isNull);
      expect(appRedirect(h.session, Uri.parse(Routes.demoCandidateAgency), demo: true), isNull);
      expect(appRedirect(h.session, Uri.parse(Routes.demoCandidateAccountsFor(slug: 'x')), demo: true), isNull);
      expect(appRedirect(h.session, Uri.parse(Routes.staffSignIn), demo: true), Routes.demoStaff);
      expect(appRedirect(h.session, Uri.parse(Routes.candidateAgencyAdd), demo: true), Routes.demoCandidateAgencyAdd);
      expect(appRedirect(h.session, Uri.parse(Routes.demoStaff), demo: false), Routes.staffSignIn);
      expect(appRedirect(h.session, Uri.parse(Routes.demoCandidateAgency), demo: false), Routes.candidateAgency);
    });

    test('a signed-in recruiter has nothing to do on the demo list', () async {
      final h = await harness(stored: {'staff_refresh': 'acme.r'});
      expect(h.session.activeSide, AppSide.staff);
      expect(appRedirect(h.session, Uri.parse(Routes.demoStaff), demo: true), Routes.today);
    });
  });

  group('recruiter demo list', () {
    Future<void> openList(WidgetTester tester) async {
      await tester.tap(find.byKey(const Key('choose-staff')));
      await tester.pumpAndSettle();
    }

    testWidgets('welcome opens the list: names, roles and titles by agency, no emails or passwords, no real fields', (tester) async {
      await _pump(tester);
      await openList(tester);
      expect(find.text('Choose a demo recruiter'), findsOneWidget);
      expect(find.text('BRIGHTWATER ANALYTICS'), findsOneWidget);
      expect(find.text('CEDAR GROVE HEALTH'), findsOneWidget);
      final riley = find.byKey(const Key('demo-user-riley.chen'));
      await tester.ensureVisible(riley);
      expect(find.descendant(of: riley, matching: find.text('Riley Chen')), findsOneWidget);
      expect(find.descendant(of: riley, matching: find.text('Recruiter')), findsOneWidget);
      expect(find.descendant(of: riley, matching: find.text('Senior Recruiter')), findsOneWidget);
      for (final (key, role) in [
        ('demo-user-alex.morgan', 'Admin'),
        ('demo-user-priya.raman', 'Hiring manager'),
        ('demo-user-marcus.lee', 'Interviewer'),
        ('demo-user-rosa.alvarez', 'Interviewer'),
        ('demo-user-helen.brooks', 'Admin'),
      ]) {
        final tile = find.byKey(Key(key));
        await tester.ensureVisible(tile);
        expect(find.descendant(of: tile, matching: find.text(role)), findsOneWidget, reason: key);
      }
      expect(find.byKey(const Key('demo-user-jamie.ortiz')), findsNothing, reason: 'deactivated users are not listed');
      expect(find.textContaining('@'), findsNothing);
      expect(find.textContaining('test123456'), findsNothing);
      expect(find.byKey(const Key('staff-email')), findsNothing);
      expect(find.text('Recruiter sign-in'), findsNothing);
    });

    testWidgets('recruiters come first within an agency', (tester) async {
      await _pump(tester);
      await openList(tester);
      double top(String key) => tester.getTopLeft(find.byKey(Key(key))).dy;
      expect(top('demo-user-riley.chen'), lessThan(top('demo-user-alex.morgan')));
      expect(top('demo-user-alex.morgan'), lessThan(top('demo-user-priya.raman')));
      expect(top('demo-user-priya.raman'), lessThan(top('demo-user-marcus.lee')));
    });

    testWidgets('tapping a person signs in with their email and the demo password, then opens the recruiter shell', (tester) async {
      final h = await _pump(tester);
      await openList(tester);
      final riley = find.byKey(const Key('demo-user-riley.chen'));
      await tester.ensureVisible(riley);
      await tester.tap(riley);
      await tester.pumpAndSettle();
      final login = jsonDecode(h.log.where('POST', 'auth/staff/login').single.body) as Map<String, dynamic>;
      expect(login['email'], 'riley.chen@brightwater.example');
      expect(login['password'], 'test123456');
      expect(_session(tester).activeSide, AppSide.staff);
      expect(_path(tester), Routes.today);
    });

    testWidgets('a Cedar Grove person signs in with the Cedar Grove domain', (tester) async {
      final h = await _pump(tester, handler: (r) async => r.url.path.endsWith('auth/staff/login') ? http.Response('', 401) : _demoServer(r));
      await openList(tester);
      final luis = find.byKey(const Key('demo-user-luis.ferreira'));
      await tester.ensureVisible(luis);
      await tester.tap(luis);
      await tester.pumpAndSettle();
      expect(jsonDecode(h.log.where('POST', 'auth/staff/login').single.body)['email'], 'luis.ferreira@cedargrove.example');
    });

    testWidgets('unseeded demo data shows a friendly error and keeps the list', (tester) async {
      await _pump(tester, handler: (r) => _demoServer(r, staffSeeded: false));
      await openList(tester);
      final riley = find.byKey(const Key('demo-user-riley.chen'));
      await tester.ensureVisible(riley);
      await tester.tap(riley);
      await tester.pumpAndSettle();
      expect(find.textContaining('Demo data not seeded on this server'), findsOneWidget);
      expect(find.byKey(const Key('demo-user-riley.chen')), findsOneWidget);
      expect(_session(tester).activeSide, isNull);
    });

    testWidgets('text scale 2 does not overflow and every tile is at least 48 tall', (tester) async {
      await _pump(tester, textScale: 2);
      await openList(tester);
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('demo-user-riley.chen'))).height, greaterThanOrEqualTo(48));
    });

    testWidgets('after sign-out the person lands on welcome and can pick again', (tester) async {
      await _pump(tester);
      await openList(tester);
      final riley = find.byKey(const Key('demo-user-riley.chen'));
      await tester.ensureVisible(riley);
      await tester.tap(riley);
      await tester.pumpAndSettle();
      await _session(tester).signOut(AppSide.staff);
      await tester.pumpAndSettle();
      expect(find.text("I'm a recruiter"), findsOneWidget);
      await openList(tester);
      expect(find.byKey(const Key('demo-user-riley.chen')), findsOneWidget);
    });

    testWidgets('a remembered recruiter side opens the list, and Switch returns to welcome', (tester) async {
      await _pump(tester, stored: {'remembered_side': 'staff'});
      expect(find.text('Choose a demo recruiter'), findsOneWidget);
      await tester.tap(find.text('Switch'));
      await tester.pumpAndSettle();
      expect(find.text("I'm a recruiter"), findsOneWidget);
    });
  });

  group('candidate demo flow', () {
    Future<void> openAgencies(WidgetTester tester) async {
      await tester.tap(find.byKey(const Key('choose-candidate')));
      await tester.pumpAndSettle();
    }

    testWidgets('agency list, then accounts from the server, then demo login with no email', (tester) async {
      final h = await _pump(tester);
      await openAgencies(tester);
      expect(find.text('Choose an agency'), findsOneWidget);
      expect(find.byKey(const Key('agency-search')), findsNothing);
      expect(find.byKey(const Key('demo-agency-brightwater-analytics')), findsOneWidget);
      expect(find.byKey(const Key('demo-agency-cedar-grove-health')), findsOneWidget);

      await tester.tap(find.byKey(const Key('demo-agency-cedar-grove-health')));
      await tester.pumpAndSettle();
      expect(h.log.where('GET', 'auth/candidate/demo-accounts').single.url.queryParameters['tenantSlug'], 'cedar-grove-health');
      expect(find.text('Cedar Grove Health'), findsOneWidget);
      expect(find.text('Nora Vance'), findsOneWidget);
      expect(find.text('Travel ICU nurse'), findsOneWidget);
      expect(find.byKey(const Key('demo-candidate-sam')), findsOneWidget);

      await tester.tap(find.byKey(const Key('demo-candidate-nora')));
      await tester.pumpAndSettle();
      final body = jsonDecode(h.log.where('POST', 'auth/candidate/demo-login').single.body) as Map<String, dynamic>;
      expect(body['tenantSlug'], 'cedar-grove-health');
      expect(body['key'], 'nora');
      expect(body['device'], isA<Map<String, dynamic>>());
      expect(h.log.where('POST', 'auth/candidate/request-link'), isEmpty);
      expect(_session(tester).activeSide, AppSide.candidate);
      expect(_session(tester).candidate!.tenantSlug, 'cedar-grove-health');
      expect(_path(tester), Routes.home);
    });

    testWidgets('a server with demo off answers 404: friendly message and a way back', (tester) async {
      await _pump(tester, handler: (r) => _demoServer(r, candidatesEnabled: false));
      await openAgencies(tester);
      await tester.tap(find.byKey(const Key('demo-agency-brightwater-analytics')));
      await tester.pumpAndSettle();
      expect(find.text('Demo sign-in is not enabled on this server'), findsOneWidget);
      expect(find.byKey(const Key('demo-candidate-nora')), findsNothing);
      await tester.tap(find.byKey(const Key('demo-back')));
      await tester.pumpAndSettle();
      expect(find.text('Choose an agency'), findsOneWidget);
    });

    testWidgets('a 404 from demo-login shows the same message and keeps the list', (tester) async {
      await _pump(tester, handler: (r) async => r.url.path.endsWith('demo-login') ? http.Response('', 404) : _demoServer(r));
      await openAgencies(tester);
      await tester.tap(find.byKey(const Key('demo-agency-brightwater-analytics')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('demo-candidate-nora')));
      await tester.pumpAndSettle();
      expect(find.text('Demo sign-in is not enabled on this server'), findsOneWidget);
      expect(find.byKey(const Key('demo-candidate-nora')), findsOneWidget);
      expect(_session(tester).activeSide, isNull);
    });

    testWidgets('text scale 2 does not overflow', (tester) async {
      await _pump(tester, textScale: 2);
      await openAgencies(tester);
      await tester.tap(find.byKey(const Key('demo-agency-brightwater-analytics')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('demo-candidate-nora'))).height, greaterThanOrEqualTo(48));
    });

    testWidgets('the Switch link returns to welcome from the agency list', (tester) async {
      await _pump(tester);
      await openAgencies(tester);
      await tester.tap(find.text('Switch'));
      await tester.pumpAndSettle();
      expect(find.text("I'm a healthcare professional"), findsOneWidget);
    });

    testWidgets('Add another agency uses the demo list and keeps the first agency signed in', (tester) async {
      final server = MultiServer();
      final h = await pumpCandidateApp(
        tester,
        handler: (r) async => await _demoOnly(r) ?? await server.call(r),
        stored: multiLegacy,
        demoLogin: true,
      );
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-agency')));
      await tester.pumpAndSettle();
      expect(find.text('Add another agency'), findsWidgets);
      expect(find.byKey(const Key('demo-agency-brightwater-analytics')), findsOneWidget);
      expect(find.byTooltip('Back'), findsOneWidget);
      expect(find.text('Switch'), findsNothing);

      await tester.tap(find.byKey(const Key('demo-agency-brightwater-analytics')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('demo-candidate-nora')));
      await tester.pumpAndSettle();
      final session = _session(tester);
      expect(session.candidateSessions.map((s) => s.tenantSlug), ['acme', 'brightwater-analytics']);
      expect(session.candidate!.tenantSlug, 'brightwater-analytics');
      expect(_path(tester), Routes.home);
      expect(h.log.where('POST', 'auth/logout'), isEmpty, reason: 'the first agency was never signed out');
    });
  });

  group('flag off', () {
    testWidgets('welcome opens the real staff sign-in and the agency search', (tester) async {
      await _pump(tester, demo: false);
      await tester.tap(find.byKey(const Key('choose-staff')));
      await tester.pumpAndSettle();
      expect(find.text('Recruiter sign-in'), findsOneWidget);
      expect(find.byKey(const Key('staff-email')), findsOneWidget);
      expect(find.byKey(const Key('demo-user-riley.chen')), findsNothing);
      await tester.tap(find.text('Switch'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('choose-candidate')));
      await tester.pumpAndSettle();
      expect(find.text('Find your agency'), findsOneWidget);
      expect(find.byKey(const Key('demo-agency-brightwater-analytics')), findsNothing);
    });

    testWidgets('the demo routes lead back to the real screens', (tester) async {
      await _pump(tester, demo: false);
      GoRouter.of(tester.element(find.byType(Navigator).first)).go(Routes.demoStaff);
      await tester.pumpAndSettle();
      expect(find.text('Recruiter sign-in'), findsOneWidget);
    });
  });
}

/// Only the demo-login answer (the multi-agency server answers the rest).
Future<http.Response?> _demoOnly(http.Request r) async {
  if (r.url.path.endsWith('auth/candidate/demo-accounts')) return json(_demoAccountsJson);
  if (r.url.path.endsWith('auth/candidate/demo-login')) {
    final slug = (jsonDecode(r.body) as Map<String, dynamic>)['tenantSlug'] as String;
    // Tokens named like an agency of the multi-agency fake server, so its other endpoints accept them.
    return json(_demoLoginJson(slug, 'Brightwater Analytics', tokenPrefix: 'beta'));
  }
  return null;
}
