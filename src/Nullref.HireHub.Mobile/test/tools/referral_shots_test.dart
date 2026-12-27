// Renders the referral screens to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/referral_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers/candidate_fakes.dart';
import '../helpers/recruiter_fakes.dart';
import '../helpers/referral_fakes.dart';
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

    Future<void> openReferrals(WidgetTester tester) async {
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('open-referrals')), 200, scrollable: find.byType(Scrollable).first);
      await tester.tap(find.byKey(const Key('open-referrals')));
      await tester.pumpAndSettle();
    }

    testWidgets('referrals list $mode', (tester) async {
      brightness(tester);
      final s = ReferralServer(referrals: [
        referralJson('r1', status: 'Hired', email: 'sam@example.com'),
        referralJson('r2', status: 'Applied', code: 'AAAABBBBCCCC'),
        referralJson('r3', status: 'Opened', jobId: null, jobTitle: null, code: 'DDDDEEEEFFFF'),
        referralJson('r4', status: 'Created', code: 'GGGGHHHHJJJJ', email: 'lee@example.com'),
        referralJson('r5', status: 'Expired', code: 'KKKKLLLLMMMM'),
      ]);
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await openReferrals(tester);
      await _shot(tester, dir!, 'referrals-list-$mode');
    }, skip: skip != false);

    testWidgets('referrals empty $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: ReferralServer().call, physicalHeight: 3000);
      await openReferrals(tester);
      await _shot(tester, dir!, 'referrals-empty-$mode');
    }, skip: skip != false);

    testWidgets('refer sheet $mode', (tester) async {
      brightness(tester);
      await pumpCandidateApp(tester, handler: ReferralServer().call, physicalHeight: 2532);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('job-match-j1')));
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byKey(const Key('refer-from-match')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('refer-from-match')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'refer-sheet-$mode', inside: find.byKey(const Key('refer-sheet')));
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'refer-sheet-ready-$mode', inside: find.byKey(const Key('refer-sheet')));
    }, skip: skip != false);

    testWidgets('recruiter card $mode', (tester) async {
      brightness(tester);
      final card = {
        ...candidateCardJson(),
        'referrals': [
          {'ticketId': 't1', 'jobTitle': 'ICU RN', 'referrerName': 'Nora Patel', 'status': 'Applied'},
        ],
      };
      await pumpRecruiterApp(tester, physicalHeight: 3000, handler: (r) async {
        final p = r.url.path;
        if (p.endsWith('recruiter/candidates')) {
          return json({'items': [{'id': 'c1', 'fullName': 'Alice Nurse', 'tags': [], 'applications': []}], 'page': 1, 'pageSize': 25, 'hasMore': false});
        }
        if (p.endsWith('/timeline')) return json({'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false});
        if (RegExp(r'recruiter/candidates/[^/]+$').hasMatch(p)) return json(card);
        return null;
      });
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'referral-recruiter-card-$mode');
    }, skip: skip != false);
  }
}
