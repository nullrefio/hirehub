// Renders the multi-agency screens (switcher, sheet, Profile agencies, add flow, switch prompt) to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/agency_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers/candidate_fakes.dart';
import 'package:hirehub_mobile/app/routing/navigation_coordinator.dart';
import 'package:hirehub_mobile/core/deeplink/deep_link.dart';
import 'package:provider/provider.dart';

import '../helpers/multi_agency_fakes.dart';
import '../helpers/fakes.dart';

Future<void> _loadFont(String family, String path) async {
  final bytes = await File(path).readAsBytes();
  final loader = FontLoader(family)..addFont(Future.value(ByteData.sublistView(Uint8List.fromList(bytes))));
  await loader.load();
}

Future<void> _shot(WidgetTester tester, String dir, String name, {Finder? inside}) async {
  await tester.runAsync(() async {
    final boundary = tester.renderObject<RenderRepaintBoundary>(inside == null ? find.byType(RepaintBoundary).first : find.ancestor(of: inside, matching: find.byType(RepaintBoundary)).last);
    final image = await boundary.toImage(pixelRatio: 1);
    final data = await image.toByteData(format: ui.ImageByteFormat.png);
    await File('$dir/$name.png').writeAsBytes(data!.buffer.asUint8List());
  });
}

void main() {
  final dir = Platform.environment['HIREHUB_SHOTS_DIR'];
  final font = Platform.environment['HIREHUB_GEIST_TTF'];
  final skip = dir == null ? 'set HIREHUB_SHOTS_DIR to render screenshots' : false;

  setUpAll(() async {
    useTestFonts();
    if (dir == null) return;
    Directory(dir).createSync(recursive: true);
    if (font != null && File(font).existsSync()) {
      for (final family in ['Geist', 'Geist Mono', 'Bricolage Grotesque']) {
        await _loadFont(family, font);
      }
    }
    final sdk = Platform.environment['FLUTTER_ROOT'] ?? '${Platform.environment['HOME']}/flutter';
    final icons = '$sdk/bin/cache/artifacts/material_fonts/MaterialIcons-Regular.otf';
    if (File(icons).existsSync()) await _loadFont('MaterialIcons', icons);
  });

  for (final dark in [false, true]) {
    final mode = dark ? 'dark' : 'light';

    void brightness(WidgetTester tester) {
      tester.platformDispatcher.platformBrightnessTestValue = dark ? Brightness.dark : Brightness.light;
      addTearDown(tester.platformDispatcher.clearAllTestValues);
    }

    Future<void> pump(WidgetTester tester, {double height = 2532}) =>
        pumpCandidateApp(tester, handler: MultiServer().call, stored: multiTwoAgencies, physicalHeight: height);

    testWidgets('home with the agency pill $mode', (tester) async {
      brightness(tester);
      await pump(tester);
      await _shot(tester, dir!, 'agency-home-$mode');
    }, skip: skip != false);

    testWidgets('switcher sheet $mode', (tester) async {
      brightness(tester);
      await pump(tester);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'agency-sheet-$mode');
    }, skip: skip != false);

    testWidgets('profile agencies $mode', (tester) async {
      brightness(tester);
      await pump(tester, height: 3200);
      await tapTab(tester, 'Profile');
      await _shot(tester, dir!, 'agency-profile-$mode');
    }, skip: skip != false);

    testWidgets('add another agency $mode', (tester) async {
      brightness(tester);
      await pump(tester);
      await tester.tap(find.byKey(const Key('agency-switcher')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-agency')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('agency-search')), 'ga');
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'agency-add-$mode');
      await tester.tap(find.text('Gamma Care'));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'agency-add-email-$mode');
    }, skip: skip != false);

    testWidgets('push for another agency $mode', (tester) async {
      brightness(tester);
      await pump(tester);
      final c = tester.element(find.byType(Navigator).first).read<NavigationCoordinator>();
      final opened = c.openNotificationRoute(routeWithTenant('/candidate/applications/a1', 'beta'));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'agency-switch-prompt-$mode', inside: find.text('This is for Beta Health'));
      await tester.tap(find.text('Not now'));
      await tester.pumpAndSettle();
      await opened;
    }, skip: skip != false);
  }
}
