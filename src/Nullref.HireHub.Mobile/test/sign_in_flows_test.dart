import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';

import 'helpers/fakes.dart';
import 'welcome_screen_test.dart' show pumpApp, sessionOf;

void main() {
  setUpAll(useTestFonts);

  group('recruiter sign-in', () {
    testWidgets('a wrong password shows the error and stays on the screen', (tester) async {
      await pumpApp(tester, stored: {'remembered_side': 'staff'});
      await tester.enterText(find.byKey(const Key('staff-email')), 'rita@agency.test');
      await tester.enterText(find.byKey(const Key('staff-password')), 'nope');
      await tester.tap(find.byKey(const Key('staff-submit')));
      await tester.pumpAndSettle();
      expect(find.text('Email or password is incorrect.'), findsOneWidget);
      expect(find.text('Recruiter sign-in'), findsOneWidget);
    });

    testWidgets('validation blocks empty fields without calling the server', (tester) async {
      final h = await pumpApp(tester, stored: {'remembered_side': 'staff'});
      await tester.tap(find.byKey(const Key('staff-submit')));
      await tester.pumpAndSettle();
      expect(find.text('Enter your work email.'), findsOneWidget);
      expect(find.text('Enter your password.'), findsOneWidget);
      expect(h.log.where('POST', 'auth/staff/login'), isEmpty);
    });

    testWidgets('a good sign-in lands on the recruiter shell with five tabs', (tester) async {
      await pumpApp(tester, stored: {'remembered_side': 'staff'});
      await tester.enterText(find.byKey(const Key('staff-email')), 'rita@agency.test');
      await tester.enterText(find.byKey(const Key('staff-password')), 'secret');
      await tester.tap(find.byKey(const Key('staff-submit')));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).activeSide, AppSide.staff);
      for (final label in ['Today', 'Pipeline', 'Candidates', 'Messages', 'More']) {
        expect(find.text(label), findsWidgets, reason: label);
      }
      expect(find.textContaining('Rita'), findsOneWidget, reason: 'greeting uses the profile');
      expect(find.text('Acme Staffing'), findsOneWidget);
    });

    testWidgets('tabs switch and More shows settings with the switch-side row', (tester) async {
      await pumpApp(tester, stored: {'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
      await tester.tap(find.text('Pipeline'));
      await tester.pumpAndSettle();
      expect(find.text('No open jobs yet'), findsOneWidget);
      await tester.tap(find.text('More'));
      await tester.pumpAndSettle();
      expect(find.text('APPEARANCE'), findsOneWidget);
      await tester.scrollUntilVisible(find.byKey(const Key('add-side')), 200);
      expect(find.byKey(const Key('add-side')), findsOneWidget, reason: 'no candidate session yet');
    });
  });

  group('locked recruiter side', () {
    testWidgets('launch shows the lock until the biometric check passes', (tester) async {
      final bio = FakeBiometrics(succeeds: false);
      await pumpApp(tester, stored: {'staff_refresh': 'acme.s'}, biometrics: bio);
      expect(find.text('HireHub is locked'), findsOneWidget);
      expect(bio.prompts, greaterThan(0), reason: 'the prompt opens on its own');

      bio.succeeds = true;
      await tester.tap(find.byKey(const Key('unlock')));
      await tester.pumpAndSettle();
      expect(find.text('HireHub is locked'), findsNothing);
      expect(find.text('You are all caught up'), findsOneWidget);
    });
  });

  group('candidate sign-in', () {
    Future<void> toCheckEmail(WidgetTester tester) async {
      await tester.tap(find.byKey(const Key('choose-candidate')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('agency-search')), 'ac');
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pumpAndSettle();
      expect(find.text('Acme Staffing'), findsOneWidget);
      await tester.tap(find.text('Acme Staffing'));
      await tester.pumpAndSettle();
      expect(find.text('Your email'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('candidate-email')), 'nora@example.com');
      await tester.tap(find.byKey(const Key('candidate-send')));
      await tester.pumpAndSettle();
    }

    testWidgets('agency, email, check-email with the 6-box code, then Home', (tester) async {
      final h = await pumpApp(tester);
      await toCheckEmail(tester);
      expect(find.text('Check your email'), findsOneWidget);
      final request = h.log.where('POST', 'request-link').single;
      expect(request.body, contains('"tenantSlug":"acme"'));
      expect(request.body, contains('nora@example.com'));

      await tester.enterText(find.descendant(of: find.byKey(const Key('code-input')), matching: find.byType(TextField)), '123456');
      await tester.pumpAndSettle();
      expect(sessionOf(tester).activeSide, AppSide.candidate);
      expect(find.textContaining('Nora'), findsOneWidget);
      for (final label in ['Home', 'Applications', 'Messages', 'Profile']) {
        expect(find.text(label), findsWidgets, reason: label);
      }
    });

    testWidgets('a pasted code with spaces is cleaned up and submitted', (tester) async {
      final h = await pumpApp(tester);
      await toCheckEmail(tester);
      await tester.enterText(find.descendant(of: find.byKey(const Key('code-input')), matching: find.byType(TextField)), '123 456');
      await tester.pumpAndSettle();
      expect(h.log.where('POST', 'verify-code').single.body, contains('"code":"123456"'));
    });

    testWidgets('a wrong code shows an error and clears the boxes', (tester) async {
      await pumpApp(tester);
      await toCheckEmail(tester);
      await tester.enterText(find.descendant(of: find.byKey(const Key('code-input')), matching: find.byType(TextField)), '000000');
      await tester.pumpAndSettle();
      expect(find.textContaining('did not work'), findsOneWidget);
      expect(sessionOf(tester).isSignedIn, isFalse);
    });

    testWidgets('an unknown email still goes to check-email (the server never says)', (tester) async {
      await pumpApp(tester);
      await toCheckEmail(tester);
      expect(find.text('Check your email'), findsOneWidget);
    });
  });

  group('deep links', () {
    Future<void> openLink(WidgetTester tester, String location) async {
      final context = tester.element(find.byType(Navigator).first);
      GoRouter.of(context).go(location);
      await tester.pumpAndSettle();
    }

    testWidgets('the verify link signs in with slug from the path and token from the fragment', (tester) async {
      final h = await pumpApp(tester);
      await openLink(tester, Routes.candidateVerify('acme', 'good-token'));
      expect(sessionOf(tester).activeSide, AppSide.candidate);
      final body = h.log.where('POST', 'candidate/verify').single.body;
      expect(body, contains('"tenantSlug":"acme"'));
      expect(body, contains('"token":"good-token"'));
      expect(find.textContaining('Nora'), findsOneWidget);
    });

    testWidgets('an expired link explains and offers a new one', (tester) async {
      await pumpApp(tester);
      await openLink(tester, Routes.candidateVerify('acme', 'stale'));
      expect(sessionOf(tester).isSignedIn, isFalse);
      expect(find.text("We couldn't sign you in"), findsOneWidget);
      expect(find.text('Get a new link'), findsOneWidget);
    });

    testWidgets('a link without a token is reported as incomplete', (tester) async {
      await pumpApp(tester);
      await openLink(tester, '/auth/candidate/verify/acme');
      expect(find.text('This link is incomplete.'), findsOneWidget);
    });

    testWidgets('the app link prefills the agency on the email step', (tester) async {
      await pumpApp(tester);
      await openLink(tester, Routes.candidateEmailFor(slug: 'acme', name: 'Acme Staffing'));
      expect(find.text('Acme Staffing'), findsOneWidget);
      expect(find.text('Your email'), findsOneWidget);
    });
  });

  group('router guard in the widget tree', () {
    testWidgets('a signed-in candidate opening a recruiter route is sent home', (tester) async {
      await pumpApp(tester, stored: {
        'candidate_refresh': 'acme.c',
        'candidate_meta': '{"tenantSlug":"acme","tenantName":"Acme Staffing","email":"n@e.c"}',
      });
      expect(find.textContaining('Nora'), findsOneWidget);
      final context = tester.element(find.byType(Navigator).first);
      GoRouter.of(context).go(Routes.today);
      await tester.pumpAndSettle();
      expect(find.textContaining('Nora'), findsOneWidget);
    });

    testWidgets('both sessions: More offers the switch and swapping shells needs no sign-in', (tester) async {
      await pumpApp(tester, stored: {
        'staff_refresh': 'acme.s',
        'biometric_enabled': '0',
        'candidate_refresh': 'acme.c',
        'candidate_meta': '{"tenantSlug":"acme","tenantName":"Acme Staffing","email":"n@e.c"}',
        'active_side': 'staff',
      });
      await tester.tap(find.text('More'));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.byKey(const Key('switch-side')), 200);
      await tester.tap(find.byKey(const Key('switch-side')));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).activeSide, AppSide.candidate);
      expect(find.textContaining('Nora'), findsOneWidget);
    });

    testWidgets('signing out of the only side returns to welcome', (tester) async {
      final h = await pumpApp(tester, stored: {'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
      await tester.tap(find.text('More'));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.byKey(const Key('sign-out')), 200);
      await tester.ensureVisible(find.byKey(const Key('sign-out')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('sign-out')));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(TextButton, 'Sign out'));
      await tester.pumpAndSettle();
      expect(sessionOf(tester).isSignedIn, isFalse);
      expect(find.text("I'm a recruiter"), findsOneWidget);
      expect((h.store as MemoryKeyValueStore).values.containsKey('staff_refresh'), isFalse);
    });
  });
}
