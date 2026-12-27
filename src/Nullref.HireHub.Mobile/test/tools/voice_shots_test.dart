// Renders the voice note sheet to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/voice_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import 'package:hirehub_mobile/core/speech/speech_engine.dart' show SpeechAvailability;

import '../helpers/fakes.dart';
import '../helpers/recruiter_fakes.dart';
import '../helpers/speech_fakes.dart';
import '../recruiter_screens_test.dart' show Server;

Future<void> _loadFont(String family, String path) async {
  final bytes = await File(path).readAsBytes();
  final loader = FontLoader(family)..addFont(Future.value(ByteData.sublistView(Uint8List.fromList(bytes))));
  await loader.load();
}

Future<void> _shot(WidgetTester tester, String dir, String name) async {
  await tester.runAsync(() async {
    final boundary = tester.renderObject<RenderRepaintBoundary>(find.ancestor(of: find.byKey(const Key('quick-note-sheet')), matching: find.byType(RepaintBoundary)).first);
    final image = await boundary.toImage(pixelRatio: 1.5);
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

    Future<FakeSpeechEngine> openSheet(WidgetTester tester, {SpeechAvailability availability = SpeechAvailability.available}) async {
      tester.platformDispatcher.platformBrightnessTestValue = dark ? Brightness.dark : Brightness.light;
      addTearDown(tester.platformDispatcher.clearAllTestValues);
      final engine = FakeSpeechEngine(availability: availability);
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, speechEngine: engine, physicalHeight: 2400);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-note-appbar')));
      await tester.pumpAndSettle();
      return engine;
    }

    testWidgets('note sheet idle $mode', (tester) async {
      await openSheet(tester);
      await _shot(tester, dir!, 'voice-idle-$mode');
    }, skip: skip != false);

    testWidgets('note sheet listening $mode', (tester) async {
      final engine = await openSheet(tester);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('Maria is free from the first of March and prefers night shifts in Rome');
      await tester.pump(const Duration(milliseconds: 400));
      await _shot(tester, dir!, 'voice-listening-$mode');
    }, skip: skip != false);

    testWidgets('note sheet edit after dictation $mode', (tester) async {
      final engine = await openSheet(tester);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('Maria is free from the first of March and prefers night shifts in Rome', isFinal: true);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'voice-edit-$mode');
    }, skip: skip != false);

    testWidgets('note sheet permission denied $mode', (tester) async {
      await openSheet(tester, availability: SpeechAvailability.denied);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'voice-denied-$mode');
    }, skip: skip != false);
  }
}
