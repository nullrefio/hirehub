import 'dart:convert';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/semantics.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/recruiter/services/contact_actions.dart';
import 'package:http/http.dart' as http;

import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

/// A recruiter server whose answers the tests tweak.
class Server {
  Server({this.moveStatus = 200});

  int moveStatus;
  Map<String, dynamic> today = todayJson();
  Map<String, dynamic> board = boardJson();
  Map<String, dynamic> card = candidateCardJson();
  List<Map<String, dynamic>> jobs = [jobJson()];
  final RequestLog log = RequestLog();
  Map<String, dynamic> Function(http.Request r)? candidates = (r) => {
        'items': [
          {'id': 'c1', 'fullName': 'Alice Nurse', 'tags': [], 'applications': []},
        ],
        'page': 1,
        'pageSize': 25,
        'hasMore': false,
      };
  Map<String, dynamic>? timeline;
  int noteStatus = 200;
  int logStatus = 200;

  Future<http.Response?> call(http.Request r) async {
    log.requests.add(r);
    final p = r.url.path;
    if (p.endsWith('recruiter/today')) return json(today);
    if (p.endsWith('recruiter/jobs')) return json({'items': jobs});
    if (p.endsWith('/board')) {
      final stage = r.url.queryParameters['stageId'];
      if (stage == 's2') {
        return json(boardJson(selected: 's2', cards: [ticketJson(id: 't3', candidateId: 'c3', name: 'Cara Phone', stageId: 's2', stageName: 'Phone screen')]));
      }
      return json(board);
    }
    if (p.endsWith('/move') || p.endsWith('/reject')) {
      return moveStatus == 200 ? json(ticketJson(stageId: 's2', stageName: 'Phone screen')) : json({'title': 'Conflict', 'detail': 'The opening is full.'}, moveStatus);
    }
    if (p.endsWith('/transitions')) {
      return json({
        'items': [
          {'stageId': 's2', 'stageName': 'Phone screen', 'isAvailable': true, 'transitionName': 'Screen'},
          {'stageId': 's3', 'stageName': 'Interview', 'isAvailable': false, 'disabledReasons': ['Needs a scorecard first.']},
        ],
      });
    }
    if (p.endsWith('recruiter/candidates')) {
      return json(candidates?.call(r) ?? {'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false});
    }
    if (p.endsWith('/timeline')) {
      final page = int.parse(r.url.queryParameters['page'] ?? '1');
      return json(timeline ?? timelinePage(page == 1 ? [timelineItemJson('Moved to Applied')] : [timelineItemJson('Older: applied', kind: 'Applied')], page: page, hasMore: page == 1 && timeline == null));
    }
    if (p.endsWith('/resume')) return http.Response.bytes(utf8.encode('%PDF-1.4 fake'), 200, headers: {'content-type': 'application/pdf'});
    if (p.endsWith('/notes')) return noteStatus == 200 ? json(noteJson(id: 'saved', body: jsonDecode(r.body)['body'] as String)) : json({'detail': 'Server down'}, noteStatus);
    if (p.endsWith('/contact-log')) return logStatus != 200 ? json({'detail': 'Server down'}, logStatus) : json(noteJson(id: 'log', kind: jsonDecode(r.body)['kind'] as String, body: '', outcome: jsonDecode(r.body)['outcome'] as String));
    if (RegExp(r'recruiter/candidates/[^/]+$').hasMatch(p)) return json(card);
    return null;
  }
}

Future<void> openBoard(WidgetTester tester) async {
  await tester.tap(find.text('Pipeline'));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('job-job1')));
  await tester.pumpAndSettle();
}

