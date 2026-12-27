// Renders the recruiter screens to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/geist.ttf flutter test test/tools/recruiter_shots_test.dart
// The brand fonts are loaded from HIREHUB_GEIST_TTF (one TTF stands in for all three families) and
// the Material icon font from the Flutter SDK, so the pictures show real glyphs, not boxes.
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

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
  final geist = Platform.environment['HIREHUB_GEIST_TTF'];
  final skip = dir == null ? 'set HIREHUB_SHOTS_DIR to render screenshots' : false;

  setUpAll(() async {
    useTestFonts();
    if (dir == null) return;
    Directory(dir).createSync(recursive: true);
    if (geist != null && File(geist).existsSync()) {
      for (final family in ['Geist', 'Geist Mono', 'Bricolage Grotesque']) {
        await _loadFont(family, geist);
      }
    }
    final sdk = Platform.environment['FLUTTER_ROOT'] ?? '${Platform.environment['HOME']}/flutter';
    final icons = '$sdk/bin/cache/artifacts/material_fonts/MaterialIcons-Regular.otf';
    if (File(icons).existsSync()) await _loadFont('MaterialIcons', icons);
  });

  for (final dark in [false, true]) {
    final mode = dark ? 'dark' : 'light';

    Future<void> pump(WidgetTester tester, Future<dynamic> Function(dynamic r) handler) async {
      tester.platformDispatcher.platformBrightnessTestValue = dark ? Brightness.dark : Brightness.light;
      addTearDown(tester.platformDispatcher.clearAllTestValues);
      await pumpRecruiterApp(tester, handler: (r) async => await handler(r) as dynamic);
    }

    Future<dynamic> server(dynamic r) async {
      final p = r.url.path as String;
      if (p.endsWith('recruiter/today')) {
        return json(todayJson(
          offerApprovals: [
            {'offerId': 'o1', 'ticketId': 't9', 'candidateId': 'c9', 'candidateName': 'Maya Okafor', 'jobId': 'job1', 'jobTitle': 'ICU RN, Mercy Hospital', 'compensationAmount': 2250, 'compensationCurrency': 'USD', 'startDate': '2026-11-01T00:00:00Z', 'submittedAt': DateTime.now().subtract(const Duration(hours: 3)).toUtc().toIso8601String()},
          ],
          scorecardsOwed: [
            {'interviewPanelId': 'p1', 'ticketId': 't8', 'candidateId': 'c8', 'candidateName': 'Daniel Reyes', 'jobId': 'job1', 'jobTitle': 'Travel RN, Telemetry', 'interviewEndedAt': DateTime.now().subtract(const Duration(hours: 20)).toUtc().toIso8601String()},
          ],
          interviewsToday: [
            {'interviewPanelId': 'p2', 'ticketId': 't7', 'candidateId': 'c7', 'candidateName': 'Priya Nair', 'jobId': 'job1', 'jobTitle': 'ER Nurse', 'scheduledStart': '2026-10-01T14:00:00Z', 'scheduledEnd': '2026-10-01T14:45:00Z', 'location': 'Video call'},
          ],
          newApplicants: [ticketJson(name: 'Alice Johnson', jobTitle: 'ICU RN, Dallas')],
          stalled: [ticketJson(id: 't2', candidateId: 'c2', name: 'Bob Martinez', jobTitle: 'ICU RN, Dallas', stalled: true, targetDays: 3, days: 6, stageName: 'Phone screen')],
        ));
      }
      if (p.endsWith('recruiter/jobs')) return json({'items': [jobJson()]});
      if (p.endsWith('/board')) {
        return json(boardJson(cards: [
          ticketJson(name: 'Alice Johnson', days: 1),
          ticketJson(id: 't2', candidateId: 'c2', name: 'Bob Martinez', days: 6, stalled: true, targetDays: 3),
          ticketJson(id: 't3', candidateId: 'c3', name: 'Chloe Bennett', days: 3, blocked: 'The opening is not approved yet.'),
          ticketJson(id: 't4', candidateId: 'c4', name: 'Dev Patel', days: 2, source: 'Referral'),
        ]));
      }
      if (p.endsWith('/timeline')) {
        return json(timelinePage([
          timelineItemJson('Call logged', kind: 'Call', detail: 'Wants nights only'),
          timelineItemJson('Moved to Phone screen', at: '2026-09-29T09:00:00Z'),
          timelineItemJson('Applied', kind: 'Applied', at: '2026-09-28T09:00:00Z'),
        ]));
      }
      if (RegExp(r'recruiter/candidates/c1$').hasMatch(p)) {
        return json(candidateCardJson(resume: true, notes: [noteJson(body: 'Prefers 12-hour night shifts, open to travel.'), noteJson(id: 'n2', kind: 'Call', body: '', outcome: 'Connected')]));
      }
      if (p.endsWith('recruiter/candidates')) {
        return json({'items': [{'id': 'c1', 'fullName': 'Alice Johnson', 'tags': ['ICU'], 'applications': []}], 'page': 1, 'pageSize': 25, 'hasMore': false});
      }
      if (p.endsWith('recruiter/approvals')) {
        return json(approvalsJson(
          offers: [offerJson(name: 'Maya Okafor', job: 'ICU RN, Mercy Hospital', amount: 2250.5), offerJson(id: 'o2', name: 'Liam Ortega', job: 'Travel RN, Telemetry', amount: 2480)],
          openings: [openingJson()],
          kickoffs: [kickoffJson()],
        ));
      }
      if (p.endsWith('recruiter/scorecards/p1')) {
        return json(scorecardFormJson(submission: submissionJson(overall: 'Yes', ratings: {'a1': 'StrongYes', 'a2': 'Yes'}, answers: {'q1': 'Led the team through two codes on nights and debriefed after each.'}, notes: 'Calm, clear communicator. Would hire.')));
      }
      if (p.endsWith('recruiter/conversations/unread-count')) return json({'count': 3});
      if (p.endsWith('recruiter/conversations')) {
        return json({
          'items': [
            conversationListItemJson(unread: 2, preview: 'Can I swap to nights next month?'),
            conversationListItemJson(id: 'cv2', unread: 1, subject: 'Offer details', preview: 'Thank you! When do I start?', at: '2026-10-01T06:30:00Z'),
            conversationListItemJson(id: 'cv3', unread: 0, subject: 'Interview time', preview: 'Tuesday at 2pm works for me.', at: '2026-09-29T14:00:00Z'),
          ],
        });
      }
      if (RegExp(r'recruiter/conversations/cv1$').hasMatch(p)) {
        return json(threadJson(messages: [
          messageJson('m1', 'Hi Alice, thanks for applying to the ICU RN role at Mercy Hospital.', mine: true, at: '2026-09-30T10:00:00Z'),
          messageJson('m2', 'Thank you! Is the position on nights only?', at: '2026-09-30T10:20:00Z'),
          messageJson('m3', 'It is 12-hour shifts, three nights a week.', mine: true, at: '2026-09-30T10:25:00Z'),
          messageJson('m4', 'Can I swap to nights next month?', at: '2026-10-01T08:00:00Z'),
        ]));
      }
      if (p.endsWith('/read')) return json(threadJson());
      return null;
    }

    testWidgets('today $mode', (tester) async {
      await pump(tester, server);
      await _shot(tester, dir!, 'recruiter-today-$mode');
    }, skip: skip != false);

    testWidgets('today documents expiring $mode', (tester) async {
      await pump(tester, (dynamic r) async {
        if ((r.url.path as String).endsWith('recruiter/today')) {
          return json(todayJson(credentialsExpiring: [
            {'credentialId': 'cr1', 'candidateId': 'c1', 'candidateName': 'Alice Johnson', 'typeName': 'State licence (RN, LPN)', 'expiresOn': '2026-10-09', 'daysLeft': 8, 'isExpired': false, 'status': 'Verified'},
            {'credentialId': 'cr2', 'candidateId': 'c7', 'candidateName': 'Priya Nair', 'typeName': 'BLS', 'expiresOn': '2026-09-28', 'daysLeft': -3, 'isExpired': true, 'status': 'Verified'},
            {'credentialId': 'cr3', 'candidateId': 'c8', 'candidateName': 'Daniel Reyes', 'typeName': 'Influenza vaccination', 'expiresOn': '2026-10-20', 'daysLeft': 19, 'isExpired': false, 'status': 'Submitted'},
          ]));
        }
        return server(r);
      });
      await _shot(tester, dir!, 'recruiter-today-documents-$mode');
    }, skip: skip != false);

    testWidgets('job board $mode', (tester) async {
      await pump(tester, server);
      await tester.tap(find.text('Pipeline'));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'recruiter-jobs-$mode');
      await tester.tap(find.byKey(const Key('job-job1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'recruiter-board-$mode');
    }, skip: skip != false);

    testWidgets('candidate card $mode', (tester) async {
      await pump(tester, server);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'recruiter-candidate-$mode');
    }, skip: skip != false);

    testWidgets('approvals $mode', (tester) async {
      await pump(tester, server);
      await tester.tap(find.text('More'));
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byKey(const Key('open-approvals')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('open-approvals')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'recruiter-approvals-$mode');
    }, skip: skip != false);

    testWidgets('scorecard $mode', (tester) async {
      await pump(tester, server);
      await tester.tap(find.byKey(const Key('score-p1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'recruiter-scorecard-$mode');
    }, skip: skip != false);

    testWidgets('messages $mode', (tester) async {
      await pump(tester, server);
      await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text('Messages')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'recruiter-messages-$mode');
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'recruiter-thread-$mode');
    }, skip: skip != false);
  }
}
