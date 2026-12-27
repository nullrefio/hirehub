// M15: job matches (Home section, Job matches screen, "I'm interested") against an in-memory server.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/candidate/models/job_match_models.dart';
import 'package:hirehub_mobile/core/api/api_exception.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/job_match_fakes.dart';

Future<void> _openFromHome(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('see-all-matches')));
  await tester.pumpAndSettle();
}

Future<void> _openSheet(WidgetTester tester, String jobId) async {
  await tester.tap(find.byKey(Key('job-match-$jobId')));
  await tester.pumpAndSettle();
}

Future<void> _sendInterest(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('interest-button')));
  await tester.pumpAndSettle();
  expect(find.byKey(const Key('interest-confirm')), findsOneWidget);
  await tester.tap(find.byKey(const Key('interest-send')));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('models', () {
    test('a match parses with its reasons and shows pay, length and place', () {
      final m = JobMatch.fromJson(matchJson('j1', 'ICU RN, nights'));
      expect(m.matchReasons, ['Your specialty: ICU', 'Fits your dates']);
      expect(m.whereLine, 'Mercy Hospital  ·  Dallas, TX');
      expect(m.payLabel, '\$62-\$68/hr');
      expect(m.durationLabel, '13 weeks');
      expect(m.alreadyInterested, isFalse);
      final done = m.asInterested('a9');
      expect(done.alreadyInterested, isTrue);
      expect(done.applicationId, 'a9');
      expect(done.title, m.title);
    });

    test('pay labels cover one value, open ends, cents, thousands and no pay', () {
      String? pay(double? lo, double? hi, [String? period = 'Annual', String cur = 'USD']) =>
          JobMatch.fromJson({...matchJson('j', 't'), 'compensationMin': lo, 'compensationMax': hi, 'compensationPeriod': period, 'compensationCurrency': cur}).payLabel;
      expect(pay(55, 55, 'Hourly'), '\$55/hr');
      expect(pay(60, null, 'Weekly'), 'From \$60/wk');
      expect(pay(null, 70, 'Daily'), 'Up to \$70/day');
      expect(pay(62.5, 62.5, 'Hourly'), '\$62.50/hr');
      expect(pay(120000, 135000), '\$120,000-\$135,000/yr');
      expect(pay(null, null), isNull);
      expect(pay(50, 60, null, 'CAD'), 'CAD 50-CAD 60');
      expect(JobMatch.fromJson({...matchJson('j', 't'), 'durationWeeks': 1}).durationLabel, '1 week');
    });

    test('a page and an interest result parse', () {
      final page = JobMatchPage.fromJson(matchPageJson([matchJson('j1', 'A')], hasMore: true, hasAvailability: false));
      expect(page.items, hasLength(1));
      expect(page.hasMore, isTrue);
      expect(page.hasAvailability, isFalse);
      final r = JobInterestResult.fromJson({'jobId': 'j1', 'applicationId': 'a1', 'alreadyInterested': true});
      expect(r.alreadyInterested, isTrue);
    });
  });

  group('Home section', () {
    testWidgets('shows "Assignments that match you" with the best matches and their tags', (tester) async {
      final s = JobMatchServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      expect(find.byKey(const Key('matches-section')), findsOneWidget);
      expect(find.text('ASSIGNMENTS THAT MATCH YOU'), findsOneWidget);
      expect(find.text('ICU RN, nights'), findsOneWidget);
      expect(find.text('Your specialty: ICU'), findsOneWidget);
      expect(find.text('Fits your dates'), findsOneWidget);
      expect(find.text('\$62-\$68/hr  ·  Starts Mon, Nov 2  ·  13 weeks'), findsOneWidget);
    });

    testWidgets('a candidate without availability gets a prompt that opens the availability screen', (tester) async {
      final s = JobMatchServer(hasAvailability: false);
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      expect(find.byKey(const Key('matches-section')), findsNothing);
      expect(find.byKey(const Key('matches-setup-card')), findsOneWidget);
      await tester.tap(find.byKey(const Key('matches-set-availability')));
      await tester.pumpAndSettle();
      expect(find.text('Availability & preferences'), findsOneWidget);
    });

    testWidgets('no matches, a failed call or the feature switched off leave Home as it was', (tester) async {
      final none = JobMatchServer(matches: []);
      await pumpCandidateApp(tester, handler: none.call);
      expect(find.byKey(const Key('matches-section')), findsNothing);
      expect(find.byKey(const Key('matches-setup-card')), findsNothing);
      expect(find.text('Your applications'.toUpperCase()), findsOneWidget);
      await tester.pumpWidget(const SizedBox());

      final broken = JobMatchServer()..matchesStatus = 500;
      await pumpCandidateApp(tester, handler: broken.call);
      expect(find.byKey(const Key('matches-section')), findsNothing);
      expect(find.text('Your applications'.toUpperCase()), findsOneWidget);
    });

    testWidgets('a card opens the details sheet; See all opens the screen', (tester) async {
      final s = JobMatchServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      expect(find.byKey(const Key('job-match-sheet')), findsOneWidget);
      expect(find.text('Thirteen-week travel contract in a 28-bed ICU.'), findsOneWidget);
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();
      await _openFromHome(tester);
      expect(find.text('Job matches'), findsOneWidget);
      expect(find.byKey(const Key('job-match-j2')), findsOneWidget);
    });
  });

  group('Job matches screen', () {
    testWidgets('lists every match with tags, and Interested on the ones already sent', (tester) async {
      final s = JobMatchServer(matches: [matchJson('j1', 'ICU RN, nights', interested: true, applicationId: 'a1'), matchJson('j2', 'Telemetry RN')]);
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('job-match-list')), findsOneWidget);
      expect(find.text('Interested'), findsOneWidget);
      expect(find.byKey(const Key('job-match-j2')), findsOneWidget);
    });

    testWidgets('without availability the empty state points to Availability & preferences', (tester) async {
      final s = JobMatchServer(hasAvailability: false);
      await pumpCandidateApp(tester, handler: s.call);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      expect(find.text('Tell us when you can work'), findsOneWidget);
      await tester.tap(find.text('Set availability'));
      await tester.pumpAndSettle();
      expect(find.text('Availability & preferences'), findsOneWidget);
    });

    testWidgets('with availability but nothing open it says so and offers to review preferences', (tester) async {
      final s = JobMatchServer(matches: []);
      await pumpCandidateApp(tester, handler: s.call);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      expect(find.text('No matches right now'), findsOneWidget);
      expect(find.text('Review preferences'), findsOneWidget);
    });

    testWidgets('a failed load shows the error with Try again', (tester) async {
      final s = JobMatchServer()..matchesStatus = 500;
      await pumpCandidateApp(tester, handler: s.call);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      expect(find.text('Try again'), findsOneWidget);
      s.matchesStatus = 200;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('job-match-list')), findsOneWidget);
    });

    testWidgets('the next page loads when the list is at the end', (tester) async {
      final s = JobMatchServer(matches: [matchJson('j1', 'First')])
        ..morePages = {
          2: [matchJson('j9', 'Second page job')],
        };
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await tapTab(tester, 'Applications');
      await tester.tap(find.byKey(const Key('open-job-matches')));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.byKey(const Key('job-match-j9')), 300, scrollable: find.byType(Scrollable).last);
      expect(s.log.requests.where((r) => r.url.path.endsWith('job-matches') && r.url.queryParameters['page'] == '2'), hasLength(1));
    });

    testWidgets('the Applications link is hidden when the feature is off', (tester) async {
      final s = JobMatchServer();
      s.candidate.home = homeJson();
      await pumpCandidateApp(tester, handler: (r) async {
        if (r.url.path.endsWith('meta/app-config')) return json({'minSupportedVersion': '1.0.0', 'features': {'JobMatches': false}, 'supportEmail': 'support@hirehub.cc'});
        return s.call(r);
      });
      expect(find.byKey(const Key('matches-section')), findsNothing);
      await tapTab(tester, 'Applications');
      expect(find.byKey(const Key('open-job-matches')), findsNothing);
    });
  });

  group("I'm interested", () {
    testWidgets('asks to confirm, sends once, shows success and the card becomes Interested', (tester) async {
      final s = JobMatchServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await tester.tap(find.byKey(const Key('interest-button')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('interest-cancel')));
      await tester.pumpAndSettle();
      expect(s.interestCalls, 0);
      await _sendInterest(tester);
      expect(s.interestCalls, 1);
      expect(s.log.where('POST', 'candidate/jobs/j1/interest'), hasLength(1));
      expect(find.text('Your interest is sent'), findsOneWidget);
      await tester.tap(find.byKey(const Key('view-application')));
      await tester.pumpAndSettle();
      expect(find.text('Interviewing'), findsWidgets);
    });

    testWidgets('a repeat answer says you already applied', (tester) async {
      final s = JobMatchServer()..interestAlready = true;
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await _sendInterest(tester);
      expect(find.text('You already applied'), findsOneWidget);
    });

    testWidgets('a job already marked interested shows the application link and no button', (tester) async {
      final s = JobMatchServer(matches: [matchJson('j1', 'ICU RN, nights', interested: true, applicationId: 'a1')]);
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      expect(find.byKey(const Key('interest-button')), findsNothing);
      expect(find.byKey(const Key('view-application')), findsOneWidget);
    });

    testWidgets('409 is treated as already applied', (tester) async {
      final s = JobMatchServer()..interestFailure = (409, 'already_applied', 'You already applied.');
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await _sendInterest(tester);
      expect(find.text('You already applied'), findsOneWidget);
    });

    testWidgets('422 resume_required explains what to do and allows another try', (tester) async {
      final s = JobMatchServer()..interestFailure = (422, 'resume_required', 'A resume is needed.');
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await _sendInterest(tester);
      expect(find.byKey(const Key('interest-resume-required')), findsOneWidget);
      expect(find.text('A resume is needed first'), findsOneWidget);
      s.interestFailure = null;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('interest-send')));
      await tester.pumpAndSettle();
      expect(find.text('Your interest is sent'), findsOneWidget);
    });

    testWidgets('422 questions_required says the job cannot be sent in one tap', (tester) async {
      final s = JobMatchServer()..interestFailure = (422, 'questions_required', 'This job asks questions.');
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await _sendInterest(tester);
      expect(find.byKey(const Key('interest-questions-required')), findsOneWidget);
    });

    testWidgets('404 says the job closed and drops it from the list', (tester) async {
      final s = JobMatchServer()..interestFailure = (404, null, 'Job not found.');
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await _sendInterest(tester);
      expect(find.byKey(const Key('interest-closed')), findsOneWidget);
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('job-match-j1')), findsNothing);
    });

    testWidgets('any other failure keeps the button so it can be retried', (tester) async {
      final s = JobMatchServer()..interestFailure = (500, null, 'Server down');
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3200);
      await _openSheet(tester, 'j1');
      await _sendInterest(tester);
      expect(find.byKey(const Key('interest-failed')), findsOneWidget);
      expect(find.text('Server down'), findsOneWidget);
      expect(find.text('Try again'), findsOneWidget);
    });
  });

  test('ApiException carries the problem code and the extra members', () {
    const e = ApiException(409, 'x', code: 'duplicate_candidate', extra: {'existingCandidateId': 'c1'});
    expect(e.code, 'duplicate_candidate');
    expect(e.extra['existingCandidateId'], 'c1');
    expect(const ApiException(500, 'x').code, isNull);
  });
}