Future<void> swipe(WidgetTester tester, String ticketId, double dx) async {
  await tester.drag(find.byKey(ValueKey('dismiss-$ticketId')), Offset(dx, 0));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('Today', () {
    testWidgets('cards come in priority order with one-tap actions', (tester) async {
      final s = Server()
        ..today = todayJson(
          offerApprovals: [
            {'offerId': 'o1', 'ticketId': 't9', 'candidateId': 'c9', 'candidateName': 'Omar Offer', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'compensationAmount': 85000, 'compensationCurrency': 'USD', 'startDate': '2026-11-01T00:00:00Z', 'submittedAt': '2026-10-01T07:00:00Z'},
          ],
          scorecardsOwed: [
            {'interviewPanelId': 'p1', 'ticketId': 't8', 'candidateId': 'c8', 'candidateName': 'Sam Score', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'interviewEndedAt': '2026-09-30T15:00:00Z'},
          ],
          newApplicants: [ticketJson()],
          stalled: [ticketJson(id: 't2', candidateId: 'c2', name: 'Bob Stalled', stalled: true, targetDays: 3, days: 6)],
          unreadMessages: [
            {'conversationId': 'cv1', 'subject': 'Shift question', 'unreadCount': 2, 'lastMessageAt': '2026-10-01T08:00:00Z', 'lastMessagePreview': 'Can I swap?'},
          ],
        );
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 6000);
      expect(find.byKey(const Key('action-summary')), findsOneWidget);
      expect(find.text('4 things need you today.'), findsOneWidget);

      double top(String key) => tester.getTopLeft(find.byKey(Key(key))).dy;
      expect(top('section-approvals'), lessThan(top('section-scorecards')));
      expect(top('section-scorecards'), lessThan(top('section-new')));
      expect(top('section-new'), lessThan(top('section-stalled')));
      expect(top('section-stalled'), lessThan(top('section-messages')));
      expect(find.byKey(const Key('moveon-t2')), findsOneWidget, reason: 'a stalled card offers Move on');
      expect(find.byKey(const Key('note-t1')), findsOneWidget);
      expect(find.byKey(const Key('section-review')), findsNothing, reason: 'review is the hiring-manager section');
    });

    testWidgets('documents expiring appear as a card that opens the candidate', (tester) async {
      final s = Server()
        ..today = todayJson(credentialsExpiring: [
          {'credentialId': 'cr1', 'candidateId': 'c5', 'candidateName': 'Nia Nurse', 'typeName': 'BLS', 'expiresOn': '2026-10-09', 'daysLeft': 8, 'isExpired': false, 'status': 'Verified'},
          {'credentialId': 'cr2', 'candidateId': 'c6', 'candidateName': 'Lou Lapsed', 'typeName': 'State licence', 'expiresOn': '2026-09-28', 'daysLeft': -3, 'isExpired': true, 'status': 'Submitted'},
        ]);
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 4000);
      expect(find.byKey(const Key('section-credentials')), findsOneWidget);
      expect(find.text('Documents expiring'), findsOneWidget);
      expect(find.text('BLS  ·  expires in 8 days'), findsOneWidget);
      expect(find.text('State licence  ·  expired 3 days ago'), findsOneWidget);
      expect(find.text('Expired'), findsOneWidget);
      expect(find.text('Expiring'), findsOneWidget);
      expect(find.byKey(const Key('note-cr1')), findsOneWidget);
      await tester.tap(find.byKey(const Key('open-cr1')));
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'recruiter/candidates/c5'), isNotEmpty);
    });

    testWidgets('an older server without the list still shows Today', (tester) async {
      final s = Server()..today = todayJson();
      await pumpRecruiterApp(tester, handler: s.call);
      expect(find.byKey(const Key('section-credentials')), findsNothing);
    });

    testWidgets('a hiring manager sees only review, scorecards and approvals and no Pipeline tab', (tester) async {
      final s = Server()
        ..today = todayJson(
          hiringManager: true,
          toReview: [ticketJson(name: 'Rae Review')],
          newApplicants: [ticketJson(id: 'tx', name: 'Hidden Applicant')],
          unreadMessages: [
            {'conversationId': 'cv1', 'subject': 'Hidden thread', 'unreadCount': 1, 'lastMessageAt': '2026-10-01T08:00:00Z'},
          ],
        );
      await pumpRecruiterApp(tester, handler: s.call, permissions: ['ViewCandidates']);
      expect(find.text('Rae Review'), findsOneWidget);
      expect(find.text('Candidates to review'), findsOneWidget);
      expect(find.text('Hidden Applicant'), findsNothing);
      expect(find.text('Hidden thread'), findsNothing);
      expect(find.text('Pipeline'), findsNothing);
      for (final tab in ['Today', 'Candidates', 'Messages', 'More']) {
        expect(find.text(tab), findsWidgets, reason: tab);
      }
    });

    testWidgets('an empty feed says you are caught up, and an error offers Try again', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      expect(find.text('You are all caught up'), findsOneWidget);
      expect(find.text('Nothing needs you right now.'), findsOneWidget);
    });

    testWidgets('a failing server shows the error state', (tester) async {
      await pumpRecruiterApp(tester, handler: (r) async => r.url.path.endsWith('recruiter/today') ? json({'detail': 'boom'}, 500) : null);
      expect(find.text('Something went wrong'), findsOneWidget);
      expect(find.text('boom'), findsOneWidget);
      expect(find.text('Try again'), findsOneWidget);
    });

    testWidgets('Move on from a stalled card opens the move sheet and moves it', (tester) async {
      final s = Server()..today = todayJson(stalled: [ticketJson(id: 't2', candidateId: 'c2', name: 'Bob Stalled', stalled: true, targetDays: 3, days: 6)]);
      await pumpRecruiterApp(tester, handler: s.call);
      await tester.tap(find.byKey(const Key('moveon-t2')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('move-to-sheet')), findsOneWidget);
      await tester.tap(find.byKey(const Key('move-s2')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/tickets/t2/move').single.body), {'stageId': 's2'});
    });
  });

  group('Pipeline', () {
    testWidgets('jobs list shows stage counts and opens the board', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await tester.tap(find.text('Pipeline'));
      await tester.pumpAndSettle();
      expect(find.text('ICU RN'), findsOneWidget);
      expect(find.text('Mercy Hospital, Dallas'), findsOneWidget);
      expect(find.text('Applied  2'), findsOneWidget);
      expect(find.text('Phone screen  1'), findsOneWidget);
      await tester.tap(find.byKey(const Key('job-job1')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('stage-tabs')), findsOneWidget);
      expect(find.text('Alice Nurse'), findsOneWidget);
    });
  });

  group('Job board', () {
    testWidgets('stage tabs switch the vertical list and keep counts', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      expect(find.text('Bob Medic'), findsOneWidget);
      await tester.tap(find.byKey(const Key('stage-s2')));
      await tester.pumpAndSettle();
      expect(find.text('Cara Phone'), findsOneWidget);
      expect(find.text('Bob Medic'), findsNothing);
      expect(find.byKey(const Key('count-s1')), findsOneWidget);
    });

    testWidgets('swipe right advances to the next stage, optimistically, and updates the counts', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await swipe(tester, 't1', 320);
      expect(find.text('Alice Nurse'), findsNothing);
      expect(find.text('Bob Medic'), findsOneWidget);
      expect(jsonDecode(s.log.where('POST', '/tickets/t1/move').single.body), {'stageId': 's2'});
      expect(tester.widget<Text>(find.byKey(const Key('count-s1'))).data, '1');
      expect(tester.widget<Text>(find.byKey(const Key('count-s2'))).data, '2');
      expect(find.textContaining('Moved Alice Nurse to Phone screen'), findsOneWidget);
    });

    testWidgets('the actions button does the same as the swipe (no gesture needed)', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await tester.tap(find.byKey(const Key('card-actions-t1')));
      await tester.pumpAndSettle();
      expect(find.text('Advance to Phone screen'), findsOneWidget);
      expect(find.text('Reject...'), findsOneWidget);
      expect(find.text('Move to...'), findsOneWidget);
      await tester.tap(find.byKey(const Key('action-advance')));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', '/tickets/t1/move'), hasLength(1));
      expect(find.text('Alice Nurse'), findsNothing);
    });

    testWidgets('the swipe actions are also offered as screen-reader actions', (tester) async {
      final s = Server();
      final handle = tester.ensureSemantics();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      final data = tester.getSemantics(find.bySemanticsLabel(RegExp('^Alice Nurse, Applied'))).getSemanticsData();
      final labels = data.customSemanticsActionIds!.map((id) => CustomSemanticsAction.getAction(id)!.label).toList();
      expect(labels, containsAll(['Advance to Phone screen', 'Reject', 'Move to']));
      handle.dispose();
    });

    testWidgets('a refused move puts the card back and offers Retry', (tester) async {
      final s = Server(moveStatus: 409);
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await swipe(tester, 't1', 320);
      expect(find.text('Alice Nurse'), findsOneWidget, reason: 'rolled back');
      expect(tester.widget<Text>(find.byKey(const Key('count-s1'))).data, '2');
      expect(find.text('The opening is full.'), findsOneWidget);
      expect(find.text('Retry'), findsOneWidget);

      s.moveStatus = 200;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(find.text('Alice Nurse'), findsNothing, reason: 'the retry went through');
      expect(s.log.where('POST', '/tickets/t1/move'), hasLength(2));
    });

    testWidgets('swipe left opens the reject sheet; the reason is required, then it is posted', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await swipe(tester, 't1', -320);
      expect(find.byKey(const Key('reject-sheet')), findsOneWidget);
      expect(find.text('Alice Nurse'), findsOneWidget, reason: 'nothing happens before a reason is chosen');
      expect(tester.widget<FilledButton>(find.byKey(const Key('reject-confirm'))).onPressed, isNull);

      await tester.tap(find.byKey(const Key('reason-r1')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reject-note')), 'No licence');
      await tester.tap(find.byKey(const Key('reject-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('Alice Nurse'), findsNothing);
      expect(jsonDecode(s.log.where('POST', '/tickets/t1/reject').single.body), {'outcomeReasonId': 'r1', 'note': 'No licence'});
    });

    testWidgets('cancelling the reject sheet keeps the candidate and calls nothing', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await swipe(tester, 't1', -320);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(find.text('Alice Nurse'), findsOneWidget);
      expect(s.log.where('POST', '/reject'), isEmpty);
    });

    testWidgets('reject also works from the actions button', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await tester.tap(find.byKey(const Key('card-actions-t2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('action-reject')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('reason-r2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('reject-confirm')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/tickets/t2/reject').single.body), {'outcomeReasonId': 'r2'});
    });

    testWidgets('a blocked ticket shows why and a swipe explains instead of moving', (tester) async {
      final s = Server()
        ..board = boardJson(cards: [ticketJson(blocked: 'The opening is not approved yet.')]);
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      expect(find.byKey(const Key('blocked-t1')), findsOneWidget);
      expect(find.textContaining('The opening is not approved yet.'), findsOneWidget);
      await swipe(tester, 't1', 320);
      expect(find.text('Alice Nurse'), findsOneWidget);
      expect(s.log.where('POST', '/move'), isEmpty);
      await tester.tap(find.byKey(const Key('card-actions-t1')));
      await tester.pumpAndSettle();
      expect(find.textContaining('Blocked: The opening is not approved yet.'), findsWidgets);
      expect(tester.widget<ListTile>(find.byKey(const Key('action-advance'))).enabled, isFalse);
    });

    testWidgets('long-press opens Move to... with unavailable stages explained', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await tester.longPress(find.text('Alice Nurse'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('move-to-sheet')), findsOneWidget);
      expect(find.text('Needs a scorecard first.'), findsOneWidget);
      expect(tester.widget<ListTile>(find.byKey(const Key('move-s3'))).enabled, isFalse);
      await tester.tap(find.byKey(const Key('move-s2')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/tickets/t1/move').single.body), {'stageId': 's2'});
    });

    testWidgets('without MoveTicketStage the board is read-only', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, permissions: ['ViewKanbanBoard']);
      await openBoard(tester);
      await swipe(tester, 't1', 320);
      expect(find.text('Alice Nurse'), findsOneWidget);
      expect(s.log.where('POST', '/move'), isEmpty);
      await tester.tap(find.byKey(const Key('card-actions-t1')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('action-advance')), findsNothing);
      expect(find.byKey(const Key('action-note')), findsOneWidget);
    });

    testWidgets('an empty stage has an empty state', (tester) async {
      final s = Server()..board = boardJson(cards: []);
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      expect(find.text('Nobody in Applied'), findsOneWidget);
    });

    testWidgets('a quick note from a pipeline card is two taps plus the text', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await openBoard(tester);
      await tester.tap(find.byKey(const Key('card-actions-t1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('action-note')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Will call back'));
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/candidates/c1/notes').single.body), {'body': 'Will call back'});
      expect(find.text('Note saved'), findsOneWidget);
    });
  });

  group('Candidates', () {
    testWidgets('search is debounced, sends q once and shows the results', (tester) async {
      final s = Server()
        ..candidates = (r) {
          final q = r.url.queryParameters['q'];
          return {
            'items': [
              {'id': 'c1', 'fullName': q == null ? 'Everyone First' : 'Alice Nurse', 'email': 'alice@example.com', 'tags': ['ICU'], 'applications': [{'ticketId': 't1', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'stageName': 'Applied', 'stageKind': 'Active'}]},
            ],
            'page': 1,
            'pageSize': 25,
            'hasMore': false,
          };
        };
      await pumpRecruiterApp(tester, handler: s.call);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.text('Everyone First'), findsOneWidget);

      await tester.enterText(find.byKey(const Key('candidate-search')), 'a');
      await tester.pump(const Duration(milliseconds: 100));
      await tester.enterText(find.byKey(const Key('candidate-search')), 'ali');
      await tester.pump(const Duration(milliseconds: 100));
      expect(s.log.requests.where((r) => r.url.queryParameters.containsKey('q')), isEmpty, reason: 'still typing');
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pumpAndSettle();
      final searches = s.log.requests.where((r) => r.url.queryParameters.containsKey('q')).toList();
      expect(searches, hasLength(1));
      expect(searches.single.url.queryParameters['q'], 'ali');
      expect(find.text('Alice Nurse'), findsOneWidget);
      expect(find.text('ICU RN · Applied'), findsOneWidget);
    });

    testWidgets('no match shows an empty state that names the search', (tester) async {
      final s = Server();
      final all = s.candidates!;
      s.candidates = (r) => r.url.queryParameters.containsKey('q') ? {'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false} : all(r);
      await pumpRecruiterApp(tester, handler: s.call);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('candidate-search')), 'zzz');
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      expect(find.text('No candidates found'), findsOneWidget);
      expect(find.textContaining('"zzz"'), findsOneWidget);
    });

    testWidgets('a candidate you opened shows under Recently viewed (in memory only)', (tester) async {
      final s = Server()
        ..candidates = (r) => {
              'items': [
                {'id': 'c1', 'fullName': 'Alice Nurse', 'tags': [], 'applications': []},
              ],
              'page': 1,
              'pageSize': 25,
              'hasMore': false,
            };
      await pumpRecruiterApp(tester, handler: s.call);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.text('RECENTLY VIEWED'), findsNothing);
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      expect(find.text('Critical care RN  ·  via Indeed'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('RECENTLY VIEWED'), findsOneWidget);
      expect(find.byKey(const Key('recent-c1')), findsOneWidget);
    });
  });

  group('Candidate card', () {
    testWidgets('shows header, applications, notes and the merged timeline (paged)', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      expect(find.text('Alice Nurse'), findsWidgets);
      expect(find.text('ICU'), findsOneWidget);
      expect(find.byKey(const Key('contact-call')), findsOneWidget);
      expect(find.byKey(const Key('contact-text')), findsOneWidget);
      expect(find.byKey(const Key('contact-email')), findsOneWidget);
      await tester.scrollUntilVisible(find.text('Moved to Applied'), 300, scrollable: find.byType(Scrollable).first);
      expect(find.text('Called back'), findsOneWidget, reason: 'notes');
      await tester.scrollUntilVisible(find.byKey(const Key('timeline-more')), 300, scrollable: find.byType(Scrollable).first);
      await tester.ensureVisible(find.byKey(const Key('timeline-more')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('timeline-more')));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.text('Older: applied'), 300, scrollable: find.byType(Scrollable).first);
      expect(find.text('Older: applied'), findsOneWidget);
      expect(s.log.where('GET', '/timeline').map((r) => r.url.queryParameters['page']), ['1', '2']);
    });

    Future<void> openCard(WidgetTester tester, Server s, {ContactLauncher? launcher, FileOpener? opener}) async {
      await pumpRecruiterApp(tester, handler: s.call, launcher: launcher, resumeOpener: opener);
      s.today = todayJson(newApplicants: [ticketJson()]);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
    }

    testWidgets('Call launches the dialer, and coming back asks to log it; Save posts the contact log', (tester) async {
      final opened = <Uri>[];
      final s = Server();
      await openCard(tester, s, launcher: ContactLauncher(opener: (u) async {
        opened.add(u);
        return true;
      }));
      await tester.tap(find.byKey(const Key('contact-call')));
      await tester.pumpAndSettle();
      expect(opened.single.toString(), 'tel:+12145550199');
      expect(find.byKey(const Key('contact-log-sheet')), findsNothing, reason: 'not before the app was left');

      await leaveAndReturn(tester);
      expect(find.text('Log this call?'), findsOneWidget);
      for (final chip in ['Connected', 'Voicemail', 'No answer', 'Texted']) {
        expect(find.text(chip), findsOneWidget, reason: chip);
      }
      expect(tester.widget<FilledButton>(find.byKey(const Key('log-save'))).onPressed, isNull, reason: 'an outcome is required');
      await tester.tap(find.byKey(const Key('outcome-Voicemail')));
      await tester.pump();
      await tester.enterText(find.byKey(const Key('log-note')), 'Left a message');
      await tester.tap(find.byKey(const Key('log-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/contact-log').single.body), {'kind': 'Call', 'outcome': 'Voicemail', 'note': 'Left a message'});
      expect(find.descendant(of: find.byType(SnackBar), matching: find.text('Call logged')), findsOneWidget);
    });

    testWidgets('Skip writes nothing, and a Text defaults to the Texted outcome', (tester) async {
      final s = Server();
      await openCard(tester, s, launcher: ContactLauncher(opener: (u) async => true));
      await tester.tap(find.byKey(const Key('contact-call')));
      await tester.pumpAndSettle();
      await leaveAndReturn(tester);
      await tester.tap(find.byKey(const Key('log-skip')));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', '/contact-log'), isEmpty);

      await tester.tap(find.byKey(const Key('contact-text')));
      await tester.pumpAndSettle();
      await leaveAndReturn(tester);
      expect(find.text('Log this text?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('log-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/contact-log').single.body), {'kind': 'Text', 'outcome': 'Texted'});
    });

    testWidgets('a cancelled call (the app never left) does not ask, and a missing dialer says so', (tester) async {
      final s = Server();
      var ok = true;
      await openCard(tester, s, launcher: ContactLauncher(opener: (u) async => ok));
      await tester.tap(find.byKey(const Key('contact-call')));
      await tester.pumpAndSettle();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('contact-log-sheet')), findsNothing);

      ok = false;
      await tester.tap(find.byKey(const Key('contact-text')));
      await tester.pumpAndSettle();
      expect(find.text('This device cannot send texts.'), findsOneWidget);
      await leaveAndReturn(tester);
      expect(find.byKey(const Key('contact-log-sheet')), findsNothing);
    });

    testWidgets('a failed log shows Retry and the entry is taken back', (tester) async {
      final s = Server();
      await openCard(tester, s, launcher: ContactLauncher(opener: (u) async => true));
      s.logStatus = 500;
      await tester.tap(find.byKey(const Key('contact-call')));
      await tester.pumpAndSettle();
      await leaveAndReturn(tester);
      await tester.tap(find.byKey(const Key('outcome-Connected')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('log-save')));
      await tester.pumpAndSettle();
      expect(find.textContaining('The log was not saved'), findsOneWidget);
      expect(find.text('Retry'), findsOneWidget);
      s.logStatus = 200;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(find.descendant(of: find.byType(SnackBar), matching: find.text('Call logged')), findsOneWidget);
      expect(s.log.where('POST', '/contact-log'), hasLength(2));
    });

    testWidgets('Add note: open, type, save; the note shows at once and Retry covers a failure', (tester) async {
      final s = Server();
      await openCard(tester, s);
      await tester.tap(find.byKey(const Key('add-note-appbar')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('note-field')), 'Prefers nights');
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/notes').single.body), {'body': 'Prefers nights'});
      await tester.scrollUntilVisible(find.text('Called back'), 300, scrollable: find.byType(Scrollable).first);
      expect(find.text('Prefers nights'), findsWidgets);

      s.noteStatus = 500;
      await tester.tap(find.byKey(const Key('add-note-appbar')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('note-field')), 'Second note');
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(find.text('Retry'), findsOneWidget);
      expect(find.text('Second note'), findsNothing, reason: 'taken back');
      s.noteStatus = 200;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', '/notes'), hasLength(3));
    });

    testWidgets('the resume opens from a temporary file', (tester) async {
      final s = Server()..card = candidateCardJson(resume: true);
      String? opened;
      bool? existedWhileOpen;
      await openCard(tester, s, opener: (path, mime) async {
        opened = path;
        existedWhileOpen = File(path).existsSync();
      });
      await tester.scrollUntilVisible(find.byKey(const Key('view-resume')), 300, scrollable: find.byType(Scrollable).first);
      expect(find.text('alice-resume.pdf'), findsOneWidget);
      await tester.runAsync(() async {
        await tester.tap(find.byKey(const Key('view-resume')));
        await Future<void>.delayed(const Duration(milliseconds: 300));
      });
      await tester.pumpAndSettle();
      expect(s.log.where('GET', '/resume'), hasLength(1));
      expect(opened, endsWith('alice-resume.pdf'));
      expect(existedWhileOpen, isTrue);
      expect(File(opened!).existsSync(), isFalse, reason: 'deleted after viewing');
    });
  });
}
