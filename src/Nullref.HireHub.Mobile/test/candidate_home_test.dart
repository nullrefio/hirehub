// M11: candidate models, the shell, Home and the Applications tab, against an in-memory server.
import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/candidate/models/candidate_models.dart';
import 'package:hirehub_mobile/candidate/services/device_actions.dart';
import 'package:hirehub_mobile/candidate/widgets/letter_text.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';

void main() {
  setUpAll(useTestFonts);

  group('models', () {
    test('home and application parse, unknown enums fall back', () {
      final home = CandidateHome.fromJson(homeJson());
      expect(home.firstName, 'Nora');
      expect(home.needsAttention.map((a) => a.kind), [PendingActionKind.scheduleInterview, PendingActionKind.respondToOffer]);
      expect(home.activeApplications.first.pendingActions.single.referenceId, 'so1');
      final odd = CandidateApplication.fromJson(applicationJson(kind: 'Mystery'));
      expect(odd.stageKind, CandidateStageKind.active);
      expect(CandidateStageKind.hired.isClosed, isTrue);
      expect(CandidateStageKind.onHold.isClosed, isFalse);
      expect(PendingActionKind.parse('Other'), isNull);
    });

    test('place joins the facility and location, skipping blanks', () {
      expect(CandidateApplication.fromJson(applicationJson()).place, 'Mercy Hospital  ·  Dallas, TX');
      expect(CandidateApplication.fromJson(applicationJson(facility: null)).place, 'Dallas, TX');
      expect(CandidateApplication.fromJson(applicationJson(facility: '', location: null)).place, '');
    });

    test('detail, slot offer, offer and thread parse', () {
      final d = ApplicationDetail.fromJson(detailJson());
      expect(d.timeline, hasLength(3));
      expect(d.job.durationWeeks, 13);
      expect(d.upcomingInterviews.single.location, startsWith('https://'));
      final o = SlotOffer.fromJson(slotOfferJson());
      expect(o.isOpen, isTrue);
      expect(SlotOffer.fromJson(slotOfferJson(expired: true)).isOpen, isFalse);
      expect(SlotOffer.fromJson(slotOfferJson(status: 'Fulfilled', options: [slotOptionJson('s1', '2026-10-06T14:00:00Z', '2026-10-06T14:45:00Z', selected: true)])).selected!.id, 's1');
      final offer = CandidateOffer.fromJson(offerLetterJson());
      expect(offer.isOpen, isTrue);
      expect(offer.declineReasons, hasLength(2));
      expect(CandidateOffer.fromJson(offerLetterJson(status: 'Rescinded')).status, CandidateOfferStatus.other);
      final thread = ConversationThread.fromJson(threadJson());
      expect(thread.summary.otherNames, 'Rita Recruiter');
      expect(thread.messages.where((m) => m.isMine), hasLength(1));
      expect(ConversationSummary.fromJson({...conversationItemJson(), 'participants': []}).otherNames, 'Your recruiter');
    });
  });

  group('helpers', () {
    test('letters turn simple HTML into readable text', () {
      expect(plainFromHtml('<p>Dear Nora,</p><p>Welcome &amp; congratulations.</p>'), 'Dear Nora,\n\nWelcome & congratulations.');
      expect(plainFromHtml('Plain text\nstays'), 'Plain text\nstays');
      expect(plainFromHtml('<ul><li>One</li><li>Two</li></ul>'), '• One\n• Two');
      expect(plainFromHtml('<script>alert(1)</script>Hello<br/>there'), 'alert(1)Hello\nthere');
    });

    test('join links are web links only', () {
      expect(LinkLauncher.webLink('https://meet.example.com/x'), isNotNull);
      expect(LinkLauncher.webLink('javascript:alert(1)'), isNull);
      expect(LinkLauncher.webLink('Mercy Hospital, room 4'), isNull);
      expect(LinkLauncher.webLink(null), isNull);
      expect(LinkLauncher.webLink('ftp://x.example.com'), isNull);
    });

    test('the .ics has CRLF lines, UTC times and escaped text', () {
      final ics = buildIcs(CalendarEvent(
        id: 'so1',
        title: 'Interview: ICU RN, Nights; at Acme',
        start: DateTime.utc(2026, 10, 6, 14),
        end: DateTime.utc(2026, 10, 6, 14, 45),
        location: 'https://meet.example.com/abc',
      ));
      expect(ics, startsWith('BEGIN:VCALENDAR\r\n'));
      expect(ics, endsWith('END:VCALENDAR\r\n'));
      expect(ics, contains('DTSTART:20261006T140000Z\r\n'));
      expect(ics, contains('DTEND:20261006T144500Z\r\n'));
      expect(ics, contains('SUMMARY:Interview: ICU RN\\, Nights\\; at Acme\r\n'));
      expect(ics, contains('UID:so1@hirehub.cc'));
      expect(ics, contains('LOCATION:https://meet.example.com/abc'));
    });
  });

  group('shell', () {
    testWidgets('five tabs, with the unread count on Messages', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      final bar = find.byType(NavigationBar);
      for (final label in ['Home', 'Applications', 'Documents', 'Messages', 'Profile']) {
        expect(find.descendant(of: bar, matching: find.text(label)), findsOneWidget);
      }
      expect(find.byKey(const Key('messages-badge')), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('messages-badge')), matching: find.text('2')), findsOneWidget);
    });

    testWidgets('no badge when nothing is unread', (tester) async {
      final s = CandidateServer()..unread = 0;
      await pumpCandidateApp(tester, handler: s.call);
      expect(find.byKey(const Key('messages-badge')), findsNothing);
    });
  });

  group('Home', () {
    testWidgets('greets with the agency and lists what needs attention and the active applications', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3600);
      expect(find.textContaining('Nora'), findsOneWidget);
      expect(find.text('Acme Staffing'), findsNWidgets(2), reason: 'the greeting card and the agency switcher pill');
      expect(find.text('NEEDS YOUR ATTENTION'), findsOneWidget);
      expect(find.text('Pick an interview time'), findsOneWidget);
      expect(find.text('Respond to your offer'), findsOneWidget);
      expect(find.text('Reply by Fri, Oct 9'), findsNWidgets(2));
      expect(find.text('YOUR APPLICATIONS'), findsOneWidget);
      expect(find.byKey(const Key('application-a1')), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('application-a1')), matching: find.text('Interviewing')), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('application-a2')), matching: find.text('Offer')), findsOneWidget);
    });

    testWidgets('the interview card opens the slot picker and the offer card the offer', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await tester.tap(find.byKey(const Key('attention-so1')));
      await tester.pumpAndSettle();
      expect(find.text('Interview time'), findsOneWidget);
      expect(find.byKey(const Key('slot-s1')), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('attention-of1')));
      await tester.pumpAndSettle();
      expect(find.text('Your offer'), findsOneWidget);
      expect(find.byKey(const Key('offer-accept')), findsOneWidget);
    });

    testWidgets('an application opens its detail and Back returns to Home', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await tester.tap(find.byKey(const Key('application-a1')));
      await tester.pumpAndSettle();
      expect(find.text('Application'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('YOUR APPLICATIONS'), findsOneWidget);
    });

    testWidgets('with nothing in progress it says so', (tester) async {
      final s = CandidateServer()..home = homeJson(attention: [], active: []);
      await pumpCandidateApp(tester, handler: s.call);
      expect(find.text('NEEDS YOUR ATTENTION'), findsNothing);
      expect(find.text('Nothing in progress'), findsOneWidget);
      expect(find.byKey(const Key('see-all-applications')), findsNothing);
    });

    testWidgets('a skeleton shows while loading, then the content', (tester) async {
      final gate = Completer<void>();
      final s = CandidateServer();
      await pumpCandidateApp(tester, settle: false, handler: (r) async {
        if (r.url.path.endsWith('candidate/home')) await gate.future;
        return s.call(r);
      });
      await tester.pump(const Duration(milliseconds: 100));
      await tester.pump(const Duration(milliseconds: 100));
      expect(find.byKey(const Key('home-skeleton')), findsOneWidget);
      gate.complete();
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('home-skeleton')), findsNothing);
      expect(find.text('Pick an interview time'), findsOneWidget);
    });

    testWidgets('an error shows a retry that loads again', (tester) async {
      final s = CandidateServer()..homeStatus = 500;
      await pumpCandidateApp(tester, handler: s.call);
      expect(find.text('Something went wrong'), findsOneWidget);
      s.homeStatus = 200;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Pick an interview time'), findsOneWidget);
    });

    testWidgets('pull to refresh reloads, and a failed refresh keeps the screen with a hint', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      expect(s.log.where('GET', 'candidate/home'), hasLength(1));
      s.homeStatus = 503;
      await tester.fling(find.byType(ListView).first, const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'candidate/home'), hasLength(2));
      expect(find.text('Could not refresh. Showing the last update.'), findsOneWidget);
      expect(find.text('Pick an interview time'), findsOneWidget);
    });

    testWidgets('See all goes to the Applications tab', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await tester.tap(find.byKey(const Key('see-all-applications')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('application-a3')), findsOneWidget);
    });
  });

  group('Applications', () {
    testWidgets('lists every application, those needing an answer first', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await tapTab(tester, 'Applications');
      final keys = ['application-a2', 'application-a1', 'application-a3'];
      final tops = [for (final k in keys) tester.getTopLeft(find.byKey(Key(k))).dy];
      expect(tops, [...tops]..sort(), reason: 'offer (needs an answer, newest), interview (needs an answer), then the closed one');
      expect(find.text('Not selected'), findsOneWidget);
      expect(find.text('Action needed'), findsNWidgets(2));
    });

    testWidgets('an empty list has an empty state', (tester) async {
      final s = CandidateServer()..applications = [];
      await pumpCandidateApp(tester, handler: s.call);
      await tapTab(tester, 'Applications');
      expect(find.text('No applications yet'), findsOneWidget);
    });

    testWidgets('tapping one opens its detail and the list reloads on return', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('application-a1')));
      await tester.pumpAndSettle();
      expect(find.text('Application'), findsOneWidget);
      final before = s.log.where('GET', 'candidate/applications').length;
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'candidate/applications').length, before + 1);
    });
  });

  group('accessibility', () {
    testWidgets('Home and Applications lay out at 2x text without overflow', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, textScale: 2);
      expect(tester.takeException(), isNull);
      await tapTab(tester, 'Applications');
      expect(tester.takeException(), isNull);
    });

    testWidgets('cards are tappable at 48 dp and carry screen-reader labels', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      expect(tester.getSize(find.byKey(const Key('attention-so1'))).height, greaterThanOrEqualTo(48));
      expect(tester.getSize(find.byKey(const Key('application-a1'))).height, greaterThanOrEqualTo(48));
      final handle = tester.ensureSemantics();
      expect(find.bySemanticsLabel(RegExp('Pick an interview time. ICU RN')), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp(r'ICU RN\. .*Status Interviewing')), findsOneWidget);
      handle.dispose();
    });
  });
}
