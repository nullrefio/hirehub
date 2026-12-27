// M9: approvals, scorecards, interviews, messages, the Messages tab badge, the Today wiring and
// the hiring-manager thumbs, against an in-memory server.
import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/recruiter/models/workflow_models.dart';
import 'package:hirehub_mobile/recruiter/services/contact_actions.dart';
import 'package:http/http.dart' as http;

import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

/// A recruiter server for the M9 endpoints whose answers the tests tweak.
class Server {
  final RequestLog log = RequestLog();

  Map<String, dynamic> today = todayJson();
  Map<String, dynamic> approvals = approvalsJson();
  int decisionStatus = 200;
  Map<String, dynamic> interviews = interviewsJson();
  Map<String, dynamic> form = scorecardFormJson();
  int saveStatus = 200;
  int submitStatus = 200;
  int reviewStatus = 200;
  List<Map<String, dynamic>> conversations = [conversationListItemJson()];
  Map<String, dynamic> thread = threadJson();
  int unread = 2;
  int replyStatus = 200;
  int startStatus = 200;
  int _sent = 0;

  Future<http.Response?> call(http.Request r) async {
    log.requests.add(r);
    final p = r.url.path;
    final m = r.method;
    if (p.endsWith('recruiter/today')) return json(today);
    if (p.endsWith('recruiter/approvals')) return json(approvals);
    if (RegExp(r'recruiter/(offers|openings|kickoffs)/[^/]+/(approve|reject|sign)$').hasMatch(p)) {
      if (decisionStatus != 200) return json({'title': 'Conflict', 'detail': decisionStatus == 409 ? 'Someone else already decided.' : 'Server down'}, decisionStatus);
      return json({'id': p.split('/')[p.split('/').length - 2], 'kind': 'Offer', 'status': 'Approved', 'decidedAt': '2026-10-01T09:00:00Z'});
    }
    if (p.endsWith('recruiter/interviews')) return json(interviews);
    if (RegExp(r'recruiter/scorecards/[^/]+$').hasMatch(p)) {
      if (m == 'GET') return json(form);
      if (saveStatus != 200) return json({'detail': 'Server down'}, saveStatus);
      final body = bodyOf(r);
      return json(submissionJson(
        overall: body['overallRecommendation'] as String?,
        ratings: {for (final x in body['ratings'] as List) x['scorecardAttributeId'] as String: x['rating'] as String},
        answers: {for (final x in body['answers'] as List) x['customQuestionId'] as String: x['answerText'] as String},
      ));
    }
    if (p.endsWith('/submit')) return submitStatus == 200 ? json(submissionJson(status: 'Submitted', overall: 'Yes')) : json({'detail': 'Server down'}, submitStatus);
    if (p.endsWith('/review')) return reviewStatus == 200 ? json(noteJson(id: 'rv', body: 'Hiring manager review: thumbs up')) : json({'detail': 'Server down'}, reviewStatus);
    if (p.endsWith('conversations/unread-count')) return json({'count': unread});
    if (p.endsWith('/read')) {
      unread = 0;
      conversations = [for (final c in conversations) {...c, 'unreadCount': 0}];
      return json(thread);
    }
    if (p.endsWith('/messages') && m == 'POST') {
      if (replyStatus != 200) return json({'detail': 'Server down'}, replyStatus);
      return json(messageJson('srv-${++_sent}', bodyOf(r)['body'] as String, mine: true, at: '2026-10-01T09:30:00Z'));
    }
    if (p.endsWith('recruiter/conversations') && m == 'POST') {
      if (startStatus != 200) return json({'detail': 'Server down'}, startStatus);
      return json(threadJson(id: 'cv9', messages: [messageJson('n1', bodyOf(r)['body'] as String, mine: true)]));
    }
    if (p.endsWith('recruiter/conversations')) return json({'items': conversations});
    if (RegExp(r'recruiter/conversations/[^/]+$').hasMatch(p)) return json(p.endsWith('cv9') ? threadJson(id: 'cv9', messages: [messageJson('n1', 'Hello there', mine: true)]) : thread);
    if (p.endsWith('recruiter/candidates')) return json({'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false});
    if (RegExp(r'recruiter/candidates/[^/]+$').hasMatch(p)) return json(candidateCardJson());
    if (p.endsWith('/timeline')) return json(timelinePage([]));
    return null;
  }
}

Future<void> tapTab(WidgetTester tester, String label) async {
  await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)));
  await tester.pumpAndSettle();
}

