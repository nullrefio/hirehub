// Renders the availability and checklist screens to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/availability_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers/candidate_fakes.dart';
import '../helpers/availability_fakes.dart';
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

    testWidgets('home card $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: AvailabilityServer(availability: availabilityJson(stale: true, days: 45)).call, physicalHeight: 2400);
      await _shot(tester, dir!, 'availability-home-$mode');
    }, skip: skip != false);

    testWidgets('screen $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: AvailabilityServer(availability: availabilityJson(stale: true, days: 45)).call, physicalHeight: 3600);
      await tapTab(tester, 'Profile');
      await tester.tap(find.byKey(const Key('open-availability')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'availability-screen-$mode');
    }, skip: skip != false);

    testWidgets('screen empty with errors $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: AvailabilityServer().call, physicalHeight: 3600);
      await tapTab(tester, 'Profile');
      await tester.tap(find.byKey(const Key('open-availability')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('weeks-min')), '30');
      await tester.enterText(find.byKey(const Key('weeks-max')), '20');
      await tester.enterText(find.byKey(const Key('rate')), '55');
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'availability-screen-empty-$mode');
    }, skip: skip != false);

    testWidgets('checklist $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: AvailabilityServer().call, physicalHeight: 3800);
      await tester.tap(find.byKey(const Key('application-a1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'application-checklist-$mode');
    }, skip: skip != false);

    testWidgets('recruiter card $mode', (tester) async {
      brightness(tester);
      final card = {
        ...candidateCardJson(),
        'availability': availabilityJson(stale: true, days: 45),
        'checklists': [
          {'ticketId': 't1', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'checklist': checklistJson()},
        ],
      };
      await pumpRecruiterApp(tester, physicalHeight: 3800, handler: (r) async {
        final p = r.url.path;
        if (p.endsWith('recruiter/candidates')) {
          return json({
            'items': [
              {'id': 'c1', 'fullName': 'Alice Nurse', 'tags': [], 'applications': []},
            ],
            'page': 1,
            'pageSize': 25,
            'hasMore': false,
          });
        }
        if (p.endsWith('recruiter/candidates/c1')) return json(card);
        if (p.endsWith('recruiter/candidates/c1/timeline')) return json(timelinePage([]));
        return null;
      });
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'recruiter-card-availability-$mode');
    }, skip: skip != false);
  }
}
