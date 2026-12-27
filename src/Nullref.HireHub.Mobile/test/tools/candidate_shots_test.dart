// Renders the candidate screens to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/candidate_shots_test.dart
// One TTF stands in for the three brand families and the Material icon font comes from the Flutter
// SDK, so the pictures show real glyphs, not boxes.
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers/candidate_fakes.dart';
import '../helpers/fakes.dart';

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

    CandidateServer server() {
      final now = DateTime.now().toUtc();
      String ago(Duration d) => now.subtract(d).toIso8601String();
      return CandidateServer()
        ..home = homeJson(
          attention: [attentionJson('ScheduleInterview', 'so1', job: 'ICU RN, Mercy Hospital'), attentionJson('RespondToOffer', 'of1', ticket: 'a2', job: 'Travel RN, Telemetry')],
          active: [
            applicationJson(job: 'ICU RN', pending: [pendingJson('ScheduleInterview', 'so1')], updated: ago(const Duration(hours: 5))),
            applicationJson(id: 'a2', job: 'Travel RN, Telemetry', facility: 'St. Luke\'s Medical Center', location: 'Austin, TX', stage: 'Offer', pending: [pendingJson('RespondToOffer', 'of1')], updated: ago(const Duration(days: 1))),
            applicationJson(id: 'a4', job: 'ER Nurse', facility: 'Baylor Scott & White', location: 'Houston, TX', stage: 'Application received', updated: ago(const Duration(days: 3))),
          ],
        )
        ..conversations = [
          conversationItemJson(unread: 2, preview: 'Can you do Tuesday at 2pm for the interview?', at: ago(const Duration(minutes: 40))),
          conversationItemJson(id: 'cv2', ticket: 'a2', job: 'Travel RN, Telemetry', subject: 'Offer details', preview: 'Congratulations again, the paperwork is attached.', at: ago(const Duration(days: 1))),
          conversationItemJson(id: 'cv3', ticket: 'a4', job: 'ER Nurse', subject: 'Welcome', preview: 'Thanks for applying, we will review your CV.', at: ago(const Duration(days: 6))),
        ];
    }

    Future<CandidateServer> pump(WidgetTester tester, {CandidateServer? s, double height = 2532}) async {
      tester.platformDispatcher.platformBrightnessTestValue = dark ? Brightness.dark : Brightness.light;
      addTearDown(tester.platformDispatcher.clearAllTestValues);
      final srv = s ?? server();
      await pumpCandidateApp(tester, handler: srv.call, physicalHeight: height);
      return srv;
    }

    testWidgets('home $mode', (tester) async {
      await pump(tester);
      await _shot(tester, dir!, 'candidate-home-$mode');
    }, skip: skip != false);

    testWidgets('application detail $mode', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('application-a1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'candidate-application-$mode');
    }, skip: skip != false);

    testWidgets('slot picker $mode', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('attention-so1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('slot-s2')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'candidate-slots-$mode');
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'candidate-booked-$mode');
    }, skip: skip != false);

    testWidgets('offer $mode', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('attention-of1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'candidate-offer-$mode');
      await tester.tap(find.byKey(const Key('offer-accept')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('sign-name')), 'Nora Nightingale');
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'candidate-sign-$mode');
    }, skip: skip != false);

    testWidgets('messages $mode', (tester) async {
      final s = await pump(tester);
      s.thread = threadJson(messages: [
        chatMessageJson('m1', 'Hi Nora, thanks for applying to the ICU RN role at Mercy Hospital.', at: '2026-09-30T10:00:00Z'),
        chatMessageJson('m2', 'Thank you! Is the position on nights only?', mine: true, at: '2026-09-30T10:20:00Z'),
        chatMessageJson('m3', 'It is 12-hour shifts, three nights a week.', at: '2026-09-30T10:25:00Z'),
        chatMessageJson('m4', 'Can you do Tuesday at 2pm for the interview?', at: '2026-10-01T08:00:00Z'),
      ]);
      await tapTab(tester, 'Messages');
      await _shot(tester, dir!, 'candidate-messages-$mode');
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'candidate-thread-$mode');
    }, skip: skip != false);

    testWidgets('profile $mode', (tester) async {
      await pump(tester, height: 3000);
      await tapTab(tester, 'Profile');
      await _shot(tester, dir!, 'candidate-profile-$mode');
    }, skip: skip != false);
  }
}
