// Renders the badge scan screens to PNG files for design review (light and dark): the candidate's My QR, the recruiter's Scan badge (camera,
// no camera, a problem) and the capture form filled from a badge.
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/badge_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/badge/badge_scanner.dart';

import '../helpers/badge_fakes.dart';
import '../helpers/candidate_fakes.dart';
import '../helpers/fakes.dart';
import '../helpers/recruiter_fakes.dart';

Future<void> _loadFont(String family, String path) async {
  final bytes = await File(path).readAsBytes();
  final loader = FontLoader(family)..addFont(Future.value(ByteData.sublistView(Uint8List.fromList(bytes))));
  await loader.load();
}

Future<void> _shot(WidgetTester tester, String dir, String name) async {
  await tester.runAsync(() async {
    final boundary = tester.renderObject<RenderRepaintBoundary>(find.byType(RepaintBoundary).first);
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

    Future<BadgeServer> openScan(WidgetTester tester, {ScannerIssue? issue, FakeBadgeScanner? scanner}) async {
      final s = BadgeServer();
      await pumpRecruiterApp(tester,
          handler: s.call, permissions: ['ViewCandidates', 'EditCandidates', 'ViewKanbanBoard', 'MoveTicketStage'], badgeScanner: scanner ?? FakeBadgeScanner(issue: issue), physicalHeight: 2532);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      return s;
    }

    testWidgets('my qr $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: QrServer().call, physicalHeight: 2532);
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('open-my-qr')), 200, scrollable: find.byType(Scrollable).first);
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('open-my-qr')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'my-qr-$mode');
    }, skip: skip != false);

    testWidgets('candidates tab $mode', (tester) async {
      brightness(tester);
      await openScan(tester);
      await _shot(tester, dir!, 'badge-candidates-tab-$mode');
    }, skip: skip != false);

    testWidgets('scan badge $mode', (tester) async {
      brightness(tester);
      await openScan(tester);
      await tester.tap(find.byKey(const Key('scan-badge')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'scan-badge-$mode');
    }, skip: skip != false);

    testWidgets('scan badge no camera $mode', (tester) async {
      brightness(tester);
      await openScan(tester, issue: ScannerIssue.permissionDenied);
      await tester.tap(find.byKey(const Key('scan-badge')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'scan-badge-nocamera-$mode');
    }, skip: skip != false);

    testWidgets('scan badge problem $mode', (tester) async {
      brightness(tester);
      final scanner = FakeBadgeScanner();
      final s = await openScan(tester, scanner: scanner);
      s.scanStatus = 404;
      await tester.tap(find.byKey(const Key('scan-badge')));
      await tester.pumpAndSettle();
      scanner.emit('https://hirehub.cc/app/badge/K7M2QX3TB4NC');
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'scan-badge-problem-$mode');
    }, skip: skip != false);

    testWidgets('capture from badge $mode', (tester) async {
      brightness(tester);
      final scanner = FakeBadgeScanner();
      final s = await openScan(tester, scanner: scanner);
      s.searchable = [];
      await tester.tap(find.byKey(const Key('scan-badge')));
      await tester.pumpAndSettle();
      scanner.emit('BEGIN:VCARD\nN:Okafor;Maya\nTEL:+1 214 555 0100\nEMAIL:maya@example.com\nEND:VCARD');
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'capture-from-badge-$mode');
    }, skip: skip != false);
  }
}
