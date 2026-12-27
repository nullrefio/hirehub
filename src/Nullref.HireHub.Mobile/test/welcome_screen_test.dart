import 'package:flutter/material.dart';
import 'package:flutter_svg/flutter_svg.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hirehub_mobile/core/session/session_service.dart';
import 'package:provider/provider.dart';
import 'package:hirehub_mobile/app/app.dart';
import 'package:hirehub_mobile/app/theme/app_tokens.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';

import 'helpers/fakes.dart';

Future<Harness> pumpApp(WidgetTester tester, {Map<String, String>? stored, FakeBiometrics? biometrics, bool demoLogin = false}) async {
  // A phone-sized surface (390 x 844 logical pixels), so lists and bars lay out as on a device.
  tester.view.physicalSize = const Size(1170, 2532);
  tester.view.devicePixelRatio = 3;
  addTearDown(tester.view.reset);
  final h = Harness(
    handler: fakeServer,
    store: MemoryKeyValueStore(stored),
    biometrics: biometrics ?? FakeBiometrics(available: false),
    demoLogin: demoLogin,
  );
  await tester.pumpWidget(HireHubApp(dependencies: h.dependencies()));
  await tester.pumpAndSettle();
  return h;
}

/// The session the running app uses (the app builds its own from the harness dependencies).
SessionService sessionOf(WidgetTester tester) => tester.element(find.byType(Navigator).first).read<SessionService>();

String currentLocation(WidgetTester tester) {
  final context = tester.element(find.byType(Navigator).first);
  return GoRouter.of(context).state.uri.toString();
}

void main() {
  setUpAll(useTestFonts);

  testWidgets('first launch shows the two big choices with the real logo', (tester) async {
    await pumpApp(tester);
    expect(find.text("I'm a healthcare professional"), findsOneWidget);
    expect(find.text("I'm a recruiter"), findsOneWidget);
    expect(find.text('Welcome to HireHub'), findsOneWidget);
    expect(find.byType(SvgPicture), findsWidgets, reason: 'the website logo asset is shown');
    expect(find.byType(FloatingActionButton), findsNothing);
  });

  testWidgets('choosing recruiter opens the staff sign-in and remembers the side', (tester) async {
    final h = await pumpApp(tester);
    await tester.tap(find.byKey(const Key('choose-staff')));
    await tester.pumpAndSettle();
    expect(find.text('Recruiter sign-in'), findsOneWidget);
    expect((h.store as MemoryKeyValueStore).values['remembered_side'], 'staff');
  });

  testWidgets('choosing healthcare professional opens the agency search', (tester) async {
    await pumpApp(tester);
    await tester.tap(find.byKey(const Key('choose-candidate')));
    await tester.pumpAndSettle();
    expect(find.text('Find your agency'), findsOneWidget);
  });

  testWidgets('the Switch link returns to welcome from either sign-in', (tester) async {
    await pumpApp(tester, stored: {'remembered_side': 'staff'});
    expect(find.text('Recruiter sign-in'), findsOneWidget, reason: 'a remembered side skips the welcome screen');
    await tester.tap(find.text('Switch'));
    await tester.pumpAndSettle();
    expect(find.text("I'm a recruiter"), findsOneWidget);
  });

  testWidgets('dark mode follows the system and uses the dark brand tokens', (tester) async {
    tester.platformDispatcher.platformBrightnessTestValue = Brightness.dark;
    addTearDown(tester.platformDispatcher.clearPlatformBrightnessTestValue);
    await pumpApp(tester);
    final context = tester.element(find.text('Welcome to HireHub'));
    expect(Theme.of(context).brightness, Brightness.dark);
    expect(context.tokens.bg, AppTokens.dark.bg);
    expect(Theme.of(context).scaffoldBackgroundColor, AppTokens.dark.bg);
  });

  testWidgets('light mode uses the light brand tokens', (tester) async {
    tester.platformDispatcher.platformBrightnessTestValue = Brightness.light;
    addTearDown(tester.platformDispatcher.clearPlatformBrightnessTestValue);
    await pumpApp(tester);
    final context = tester.element(find.text('Welcome to HireHub'));
    expect(context.tokens.bg, AppTokens.light.bg);
  });

  testWidgets('the theme override in settings wins over the system setting and is persisted', (tester) async {
    final h = await pumpApp(tester, stored: {'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
    await tester.tap(find.text('More'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Dark'));
    await tester.pumpAndSettle();
    final context = tester.element(find.text('APPEARANCE'));
    expect(Theme.of(context).brightness, Brightness.dark);
    expect((h.store as MemoryKeyValueStore).values['theme_mode'], 'dark');
  });
}
