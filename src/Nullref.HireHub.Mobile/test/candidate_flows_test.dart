// M11: application detail, the interview slot picker and the offer, against an in-memory server.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/candidate/widgets/candidate_widgets.dart';
import 'package:intl/intl.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';

String clock(String iso) => DateFormat.jm().format(DateTime.parse(iso).toLocal());

Future<void> openFromHome(WidgetTester tester, String key) async {
  await tester.tap(find.byKey(Key(key)));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('Application detail', () {
    testWidgets('shows the status, what needs an answer, the interview, progress and the job', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await openFromHome(tester, 'application-a1');
      expect(find.text('ICU RN'), findsWidgets);
      expect(find.text('Mercy Hospital  ·  Dallas, TX'), findsOneWidget);
      expect(find.text('Interviewing'), findsWidgets);
      expect(find.text('Your contact: Rita Recruiter'), findsOneWidget);
      expect(find.text('Pick an interview time'), findsOneWidget);
      expect(find.text('UPCOMING INTERVIEWS'), findsOneWidget);
      expect(find.text('PROGRESS'), findsOneWidget);
      expect(find.text('Applied'), findsOneWidget);
      expect(find.text('Phone screen'), findsOneWidget);
      expect(find.text('Critical care'), findsOneWidget);
      expect(find.text('13 weeks'), findsOneWidget);
      expect(find.textContaining('<p>'), findsNothing, reason: 'HTML in the description is shown as text');
      expect(find.textContaining('Care for critically ill adults.'), findsOneWidget);
      expect(find.text('Message recruiter'), findsOneWidget);
    });

    testWidgets('the timeline lists the newest step first and only candidate-facing labels', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await openFromHome(tester, 'application-a1');
      double y(String t) => tester.getTopLeft(find.descendant(of: find.byType(StageTimeline), matching: find.text(t))).dy;
      expect(y('Interviewing') < y('Phone screen'), isTrue);
      expect(y('Phone screen') < y('Applied'), isTrue);
    });

    testWidgets('the pending action opens the slot picker and the detail reloads after Back', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await openFromHome(tester, 'application-a1');
      final before = s.log.where('GET', 'candidate/applications/a1').length;
      await tester.tap(find.byKey(const Key('attention-so1')));
      await tester.pumpAndSettle();
      expect(find.text('Interview time'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'candidate/applications/a1').length, before + 1);
    });

    testWidgets('Join opens the video link', (tester) async {
      final links = FakeLinks();
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, linkLauncher: links);
      await openFromHome(tester, 'application-a1');
      await tester.ensureVisible(find.byKey(const Key('join-upcoming')));
      await tester.tap(find.byKey(const Key('join-upcoming')));
      await tester.pump();
      expect(links.opened, ['https://meet.example.com/abc']);
    });

    testWidgets('a place instead of a video link is shown as text, with no Join', (tester) async {
      final s = CandidateServer()
        ..detail = detailJson(upcoming: [
          {'scheduledStart': '2026-10-06T14:00:00Z', 'scheduledEnd': '2026-10-06T14:45:00Z', 'location': 'Mercy Hospital, room 4'},
        ]);
      await pumpCandidateApp(tester, handler: s.call);
      await openFromHome(tester, 'application-a1');
      expect(find.byKey(const Key('join-upcoming')), findsNothing);
      expect(find.text('Mercy Hospital, room 4'), findsOneWidget);
    });

    testWidgets('Message recruiter opens the existing conversation about it', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await openFromHome(tester, 'application-a1');
      await tester.tap(find.byKey(const Key('message-recruiter')));
      await tester.pumpAndSettle();
      expect(s.log.requests.any((r) => r.url.path.endsWith('messages/conversations') && r.url.queryParameters['ticketId'] == 'a1'), isTrue);
      expect(find.text('Can you do Tuesday?'), findsWidgets);
      expect(find.byKey(const Key('reply-field')), findsOneWidget);
    });

    testWidgets('with no conversation yet it opens a new message about that application', (tester) async {
      final s = CandidateServer()..conversations = [];
      await pumpCandidateApp(tester, handler: s.call);
      await openFromHome(tester, 'application-a1');
      await tester.tap(find.byKey(const Key('message-recruiter')));
      await tester.pumpAndSettle();
      expect(find.text('New message'), findsOneWidget);
      expect(find.text('About ICU RN'), findsOneWidget);
      expect(find.byKey(const Key('compose-body')), findsOneWidget);
    });

    testWidgets('a closed application shows its outcome', (tester) async {
      final s = CandidateServer()
        ..detail = detailJson(application: applicationJson(stage: 'Not selected', kind: 'Rejected', outcome: 'Position filled'), upcoming: []);
      await pumpCandidateApp(tester, handler: s.call);
      await openFromHome(tester, 'application-a1');
      expect(find.text('Position filled'), findsOneWidget);
      expect(find.text('Not selected'), findsWidgets);
    });

    testWidgets('an application that is not yours says it is not found', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (RegExp(r'candidate/applications/a1$').hasMatch(r.url.path)) return json(problem('Not found', 404), 404);
        return s.call(r);
      });
      await openFromHome(tester, 'application-a1');
      expect(find.text('Application not found'), findsOneWidget);
    });

    testWidgets('a failed load has a retry', (tester) async {
      final s = CandidateServer();
      var fail = true;
      await pumpCandidateApp(tester, handler: (r) async {
        if (fail && RegExp(r'candidate/applications/a1$').hasMatch(r.url.path)) return json(problem('Server down', 500), 500);
        return s.call(r);
      });
      await openFromHome(tester, 'application-a1');
      expect(find.text('Server down'), findsOneWidget);
      fail = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Message recruiter'), findsOneWidget);
    });

    testWidgets('lays out at 2x text without overflow', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, textScale: 2, physicalHeight: 6000);
      await openFromHome(tester, 'application-a1');
      expect(tester.takeException(), isNull);
    });
  });

  group('Interview slot picker', () {
    Future<CandidateServer> open(WidgetTester tester, {CandidateServer? server, FakeLinks? links, FakeCalendar? calendar, double textScale = 1}) async {
      final s = server ?? CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, linkLauncher: links, calendarExporter: calendar, textScale: textScale);
      await openFromHome(tester, 'attention-so1');
      return s;
    }

    testWidgets('groups the times by day and asks to choose', (tester) async {
      await open(tester);
      expect(find.byKey(const Key('slot-s1')), findsOneWidget);
      expect(find.byKey(const Key('slot-s2')), findsOneWidget);
      expect(find.byKey(const Key('slot-s3')), findsOneWidget);
      expect(find.text(dayLabel(DateTime.parse('2026-10-06T14:00:00Z')).toUpperCase()), findsOneWidget);
      expect(find.textContaining('Choose by'), findsOneWidget);
      final confirm = tester.widget<FilledButton>(find.byKey(const Key('confirm-slot')));
      expect(confirm.onPressed, isNull, reason: 'nothing chosen yet');
      expect(find.text('Choose a time'), findsOneWidget);
    });

    testWidgets('choosing a time enables Confirm, choosing it again clears it', (tester) async {
      await open(tester);
      await tester.tap(find.byKey(const Key('slot-s2')));
      await tester.pump();
      expect(tester.widget<FilledButton>(find.byKey(const Key('confirm-slot'))).onPressed, isNotNull);
      expect(find.textContaining('Confirm '), findsOneWidget);
      await tester.tap(find.byKey(const Key('slot-s2')));
      await tester.pump();
      expect(tester.widget<FilledButton>(find.byKey(const Key('confirm-slot'))).onPressed, isNull);
    });

    testWidgets('confirming books the slot, then shows the booked interview with Join and Add to calendar', (tester) async {
      final links = FakeLinks();
      final calendar = FakeCalendar();
      final s = await open(tester, links: links, calendar: calendar);
      await tester.tap(find.byKey(const Key('slot-s2')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      expect(find.text('Book this interview?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      final post = s.log.where('POST', 'slot-offers/so1/select').single;
      expect(bodyJson(post), {'interviewSlotOptionId': 's2'});
      expect(find.byKey(const Key('slot-booked')), findsOneWidget);
      expect(find.text('Your interview is booked'), findsOneWidget);
      expect(find.byKey(const Key('slot-s1')), findsNothing, reason: 'the picker is gone');

      await tester.tap(find.byKey(const Key('join-interview')));
      await tester.pump();
      expect(links.opened, ['https://meet.example.com/abc']);

      await tester.tap(find.byKey(const Key('add-to-calendar')));
      await tester.pump();
      expect(calendar.added.single.title, 'Interview: ICU RN at Acme Staffing');
      expect(calendar.added.single.start.toUtc(), DateTime.utc(2026, 10, 6, 14));
      expect(calendar.added.single.location, 'https://meet.example.com/abc');
    });

    testWidgets('cancelling the confirmation books nothing', (tester) async {
      final s = await open(tester);
      await tester.tap(find.byKey(const Key('slot-s1')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', '/select'), isEmpty);
      expect(find.byKey(const Key('slot-s1')), findsOneWidget);
    });

    testWidgets('a calendar that cannot open says so', (tester) async {
      await open(tester, calendar: FakeCalendar(fail: true));
      await tester.tap(find.byKey(const Key('slot-s1')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-to-calendar')));
      await tester.pumpAndSettle();
      expect(find.text('Could not open your calendar. Try again.'), findsOneWidget);
    });

    testWidgets('an invitation that closed while choosing (409) reloads into the closed state with the reason', (tester) async {
      final s = CandidateServer();
      await open(tester, server: s);
      await tester.tap(find.byKey(const Key('slot-s1')));
      await tester.pump();
      s
        ..selectStatus = 409
        ..selectDetail = 'This invitation has expired.'
        ..slotOffer = slotOfferJson(expired: true);
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('slot-error')), findsOneWidget);
      expect(find.text('This invitation has expired.'), findsOneWidget);
      expect(find.byKey(const Key('slot-closed')), findsOneWidget);
      expect(find.text('This invitation has expired'), findsOneWidget);
      expect(find.byKey(const Key('slot-s1')), findsNothing);
      expect(find.byKey(const Key('confirm-slot')), findsNothing);
    });

    testWidgets('a time someone else took (409 while still open) keeps the picker with the message', (tester) async {
      final s = CandidateServer();
      await open(tester, server: s);
      await tester.tap(find.byKey(const Key('slot-s1')));
      await tester.pump();
      s
        ..selectStatus = 409
        ..selectDetail = 'That time is no longer available.';
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('That time is no longer available.'), findsOneWidget);
      expect(find.byKey(const Key('slot-s2')), findsOneWidget);
      expect(tester.widget<FilledButton>(find.byKey(const Key('confirm-slot'))).onPressed, isNull, reason: 'the stale choice is cleared');
    });

    testWidgets('a server error keeps the choice so it can be retried', (tester) async {
      final s = CandidateServer();
      await open(tester, server: s);
      await tester.tap(find.byKey(const Key('slot-s3')));
      await tester.pump();
      s.selectStatus = 500;
      s.selectDetail = 'Server down';
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('Server down'), findsOneWidget);
      expect(tester.widget<FilledButton>(find.byKey(const Key('confirm-slot'))).onPressed, isNotNull);
      s.selectStatus = 200;
      await tester.tap(find.byKey(const Key('confirm-slot')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('book-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('slot-booked')), findsOneWidget);
    });

    testWidgets('an expired invitation offers to message the recruiter', (tester) async {
      final s = CandidateServer()..slotOffer = slotOfferJson(expired: true);
      await open(tester, server: s);
      expect(find.text('This invitation has expired'), findsOneWidget);
      expect(find.byKey(const Key('confirm-slot')), findsNothing);
      await tester.tap(find.byKey(const Key('message-about-slot')));
      await tester.pumpAndSettle();
      expect(find.text('New message'), findsOneWidget);
      expect(find.text('About ICU RN'), findsOneWidget);
    });

    testWidgets('a cancelled invitation says so', (tester) async {
      final s = CandidateServer()..slotOffer = slotOfferJson(status: 'Cancelled');
      await open(tester, server: s);
      expect(find.text('This invitation was cancelled'), findsOneWidget);
    });

    testWidgets('an invitation already answered shows the chosen time', (tester) async {
      final s = CandidateServer()
        ..slotOffer = slotOfferJson(status: 'Fulfilled', options: [
          slotOptionJson('s1', '2026-10-06T14:00:00Z', '2026-10-06T14:45:00Z', selected: true),
          slotOptionJson('s2', '2026-10-06T16:00:00Z', '2026-10-06T16:45:00Z'),
        ]);
      await open(tester, server: s);
      expect(find.byKey(const Key('slot-booked')), findsOneWidget);
      expect(find.textContaining(clock('2026-10-06T14:00:00Z')), findsWidgets);
      expect(find.byKey(const Key('add-to-calendar')), findsOneWidget);
      expect(find.byKey(const Key('slot-s2')), findsNothing);
    });

    testWidgets('an invitation that is not yours says it is not found', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (RegExp(r'slot-offers/so1$').hasMatch(r.url.path)) return json(problem('Not found', 404), 404);
        return s.call(r);
      });
      await openFromHome(tester, 'attention-so1');
      expect(find.text('Invitation not found'), findsOneWidget);
    });

    testWidgets('slots are 48 dp, labelled with their date and selected state, and fit at 2x text', (tester) async {
      await open(tester, textScale: 2);
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('slot-s1'))).height, greaterThanOrEqualTo(48));
      final handle = tester.ensureSemantics();
      await tester.ensureVisible(find.byKey(const Key('slot-s1')));
      await tester.tap(find.byKey(const Key('slot-s1')));
      await tester.pump();
      final node = tester.getSemantics(find.byKey(const Key('slot-s1')));
      expect(node.label, contains(clock('2026-10-06T14:00:00Z')));
      expect(node.flagsCollection.isSelected.toBoolOrNull(), isTrue);
      handle.dispose();
    });
  });

  group('Offer', () {
    Future<CandidateServer> open(WidgetTester tester, {CandidateServer? server, double textScale = 1}) async {
      final s = server ?? CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, textScale: textScale, physicalHeight: 3000);
      await openFromHome(tester, 'attention-of1');
      return s;
    }

    testWidgets('shows the letter, the pay and the start date with Accept and Decline', (tester) async {
      await open(tester);
      expect(find.text('Your offer: Travel RN at Mercy Hospital'), findsOneWidget);
      expect(find.textContaining('We are delighted to offer you'), findsOneWidget);
      expect(find.textContaining('<p>'), findsNothing);
      expect(find.byKey(const Key('fact-Compensation')), findsOneWidget);
      expect(tester.widget<Text>(find.byKey(const Key('fact-Compensation'))).data, r'$2,250.50');
      expect(tester.widget<Text>(find.byKey(const Key('fact-Start date'))).data, dateLabel(DateTime.parse('2026-11-02T00:00:00Z')));
      expect(find.text('Waiting for your answer'), findsOneWidget);
      expect(find.byKey(const Key('offer-accept')), findsOneWidget);
      expect(find.byKey(const Key('offer-decline')), findsOneWidget);
    });

    testWidgets('Accept needs a typed name, then signs and shows the confirmation', (tester) async {
      final s = await open(tester);
      await tester.tap(find.byKey(const Key('offer-accept')));
      await tester.pumpAndSettle();
      expect(find.text('Accept this offer'), findsOneWidget);
      expect(tester.widget<FilledButton>(find.byKey(const Key('sign-accept'))).onPressed, isNull);
      await tester.enterText(find.byKey(const Key('sign-name')), 'N');
      await tester.pump();
      expect(tester.widget<FilledButton>(find.byKey(const Key('sign-accept'))).onPressed, isNull, reason: 'one letter is not a name');
      await tester.enterText(find.byKey(const Key('sign-name')), '  Nora Nightingale ');
      await tester.pump();
      await tester.tap(find.byKey(const Key('sign-accept')));
      await tester.pumpAndSettle();
      expect(bodyJson(s.log.where('POST', 'offers/of1/accept').single), {'signedByName': 'Nora Nightingale'});
      expect(find.byKey(const Key('offer-accepted')), findsOneWidget);
      expect(find.text('Offer accepted. Congratulations!'), findsOneWidget);
      expect(find.textContaining('Signed by Nora Nightingale'), findsOneWidget);
      expect(find.byKey(const Key('offer-accept')), findsNothing);
      expect(find.byKey(const Key('offer-decline')), findsNothing);
    });

    testWidgets('closing the signing sheet accepts nothing', (tester) async {
      final s = await open(tester);
      await tester.tap(find.byKey(const Key('offer-accept')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', '/accept'), isEmpty);
      expect(find.byKey(const Key('offer-accept')), findsOneWidget);
    });

    testWidgets('Decline with a reason sends it', (tester) async {
      final s = await open(tester);
      await tester.tap(find.byKey(const Key('offer-decline')));
      await tester.pumpAndSettle();
      expect(find.text('Decline this offer?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('reason-dr2')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('decline-confirm')));
      await tester.pumpAndSettle();
      expect(bodyJson(s.log.where('POST', 'offers/of1/decline').single), {'offerDeclineReasonId': 'dr2'});
      expect(find.byKey(const Key('offer-declined')), findsOneWidget);
      expect(find.text('Offer declined'), findsOneWidget);
      expect(find.byKey(const Key('offer-accept')), findsNothing);
    });

    testWidgets('the reason is optional', (tester) async {
      final s = await open(tester);
      await tester.tap(find.byKey(const Key('offer-decline')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('decline-confirm')));
      await tester.pumpAndSettle();
      expect(bodyJson(s.log.where('POST', 'offers/of1/decline').single), {'offerDeclineReasonId': null});
      expect(find.byKey(const Key('offer-declined')), findsOneWidget);
    });

    testWidgets('Keep my offer declines nothing', (tester) async {
      final s = await open(tester);
      await tester.tap(find.byKey(const Key('offer-decline')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Keep my offer'));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', '/decline'), isEmpty);
    });

    testWidgets('an offer withdrawn while reading (409) reloads and explains', (tester) async {
      final s = await open(tester);
      s
        ..offerStatus = 409
        ..offerDetail = 'This offer is no longer open.'
        ..offer = offerLetterJson(status: 'Rescinded');
      await tester.tap(find.byKey(const Key('offer-accept')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('sign-name')), 'Nora Nightingale');
      await tester.pump();
      await tester.tap(find.byKey(const Key('sign-accept')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-error')), findsOneWidget);
      expect(find.text('This offer is no longer open.'), findsOneWidget);
      expect(find.byKey(const Key('offer-accept')), findsNothing, reason: 'the reloaded offer is closed');
      expect(find.text('Closed'), findsOneWidget);
    });

    testWidgets('a server error leaves the offer open to try again', (tester) async {
      final s = await open(tester);
      s
        ..offerStatus = 500
        ..offerDetail = 'Server down';
      await tester.tap(find.byKey(const Key('offer-decline')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('decline-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('Server down'), findsOneWidget);
      expect(tester.widget<FilledButton>(find.byKey(const Key('offer-accept'))).onPressed, isNotNull);
    });

    testWidgets('an offer already accepted shows who signed and when, with no actions', (tester) async {
      final s = CandidateServer()..offer = offerLetterJson(status: 'Accepted', signedBy: 'Nora Nightingale', signedAt: '2026-10-02T10:00:00Z');
      await open(tester, server: s);
      expect(find.text('You accepted this offer'), findsOneWidget);
      expect(find.textContaining('Signed by Nora Nightingale on'), findsOneWidget);
      expect(find.byKey(const Key('offer-accept')), findsNothing);
    });

    testWidgets('an offer that is not available says so', (tester) async {
      final s = CandidateServer()..offerStatus = 404;
      await open(tester, server: s);
      expect(find.text('Offer not available'), findsOneWidget);
    });

    testWidgets('actions are 48 dp and the screen fits at 2x text', (tester) async {
      await open(tester, textScale: 2);
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('offer-accept'))).height, greaterThanOrEqualTo(48));
      expect(tester.getSize(find.byKey(const Key('offer-decline'))).height, greaterThanOrEqualTo(48));
    });
  });
}
