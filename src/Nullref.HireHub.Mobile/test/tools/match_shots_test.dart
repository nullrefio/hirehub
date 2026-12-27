// Renders the job matches and event CV capture screens to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/match_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers/candidate_fakes.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import '../capture_cv_test.dart' show CaptureServer, draftJson;
import '../helpers/credential_fakes.dart';
import '../helpers/job_match_fakes.dart';
import '../helpers/recruiter_fakes.dart';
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

    void brightness(WidgetTester tester) {
      tester.platformDispatcher.platformBrightnessTestValue = dark ? Brightness.dark : Brightness.light;
      addTearDown(tester.platformDispatcher.clearAllTestValues);
    }

    testWidgets('home matches $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: JobMatchServer().call, physicalHeight: 3000);
      await _shot(tester, dir!, 'matches-home-$mode');
    }, skip: skip != false);

    testWidgets('home setup prompt $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: JobMatchServer(hasAvailability: false).call, physicalHeight: 2000);
      await _shot(tester, dir!, 'matches-home-setup-$mode');
    }, skip: skip != false);

    testWidgets('screen $mode', (tester) async {
      brightness(tester);
      final s = JobMatchServer(matches: [
        matchJson('j1', 'ICU RN, nights', interested: true, applicationId: 'a1'),
        matchJson('j2', 'Telemetry RN', reasons: const ['Preferred state: TX', 'Meets your pay'], score: 60, min: 55, max: 55),
        matchJson('j3', 'ER Nurse', reasons: const [], score: 40, min: null, max: null, period: null),
      ]);
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 2400);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'matches-screen-$mode');
    }, skip: skip != false);

    testWidgets('screen empty $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: JobMatchServer(hasAvailability: false).call, physicalHeight: 2000);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'matches-empty-$mode');
    }, skip: skip != false);

    testWidgets('details sheet $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: JobMatchServer().call, physicalHeight: 2600);
      await tester.tap(find.byKey(const Key('job-match-j1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'matches-sheet-$mode');
    }, skip: skip != false);

    testWidgets('details sheet resume required $mode', (tester) async {
      brightness(tester);
      final s = JobMatchServer()..interestFailure = (422, 'resume_required', 'A resume is needed.');
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 2600);
      await tester.tap(find.byKey(const Key('job-match-j1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('interest-button')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('interest-send')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'matches-sheet-422-$mode');
    }, skip: skip != false);

    testWidgets('details sheet success $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: JobMatchServer().call, physicalHeight: 2600);
      await tester.tap(find.byKey(const Key('job-match-j1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('interest-button')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('interest-send')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'matches-sheet-done-$mode');
    }, skip: skip != false);

    Future<CaptureServer> openCapture(WidgetTester tester, {Map<String, dynamic>? draft}) async {
      final s = CaptureServer();
      if (draft != null) s.draft = draft;
      final capture = FakeCapture(cameraAvailable: true)..photo = CapturedFile(name: 'cv.jpg', bytes: jpegBytes(), mimeType: 'image/jpeg');
      await pumpRecruiterApp(tester, handler: s.call, permissions: ['ViewCandidates', 'EditCandidates', 'ViewKanbanBoard'], documentCapture: capture, physicalHeight: 2800);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      return s;
    }

    testWidgets('candidates tab with Capture CV $mode', (tester) async {
      brightness(tester);
      await openCapture(tester);
      await _shot(tester, dir!, 'capture-tab-$mode');
    }, skip: skip != false);

    testWidgets('capture step with a page $mode', (tester) async {
      brightness(tester);
      await openCapture(tester);
      await tester.tap(find.byKey(const Key('capture-cv')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-photo')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'capture-step-$mode');
    }, skip: skip != false);

    testWidgets('review with duplicate $mode', (tester) async {
      brightness(tester);
      await openCapture(tester, draft: draftJson(duplicate: {'candidateId': 'c9', 'fullName': 'Maya Already'}));
      await tester.tap(find.byKey(const Key('capture-cv')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-photo')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-read')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'capture-review-dup-$mode');
    }, skip: skip != false);

    testWidgets('review clean $mode', (tester) async {
      brightness(tester);
      await openCapture(tester);
      await tester.tap(find.byKey(const Key('capture-cv')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-photo')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-read')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'capture-review-$mode');
    }, skip: skip != false);

    testWidgets('done $mode', (tester) async {
      brightness(tester);
      await openCapture(tester);
      await tester.tap(find.byKey(const Key('capture-cv')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-photo')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-read')));
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'capture-done-$mode');
    }, skip: skip != false);
  }
}