Future<void> openFromMore(WidgetTester tester, String key) async {
  await tapTab(tester, 'More');
  await tester.ensureVisible(find.byKey(Key(key)));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(Key(key)));
  await tester.pumpAndSettle();
}

Finder inCard(String cardKey, String key) => find.descendant(of: find.byKey(Key(cardKey)), matching: find.byKey(Key(key)));

void main() {
  setUpAll(useTestFonts);

  group('models', () {
    test('compensationLabel groups thousands and keeps cents only when there are some', () {
      ApprovalOffer offer(double? amount) => ApprovalOffer.fromJson(offerJson(amount: amount));
      expect(offer(85000).compensationLabel, 'USD 85,000');
      expect(offer(2250.5).compensationLabel, 'USD 2,250.50');
      expect(offer(950).compensationLabel, 'USD 950');
      expect(offer(null).compensationLabel, isNull);
    });

    test('a submission keeps ratings and answers by id and ignores unknown ratings', () {
      final s = ScorecardSubmission.fromJson(submissionJson(status: 'Submitted', overall: 'StrongYes', ratings: {'a1': 'Yes', 'a2': 'Bogus'}, answers: {'q1': 'text'}));
      expect(s.submitted, isTrue);
      expect(s.overall, ScorecardRating.strongYes);
      expect(s.ratings, {'a1': ScorecardRating.yes});
      expect(s.answers, {'q1': 'text'});
    });

    test('a conversation row names the other people, not me', () {
      final c = ConversationSummary.fromJson(conversationListItemJson());
      expect(c.otherNames, 'Alice Nurse');
      expect(c.unreadCount, 2);
    });

    test('detail routes are pushed above the tabs', () {
      for (final r in [Routes.approvals, Routes.interviews, Routes.scorecard('p1'), Routes.conversation('cv1'), Routes.candidateCard('c1')]) {
        expect(Routes.isDetail(r), isTrue, reason: r);
      }
      expect(Routes.isDetail(Routes.recruiterMessages), isFalse, reason: 'the Messages tab itself is a tab');
    });
  });

  group('approvals', () {
    testWidgets('lists offers, openings and kickoffs from More', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      expect(find.text('Omar Offer'), findsOneWidget);
      expect(find.text('USD 85,000'), findsOneWidget);
      expect(find.text('Travel RN'), findsOneWidget);
      expect(find.text('Opening ICU-2026-004'), findsOneWidget);
      expect(find.text('ER Nurse'), findsOneWidget);
      expect(find.byKey(const Key('sign-Recruiter')), findsOneWidget);
    });

    testWidgets('approve asks for confirmation, sends the note and removes the card', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      await tester.tap(inCard('offer-o1', 'decision-approve'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('approve-sheet')), findsOneWidget);
      expect(s.log.where('POST', 'offers/o1/approve'), isEmpty, reason: 'nothing is sent before the confirmation');
      await tester.enterText(find.byKey(const Key('decision-note')), 'Within budget');
      await tester.tap(find.byKey(const Key('decision-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-o1')), findsNothing);
      expect(find.text('Offer approved for Omar Offer'), findsOneWidget);
      final sent = s.log.where('POST', 'offers/o1/approve');
      expect(sent, hasLength(1));
      expect(bodyOf(sent.single), {'note': 'Within budget'});
    });

    testWidgets('reject needs a note before it can be confirmed', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      await tester.tap(inCard('opening-op1', 'decision-reject'));
      await tester.pumpAndSettle();
      expect(tester.widget<FilledButton>(find.byKey(const Key('decision-confirm'))).onPressed, isNull);
      await tester.enterText(find.byKey(const Key('decision-note')), '   ');
      await tester.pump();
      expect(tester.widget<FilledButton>(find.byKey(const Key('decision-confirm'))).onPressed, isNull, reason: 'blank is not a note');
      await tester.enterText(find.byKey(const Key('decision-note')), 'Headcount frozen');
      await tester.pump();
      await tester.tap(find.byKey(const Key('decision-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('opening-op1')), findsNothing);
      expect(bodyOf(s.log.where('POST', 'openings/op1/reject').single), {'note': 'Headcount frozen'});
    });

    testWidgets('a refused decision puts the card back with the reason and Retry', (tester) async {
      final s = Server()..decisionStatus = 500;
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      await tester.tap(inCard('offer-o1', 'decision-approve'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('decision-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-o1')), findsOneWidget, reason: 'rolled back');
      expect(find.byKey(const Key('retry-snackbar')), findsOneWidget);
      s.decisionStatus = 200;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-o1')), findsNothing);
      expect(s.log.where('POST', 'offers/o1/approve'), hasLength(2));
    });

    testWidgets('someone else already decided: the list is reloaded, not restored', (tester) async {
      final s = Server()..decisionStatus = 409;
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      s.approvals = approvalsJson(offers: [], openings: [openingJson()], kickoffs: []);
      await tester.tap(inCard('offer-o1', 'decision-approve'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('decision-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-o1')), findsNothing);
      expect(find.text('Someone else already decided.'), findsOneWidget);
      expect(s.log.where('GET', 'recruiter/approvals'), hasLength(2));
    });

    testWidgets('a kickoff is signed off in the chosen role', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      await tester.ensureVisible(find.byKey(const Key('sign-Recruiter')));
      await tester.tap(find.byKey(const Key('sign-Recruiter')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('decision-confirm')));
      await tester.pumpAndSettle();
      expect(bodyOf(s.log.where('POST', 'kickoffs/job3/sign').single), {'role': 'Recruiter'});
      expect(find.byKey(const Key('kickoff-job3')), findsNothing);
    });

    testWidgets('nothing waiting shows the empty state; an error offers Try again', (tester) async {
      final s = Server()..approvals = approvalsJson(offers: [], openings: [], kickoffs: []);
      await pumpRecruiterApp(tester, handler: s.call);
      await openFromMore(tester, 'open-approvals');
      expect(find.text('Nothing to approve'), findsOneWidget);
    });

    testWidgets('a failing server shows the error state', (tester) async {
      await pumpRecruiterApp(tester, handler: (r) async => r.url.path.endsWith('recruiter/approvals') ? json({'detail': 'down'}, 500) : null);
      await openFromMore(tester, 'open-approvals');
      expect(find.text('Try again'), findsOneWidget);
    });
  });

  group('scorecard', () {
    Future<Server> openScorecard(WidgetTester tester, {Server? server}) async {
      final s = server ?? Server();
      s.today = todayJson(scorecardsOwed: [
        {'interviewPanelId': 'p1', 'ticketId': 't8', 'candidateId': 'c8', 'candidateName': 'Daniel Reyes', 'jobId': 'job1', 'jobTitle': 'Travel RN', 'interviewEndedAt': '2026-09-30T15:00:00Z'},
      ]);
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 6000);
      await tester.tap(find.byKey(const Key('score-p1')));
      await tester.pumpAndSettle();
      return s;
    }

    testWidgets('opens from the Today card with the kit, attributes and questions', (tester) async {
      await openScorecard(tester);
      expect(find.text('Scorecard: Daniel Reyes'), findsOneWidget);
      expect(find.text('Clinical skills'), findsOneWidget);
      expect(find.text('Patient assessment'), findsOneWidget);
      expect(find.text('Focus'), findsOneWidget);
      expect(find.text('Tell us about a time you handled a code.'), findsOneWidget);
      expect(find.text('Not started'), findsOneWidget);
    });

    testWidgets('edits autosave as a draft after a pause, with ratings, answers and the overall', (tester) async {
      final s = await openScorecard(tester);
      await tester.tap(find.byKey(const Key('rate-a1-Yes')));
      await tester.enterText(find.byKey(const Key('answer-q1')), 'Stayed calm and led the team');
      await tester.tap(find.byKey(const Key('overall-StrongYes')));
      await tester.pump(const Duration(seconds: 1));
      expect(s.log.where('PUT', 'scorecards/p1'), isEmpty, reason: 'saved after a pause, not on every keystroke');
      expect(find.text('Unsaved changes'), findsOneWidget);
      await tester.pump(const Duration(seconds: 2));
      await tester.pumpAndSettle();
      final puts = s.log.where('PUT', 'scorecards/p1');
      expect(puts, hasLength(1));
      final body = bodyOf(puts.single);
      expect(body['overallRecommendation'], 'StrongYes');
      expect(body['ratings'], [
        {'scorecardAttributeId': 'a1', 'rating': 'Yes'},
      ]);
      expect(body['answers'], [
        {'customQuestionId': 'q1', 'answerText': 'Stayed calm and led the team'},
      ]);
      expect(find.text('Draft saved'), findsOneWidget);
    });

    testWidgets('tapping the chosen rating again clears it', (tester) async {
      final s = await openScorecard(tester);
      await tester.tap(find.byKey(const Key('rate-a2-No')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('rate-a2-No')));
      await tester.pump(const Duration(seconds: 3));
      await tester.pumpAndSettle();
      expect(bodyOf(s.log.where('PUT', 'scorecards/p1').single)['ratings'], isEmpty);
    });

    testWidgets('leaving the screen saves the draft at once', (tester) async {
      final s = await openScorecard(tester);
      await tester.tap(find.byKey(const Key('rate-a1-Yes')));
      await tester.pump();
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(s.log.where('PUT', 'scorecards/p1'), hasLength(1));
    });

    testWidgets('a draft that cannot be saved says so and retries', (tester) async {
      final s = Server()..saveStatus = 500;
      await openScorecard(tester, server: s);
      await tester.tap(find.byKey(const Key('rate-a1-Yes')));
      await tester.pump(const Duration(seconds: 3));
      await tester.pumpAndSettle();
      expect(find.text('Draft not saved'), findsOneWidget);
      s.saveStatus = 200;
      await tester.tap(find.byKey(const Key('scorecard-retry-save')));
      await tester.pumpAndSettle();
      expect(find.text('Draft saved'), findsOneWidget);
    });

    testWidgets('submit needs an overall recommendation, then confirms, saves and submits', (tester) async {
      final s = await openScorecard(tester);
      await tester.tap(find.byKey(const Key('scorecard-submit')));
      await tester.pumpAndSettle();
      expect(find.text('Choose an overall recommendation before submitting.'), findsOneWidget);
      expect(find.byKey(const Key('scorecard-submit-confirm')), findsNothing);

      await tester.tap(find.byKey(const Key('overall-Yes')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('scorecard-submit')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('scorecard-submit-confirm')));
      await tester.pumpAndSettle();
      expect(s.log.where('PUT', 'scorecards/p1'), hasLength(1), reason: 'the draft is saved before submitting');
      expect(s.log.where('POST', 'scorecards/p1/submit'), hasLength(1));
      expect(find.text('Submitted. This scorecard is locked.'), findsOneWidget);
      expect(find.byKey(const Key('scorecard-submit')), findsNothing);
      expect(tester.widget<ChoiceChip>(find.byKey(const Key('overall-Yes'))).onSelected, isNull, reason: 'locked');
    });

    testWidgets('a submitted scorecard opens locked with my answers', (tester) async {
      final s = Server()..form = scorecardFormJson(submission: submissionJson(status: 'Submitted', overall: 'Yes', ratings: {'a1': 'Yes'}, answers: {'q1': 'Calm'}, notes: 'Hire'));
      await openScorecard(tester, server: s);
      expect(find.text('Submitted. This scorecard is locked.'), findsOneWidget);
      expect(find.text('Calm'), findsOneWidget);
      expect(find.text('Hire'), findsOneWidget);
      expect(tester.widget<ChoiceChip>(find.byKey(const Key('rate-a1-Yes'))).selected, isTrue);
    });

    testWidgets('a failing submit keeps the form and offers Retry', (tester) async {
      final s = Server()..submitStatus = 500;
      await openScorecard(tester, server: s);
      await tester.tap(find.byKey(const Key('overall-Yes')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('scorecard-submit')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('scorecard-submit-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('retry-snackbar')), findsOneWidget);
      expect(find.byKey(const Key('scorecard-submit')), findsOneWidget, reason: 'still editable');
    });
  });

  group('interviews', () {
    testWidgets('lists the week with join links, scorecards due first', (tester) async {
      final opened = <Uri>[];
      final s = Server()
        ..interviews = interviewsJson(
          items: [interviewJson(due: false), interviewJson(panelId: 'p2', name: 'Sam Phone', joinUrl: null, state: 'Draft')],
          due: [interviewJson(panelId: 'p3', name: 'Dee Late', state: 'NotStarted', due: true, start: DateTime.now().subtract(const Duration(days: 1)))],
        );
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000, launcher: ContactLauncher(opener: (u) async { opened.add(u); return true; }));
      await openFromMore(tester, 'open-interviews');
      expect(find.text('Scorecards due'), findsOneWidget);
      expect(find.text('Dee Late'), findsOneWidget);
      expect(find.text('Scorecard due'), findsOneWidget);
      expect(find.text('Priya Nair'), findsOneWidget);
      expect(find.byKey(const Key('join-p1')), findsOneWidget);
      expect(find.byKey(const Key('join-p2')), findsNothing, reason: 'no link, no Join');
      expect(find.text('Continue scorecard'), findsOneWidget);
      expect(s.log.where('GET', 'recruiter/interviews').single.url.queryParameters.keys, containsAll(['from', 'to']));

      await tester.tap(find.byKey(const Key('join-p1')));
      await tester.pumpAndSettle();
      expect(opened.single.toString(), 'https://meet.example.com/abc');
    });

    testWidgets('a join link that is not http(s) is never opened', (tester) async {
      final opened = <Uri>[];
      final s = Server()..interviews = interviewsJson(items: [interviewJson(joinUrl: 'file:///etc/passwd')]);
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000, launcher: ContactLauncher(opener: (u) async { opened.add(u); return true; }));
      await openFromMore(tester, 'open-interviews');
      await tester.tap(find.byKey(const Key('join-p1')));
      await tester.pumpAndSettle();
      expect(opened, isEmpty);
      expect(find.text('The join link could not be opened.'), findsOneWidget);
    });

    testWidgets('the scorecard button opens the form', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-interviews');
      await tester.tap(find.byKey(const Key('scorecard-p1')));
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'scorecards/p1'), hasLength(1));
      expect(find.text('Clinical skills'), findsOneWidget);
    });

    testWidgets('an empty week says so', (tester) async {
      final s = Server()..interviews = interviewsJson(items: [], due: []);
      await pumpRecruiterApp(tester, handler: s.call);
      await openFromMore(tester, 'open-interviews');
      expect(find.text('No interviews this week'), findsOneWidget);
    });
  });

  group('messages', () {
    testWidgets('the tab shows the unread count as a badge, and the list shows each unread count', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      expect(find.byKey(const Key('messages-badge')), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('messages-badge')), matching: find.text('2')), findsOneWidget);
      await tapTab(tester, 'Messages');
      expect(find.text('Alice Nurse'), findsOneWidget);
      expect(find.text('Can I swap to nights?'), findsOneWidget);
      expect(find.byKey(const Key('conversation-cv1')), findsOneWidget);
    });

    testWidgets('opening a conversation marks it read and clears the badge', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await tapTab(tester, 'Messages');
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      expect(find.text('Hi Alice, thanks for applying.'), findsOneWidget);
      expect(s.log.where('POST', 'conversations/cv1/read'), hasLength(1));
      expect(find.byKey(const Key('messages-badge')), findsNothing);
    });

    testWidgets('a reply shows at once and is replaced by the server copy', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await tapTab(tester, 'Messages');
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reply-field')), 'Yes, nights work.');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pump();
      expect(find.text('Yes, nights work.'), findsOneWidget, reason: 'optimistic');
      await tester.pumpAndSettle();
      expect(find.text('Yes, nights work.'), findsOneWidget);
      expect(find.byKey(const Key('message-srv-1')), findsOneWidget);
      expect(bodyOf(s.log.where('POST', 'conversations/cv1/messages').single), {'body': 'Yes, nights work.'});
      expect((tester.widget<TextField>(find.byKey(const Key('reply-field'))).controller)!.text, isEmpty);
    });

    testWidgets('a reply that fails stays in the thread as Not sent, with Retry and Discard', (tester) async {
      final s = Server()..replyStatus = 500;
      await pumpRecruiterApp(tester, handler: s.call);
      await tapTab(tester, 'Messages');
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reply-field')), 'Will do');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pumpAndSettle();
      expect(find.text('Not sent'), findsOneWidget);
      s.replyStatus = 200;
      await tester.tap(find.byKey(const Key('retry-local-1')));
      await tester.pumpAndSettle();
      expect(find.text('Not sent'), findsNothing);
      expect(find.byKey(const Key('message-srv-1')), findsOneWidget);

      s.replyStatus = 500;
      await tester.enterText(find.byKey(const Key('reply-field')), 'Another');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('discard-local-2')));
      await tester.pumpAndSettle();
      expect(find.text('Another'), findsNothing);
    });

    testWidgets('no conversations shows the empty state', (tester) async {
      final s = Server()
        ..conversations = []
        ..unread = 0;
      await pumpRecruiterApp(tester, handler: s.call);
      await tapTab(tester, 'Messages');
      expect(find.text('No conversations yet'), findsOneWidget);
      expect(find.byKey(const Key('messages-badge')), findsNothing);
    });

    testWidgets('a failing list shows the error state', (tester) async {
      await pumpRecruiterApp(tester, handler: (r) async => r.url.path.endsWith('recruiter/conversations') ? json({'detail': 'down'}, 500) : null);
      await tapTab(tester, 'Messages');
      expect(find.text('Try again'), findsOneWidget);
    });

    testWidgets('message from the candidate card sends the first message and opens the thread', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: (r) async {
        final p = r.url.path;
        if (p.endsWith('recruiter/candidates') && r.method == 'GET') {
          return json({
            'items': [
              {'id': 'c1', 'fullName': 'Alice Nurse', 'tags': [], 'applications': []},
            ],
            'page': 1,
            'pageSize': 25,
            'hasMore': false,
          });
        }
        return s.call(r);
      }, permissions: ['ViewCandidates', 'ViewKanbanBoard', 'MoveTicketStage', 'EditCandidates']);
      await tapTab(tester, 'Candidates');
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('message-candidate')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('new-message-sheet')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('new-message-body')), 'Hello there');
      await tester.pump();
      await tester.tap(find.byKey(const Key('new-message-send')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', 'recruiter/conversations').single.body), {'ticketId': 't1', 'body': 'Hello there'});
      expect(find.byKey(const Key('reply-field')), findsOneWidget, reason: 'the thread opened');
      expect(find.text('Hello there'), findsOneWidget);
    });

    testWidgets('without EditCandidates there is no message button', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call);
      await tapTab(tester, 'Candidates');
      expect(find.byKey(const Key('message-candidate')), findsNothing);
    });
  });

  group('today wiring', () {
    Map<String, dynamic> feed() => todayJson(
          offerApprovals: [
            {'offerId': 'o1', 'ticketId': 't9', 'candidateId': 'c9', 'candidateName': 'Omar Offer', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'compensationAmount': 85000, 'compensationCurrency': 'USD', 'startDate': '2026-11-01T00:00:00Z', 'submittedAt': '2026-10-01T07:00:00Z'},
          ],
          interviewsToday: [
            {'interviewPanelId': 'p2', 'ticketId': 't7', 'candidateId': 'c7', 'candidateName': 'Priya Nair', 'jobId': 'job1', 'jobTitle': 'ER Nurse', 'scheduledStart': '2026-10-01T14:00:00Z', 'scheduledEnd': '2026-10-01T14:45:00Z'},
          ],
          unreadMessages: [
            {'conversationId': 'cv1', 'subject': 'Shift question', 'unreadCount': 2, 'lastMessageAt': '2026-10-01T08:00:00Z', 'lastMessagePreview': 'Can I swap?'},
          ],
        );

    testWidgets('the offer card opens Approvals and the feed refreshes on return', (tester) async {
      final s = Server()..today = feed();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await tester.tap(find.byKey(const Key('open-o1')));
      await tester.pumpAndSettle();
      expect(find.text('Approvals'), findsOneWidget);
      expect(find.byKey(const Key('offer-o1')), findsOneWidget);
      final before = s.log.where('GET', 'recruiter/today').length;
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'recruiter/today').length, before + 1);
    });

    testWidgets('the interview card opens Interviews', (tester) async {
      final s = Server()..today = feed();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await tester.tap(find.text('Priya Nair'));
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'recruiter/interviews'), hasLength(1));
    });

    testWidgets('the unread message card opens that conversation', (tester) async {
      final s = Server()..today = feed();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await tester.tap(find.byKey(const Key('open-cv1')));
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'recruiter/conversations/cv1'), hasLength(1));
      expect(find.byKey(const Key('reply-field')), findsOneWidget);
    });
  });

  group('hiring manager', () {
    Server managerServer() => Server()
      ..today = todayJson(hiringManager: true, toReview: [ticketJson(id: 'r1', candidateId: 'cr1', name: 'Rhea Review'), ticketJson(id: 'r2', candidateId: 'cr2', name: 'Raj Review')]);

    testWidgets('thumbs up records a review with a comment and the card leaves the feed', (tester) async {
      final s = managerServer();
      await pumpRecruiterApp(tester, handler: s.call, permissions: ['ViewCandidates'], physicalHeight: 5000);
      expect(find.text('Rhea Review'), findsOneWidget);
      await tester.tap(find.byKey(const Key('thumb-up-r1')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('review-sheet')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('review-comment')), 'Strong background');
      await tester.tap(find.byKey(const Key('review-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('Rhea Review'), findsNothing);
      expect(find.text('Raj Review'), findsOneWidget);
      expect(bodyOf(s.log.where('POST', 'tickets/r1/review').single), {'decision': 'ThumbsUp', 'comment': 'Strong background'});
    });

    testWidgets('thumbs down without a comment sends none; a failure puts the card back', (tester) async {
      final s = managerServer()..reviewStatus = 500;
      await pumpRecruiterApp(tester, handler: s.call, permissions: ['ViewCandidates'], physicalHeight: 5000);
      await tester.tap(find.byKey(const Key('thumb-down-r2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('review-confirm')));
      await tester.pumpAndSettle();
      expect(bodyOf(s.log.where('POST', 'tickets/r2/review').single), {'decision': 'ThumbsDown'});
      expect(find.text('Raj Review'), findsOneWidget, reason: 'rolled back');
      expect(find.byKey(const Key('retry-snackbar')), findsOneWidget);
    });

    testWidgets('recruiters do not get thumbs on their own cards', (tester) async {
      final s = Server()..today = todayJson(newApplicants: [ticketJson()]);
      await pumpRecruiterApp(tester, handler: s.call);
      expect(find.byKey(const Key('thumb-up-t1')), findsNothing);
    });
  });

  group('dynamic type, touch targets and screen readers', () {
    testWidgets('every M9 screen lays out at 2x text without overflow', (tester) async {
      final s = Server()
        ..today = todayJson(scorecardsOwed: [
          {'interviewPanelId': 'p1', 'ticketId': 't8', 'candidateId': 'c8', 'candidateName': 'Daniel Reyes', 'jobId': 'job1', 'jobTitle': 'Travel RN, Telemetry', 'interviewEndedAt': '2026-09-30T15:00:00Z'},
        ])
        ..interviews = interviewsJson(due: [interviewJson(panelId: 'p3', name: 'Dee Late', due: true, start: DateTime.now().subtract(const Duration(days: 1)))])
        ..replyStatus = 500;
      await pumpRecruiterApp(tester, handler: s.call, textScale: 2, physicalHeight: 8000);
      await openFromMore(tester, 'open-approvals');
      expect(tester.takeException(), isNull);
      await tester.tap(inCard('offer-o1', 'decision-reject'));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      await tester.pageBack();
      await tester.pumpAndSettle();
      await openFromMore(tester, 'open-interviews');
      expect(tester.takeException(), isNull);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tapTab(tester, 'Today');
      await tester.tap(find.byKey(const Key('score-p1')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tapTab(tester, 'Messages');
      expect(tester.takeException(), isNull);
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reply-field')), 'Will do, thanks for letting me know about the shift');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pumpAndSettle();
      expect(find.text('Not sent'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    testWidgets('decision, rating, join and reply controls are at least 48 dp', (tester) async {
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      await openFromMore(tester, 'open-approvals');
      for (final key in ['decision-approve', 'decision-reject']) {
        final size = tester.getSize(inCard('offer-o1', key));
        expect(size.height, greaterThanOrEqualTo(48), reason: key);
      }
      expect(tester.getSize(find.byKey(const Key('sign-Recruiter'))).height, greaterThanOrEqualTo(48));
      await tester.pageBack();
      await tester.pumpAndSettle();
      await openFromMore(tester, 'open-interviews');
      expect(tester.getSize(find.byKey(const Key('join-p1'))).height, greaterThanOrEqualTo(48));
      await tester.tap(find.byKey(const Key('scorecard-p1')));
      await tester.pumpAndSettle();
      expect(tester.getSize(find.byKey(const Key('rate-a1-Yes'))).height, greaterThanOrEqualTo(48));
      expect(tester.getSize(find.byKey(const Key('scorecard-submit'))).height, greaterThanOrEqualTo(48));
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tapTab(tester, 'Messages');
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      final send = tester.getSize(find.byKey(const Key('reply-send')));
      expect(send.width, greaterThanOrEqualTo(48));
      expect(send.height, greaterThanOrEqualTo(48));
    });

    testWidgets('screen readers get names for the decision buttons, ratings, rows and the tab badge', (tester) async {
      final handle = tester.ensureSemantics();
      final s = Server();
      await pumpRecruiterApp(tester, handler: s.call, physicalHeight: 5000);
      expect(find.bySemanticsLabel(RegExp('2 unread')), findsWidgets);
      await openFromMore(tester, 'open-approvals');
      expect(find.bySemanticsLabel('Approve the offer for Omar Offer'), findsOneWidget);
      expect(find.bySemanticsLabel('Reject the offer for Omar Offer'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await openFromMore(tester, 'open-interviews');
      await tester.tap(find.byKey(const Key('scorecard-p1')));
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel('Patient assessment: Strong yes'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tapTab(tester, 'Messages');
      expect(find.bySemanticsLabel(RegExp(r'^Alice Nurse, 2 unread\.')), findsOneWidget);
      handle.dispose();
    });
  });
}
