// M14: candidate availability (Home card, Profile screen), the job credential checklist on an
// application, and both on the recruiter's candidate card, against an in-memory server.
import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/deeplink/deep_link.dart';
import 'package:hirehub_mobile/core/models/availability_models.dart';
import 'package:hirehub_mobile/core/models/notification_models.dart';
import 'package:hirehub_mobile/recruiter/models/recruiter_models.dart';

import 'helpers/availability_fakes.dart';
import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

Map<String, dynamic> _bodyOf(AvailabilityServer s, String method) => jsonDecode(s.log.requests.lastWhere((r) => r.method == method && r.url.path.endsWith('candidate/availability')).body) as Map<String, dynamic>;

Future<void> openFromHome(WidgetTester tester, String key) async {
  await tester.tap(find.byKey(Key(key)));
  await tester.pumpAndSettle();
}

Future<void> _openAvailability(WidgetTester tester) async {
  await tapTab(tester, 'Profile');
  await tester.tap(find.byKey(const Key('open-availability')));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('models', () {
    test('availability parses, summarises and serialises', () {
      final a = CandidateAvailability.fromJson(availabilityJson());
      expect(a.exists, isTrue);
      expect(a.windows.single.from, DateTime(2026, 11, 2));
      expect(a.shift, ShiftPreference.night);
      expect(a.weeksLabel, '13-26 weeks');
      expect(a.rateLabel, '\$60/hr');
      expect(a.summary, 'Nights  ·  TX, CA  ·  13-26 weeks  ·  \$60/hr  ·  ICU  ·  Local or travel');
      final body = a.toSaveJson();
      expect(body['windows'], [
        {'from': '2026-11-02', 'to': '2027-02-01'},
      ]);
      expect(body['shift'], 'Night');
      expect(body['travelPreference'], 'Both');
      expect(body.containsKey('exists'), isFalse);
    });

    test('an empty answer has no summary, no pay period without a rate and blank notes become null', () {
      final empty = CandidateAvailability.fromJson(availabilityJson(exists: false));
      expect(empty.exists, isFalse);
      expect(empty.summary, '');
      expect(empty.weeksLabel, isNull);
      const withPeriodOnly = CandidateAvailability(ratePeriod: RatePeriod.hourly, notes: '   ');
      expect(withPeriodOnly.toSaveJson()['ratePeriod'], isNull);
      expect(withPeriodOnly.toSaveJson()['notes'], isNull);
      expect(const CandidateAvailability(minWeeks: 8).weeksLabel, 'At least 8 weeks');
      expect(const CandidateAvailability(maxWeeks: 13).weeksLabel, 'Up to 13 weeks');
      expect(const CandidateAvailability(minWeeks: 8, maxWeeks: 8).weeksLabel, '8 weeks');
      expect(const CandidateAvailability(minRate: 62.5, ratePeriod: RatePeriod.weekly).rateLabel, '\$62.50/wk');
    });

    test('the checklist keeps the server counts and unknown states fall back to missing', () {
      final c = CredentialChecklist.fromJson(checklistJson());
      expect(c.requiredCount, 3);
      expect(c.doneCount, 1);
      expect(c.isComplete, isFalse);
      expect(c.items.map((i) => i.state), [ChecklistState.verified, ChecklistState.rejected, ChecklistState.missing, ChecklistState.missing]);
      expect(c.items.last.isRequired, isFalse);
      expect(ChecklistState.parse('Mystery'), ChecklistState.missing);
      expect(CredentialChecklist.fromJson(checklistJson(items: [], required: 0, done: 0, verified: 0)).isEmpty, isTrue);
      expect(CredentialChecklist.fromJson(checklistJson(required: 2, done: 2)).isComplete, isTrue);
    });

    test('the recruiter card carries availability and checklists, and defaults to none', () {
      final plain = CandidateCard.fromJson(candidateCardJson());
      expect(plain.availability.exists, isFalse);
      expect(plain.checklists, isEmpty);
      final card = CandidateCard.fromJson({
        ...candidateCardJson(),
        'availability': availabilityJson(),
        'checklists': [
          {'ticketId': 't1', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'checklist': checklistJson()},
        ],
      });
      expect(card.availability.summary, contains('Nights'));
      expect(card.checklists.single.checklist.doneCount, 1);
      expect(card.copyWith(notesTotal: 3).checklists, hasLength(1));
      expect(card.copyWith(notesTotal: 3).availability.exists, isTrue);
    });

    test('the reminder opens the availability screen', () {
      expect(NotificationType.parse('AvailabilityCheck'), NotificationType.availabilityCheck);
      final target = mapNotificationRoute('/candidate/availability')!;
      expect(target.location, '/c/availability');
    });

    test('the weekly job-match digest opens the Job matches screen', () {
      expect(NotificationType.parse('JobMatches'), NotificationType.jobMatches);
      expect(mapNotificationRoute('/candidate/job-matches')!.location, '/c/job-matches');
    });
  });

  group('Home card', () {
    testWidgets('a stale answer shows "Is this still right?" and one tap confirms it and drops the card', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson(stale: true, days: 45));
      await pumpCandidateApp(tester, handler: s.call);
      expect(find.byKey(const Key('availability-card')), findsOneWidget);
      expect(find.text('Is this still right?'), findsOneWidget);
      expect(find.textContaining('You last confirmed your availability on'), findsOneWidget);
      await tester.tap(find.byKey(const Key('availability-still-accurate')));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', 'candidate/availability/confirm'), hasLength(1));
      expect(find.text('Thanks, your availability is confirmed.'), findsOneWidget);
      expect(find.byKey(const Key('availability-card')), findsNothing);
    });

    testWidgets('Update opens the screen and the card is gone after saving', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson(stale: true));
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await tester.tap(find.byKey(const Key('availability-update')));
      await tester.pumpAndSettle();
      expect(find.text('Availability & preferences'), findsOneWidget);
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      expect(s.log.where('PUT', 'candidate/availability'), hasLength(1));
      expect(find.byKey(const Key('availability-card')), findsNothing);
    });

    testWidgets('a fresh answer, no answer yet, or the feature switched off shows no card', (tester) async {
      final fresh = AvailabilityServer(availability: availabilityJson(), homeStale: false);
      await pumpCandidateApp(tester, handler: fresh.call);
      expect(find.byKey(const Key('availability-card')), findsNothing);
      await tester.pumpWidget(const SizedBox());

      final off = AvailabilityServer(availability: availabilityJson(stale: true));
      off.wallet.features = {'Availability': false};
      await pumpCandidateApp(tester, handler: off.call);
      expect(find.byKey(const Key('availability-card')), findsNothing);
      await tapTab(tester, 'Profile');
      expect(find.byKey(const Key('open-availability')), findsNothing);
    });

    testWidgets('a failed confirm keeps the card and offers Retry', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson(stale: true))..confirmStatus = 500;
      await pumpCandidateApp(tester, handler: s.call);
      await tester.tap(find.byKey(const Key('availability-still-accurate')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('availability-card')), findsOneWidget);
      expect(find.text('Retry'), findsOneWidget);
    });
  });

  group('Availability & preferences screen', () {
    testWidgets('opens from Profile with the saved answers and Last confirmed', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson());
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      expect(find.text('Up to date'), findsOneWidget);
      expect(find.textContaining('Last confirmed'), findsOneWidget);
      expect(find.textContaining('12 days ago'), findsOneWidget);
      expect(find.byKey(const Key('window-2026-11-02')), findsOneWidget);
      expect(find.byKey(const Key('states-chip-TX')), findsOneWidget);
      expect(find.byKey(const Key('specialties-chip-ICU')), findsOneWidget);
      expect(tester.widget<TextField>(find.byKey(const Key('weeks-min'))).controller!.text, '13');
      expect(tester.widget<TextField>(find.byKey(const Key('rate'))).controller!.text, '60');
      expect(tester.widget<ChoiceChip>(find.byKey(const Key('shift-Night'))).selected, isTrue);
    });

    testWidgets('a new candidate fills it in and Save sends the whole answer', (tester) async {
      final s = AvailabilityServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      expect(find.byKey(const Key('availability-confirm-card')), findsNothing);
      await tester.enterText(find.byKey(const Key('states-field')), 'tx, ca');
      await tester.tap(find.byKey(const Key('states-add')));
      await tester.enterText(find.byKey(const Key('specialties-field')), 'ICU');
      await tester.tap(find.byKey(const Key('specialties-add')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('shift-Night')));
      await tester.tap(find.byKey(const Key('travel-Both')));
      await tester.enterText(find.byKey(const Key('weeks-min')), '13');
      await tester.enterText(find.byKey(const Key('weeks-max')), '26');
      await tester.enterText(find.byKey(const Key('rate')), '60');
      await tester.tap(find.byKey(const Key('rate-period')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('per hour').last);
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('notes')), '  Flexible.  ');
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      expect(_bodyOf(s, 'PUT'), {
        'windows': [],
        'preferredStates': ['tx', 'ca'],
        'shift': 'Night',
        'minWeeks': 13,
        'maxWeeks': 26,
        'minRate': 60.0,
        'ratePeriod': 'Hourly',
        'specialties': ['ICU'],
        'travelPreference': 'Both',
        'notes': 'Flexible.',
      });
      expect(find.text('Saved. Your availability is up to date.'), findsOneWidget);
    });

    testWidgets('shift and travel chips can be cleared, chips can be removed and duplicates are ignored', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson());
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      await tester.tap(find.byKey(const Key('shift-Night')));
      await tester.pump();
      await tester.enterText(find.byKey(const Key('states-field')), 'tx, ny');
      await tester.tap(find.byKey(const Key('states-add')));
      await tester.pump();
      await tester.tap(find.descendant(of: find.byKey(const Key('states-chip-CA')), matching: find.byType(InkWell)).last);
      await tester.pump();
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      final body = _bodyOf(s, 'PUT');
      expect(body['shift'], isNull);
      expect(body['preferredStates'], ['TX', 'ny']);
    });

    testWidgets('weeks and pay are checked before anything is sent', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson(minWeeks: null, maxWeeks: null, minRate: null, ratePeriod: null));
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      await tester.enterText(find.byKey(const Key('weeks-min')), '30');
      await tester.enterText(find.byKey(const Key('weeks-max')), '20');
      await tester.enterText(find.byKey(const Key('rate')), '55');
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      expect(find.text('Must be at least the shortest'), findsOneWidget);
      expect(find.text('Choose per hour, day, week or year'), findsOneWidget);
      expect(s.log.where('PUT', 'candidate/availability'), isEmpty);
      await tester.enterText(find.byKey(const Key('weeks-min')), '200');
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      expect(find.text('Enter 1 to 104 weeks'), findsOneWidget);
    });

    testWidgets('a refused save shows the server message with Retry and keeps what was typed', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson())..saveStatus = 422;
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      await tester.enterText(find.byKey(const Key('notes')), 'Typed note');
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      expect(find.text('Weeks are out of range.'), findsOneWidget);
      expect(find.text('Typed note'), findsOneWidget);
      s.saveStatus = 200;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(s.log.where('PUT', 'candidate/availability'), hasLength(2));
    });

    testWidgets('"Still accurate" confirms without sending answers, and waits while there are unsaved changes', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson(stale: true, days: 45));
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      expect(find.text('Is this still right?'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('notes')), 'Changed');
      await tester.pump();
      expect(tester.widget<OutlinedButton>(find.byKey(const Key('availability-confirm'))).onPressed, isNull);
      expect(find.text('Save your changes first'), findsOneWidget);
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      // Saving leaves the screen; the Home card is gone because saving confirms.
      expect(find.byKey(const Key('availability-card')), findsNothing);

      final t = AvailabilityServer(availability: availabilityJson(stale: true, days: 45));
      await tester.pumpWidget(const SizedBox());
      await pumpCandidateApp(tester, handler: t.call, physicalHeight: 4200);
      await _openAvailability(tester);
      await tester.tap(find.byKey(const Key('availability-confirm')));
      await tester.pumpAndSettle();
      expect(t.log.where('POST', 'candidate/availability/confirm'), hasLength(1));
      expect(t.log.where('PUT', 'candidate/availability'), isEmpty);
      expect(find.text('Up to date'), findsOneWidget);
    });

    testWidgets('removing a date range drops it from the saved answer', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson());
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await _openAvailability(tester);
      await tester.tap(find.byTooltip('Remove these dates'));
      await tester.pump();
      expect(find.byKey(const Key('window-2026-11-02')), findsNothing);
      await tester.tap(find.byKey(const Key('availability-save')));
      await tester.pumpAndSettle();
      expect(_bodyOf(s, 'PUT')['windows'], isEmpty);
    });

    testWidgets('text at twice the size stays usable', (tester) async {
      final s = AvailabilityServer(availability: availabilityJson());
      await pumpCandidateApp(tester, handler: s.call, textScale: 2);
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('open-availability')), 300, scrollable: find.byType(Scrollable).last);
      await tester.ensureVisible(find.byKey(const Key('open-availability')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('open-availability')));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.byKey(const Key('notes')), 300, scrollable: find.byType(Scrollable).first);
      expect(tester.takeException(), isNull);
      expect(find.byKey(const Key('availability-save')), findsOneWidget);
    });
  });

  group('Application checklist', () {
    testWidgets('shows "N of M done" counting required items only, with each state', (tester) async {
      final s = AvailabilityServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4600);
      await openFromHome(tester, 'application-a1');
      expect(find.text('1 of 3 done'), findsOneWidget);
      expect(find.byKey(const Key('checklist-progress')), findsOneWidget);
      expect(find.text('Verified'), findsOneWidget);
      expect(find.text('Rejected'), findsOneWidget);
      expect(find.text('The photo is blurry'), findsOneWidget);
      expect(find.text('Missing'), findsNWidgets(2));
      expect(find.text('Nice to have'), findsOneWidget);
    });

    testWidgets('a missing item opens the add flow on its type, a document on file opens it', (tester) async {
      final s = AvailabilityServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4600);
      await openFromHome(tester, 'application-a1');
      await tester.tap(find.byKey(const Key('checklist-t-flu')));
      await tester.pumpAndSettle();
      // Past the type picker: the capture step of the chosen type.
      expect(find.byKey(const Key('type-search')), findsNothing);
      expect(find.text('Influenza vaccination'), findsWidgets);
      expect(find.byKey(const Key('capture-file')), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('checklist-t-lic')));
      await tester.pumpAndSettle();
      expect(s.log.where('GET', 'candidate/credentials/c1'), isNotEmpty);
    });

    testWidgets('with the wallet switched off the items are listed but not tappable', (tester) async {
      final s = AvailabilityServer();
      s.wallet.features = {'CredentialWallet': false};
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4600);
      await openFromHome(tester, 'application-a1');
      expect(find.text('1 of 3 done'), findsOneWidget);
      await tester.tap(find.byKey(const Key('checklist-t-flu')));
      await tester.pumpAndSettle();
      expect(find.text('Application'), findsOneWidget);
    });

    testWidgets('a job that asks for nothing shows no checklist; a complete one says Complete', (tester) async {
      final s = AvailabilityServer();
      s.wallet.candidate.detail = {...detailJson(), 'credentialChecklist': checklistJson(items: [], required: 0, done: 0, verified: 0)};
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4600);
      await openFromHome(tester, 'application-a1');
      expect(find.byKey(const Key('credential-checklist')), findsNothing);

      final done = AvailabilityServer();
      done.wallet.candidate.detail = {
        ...detailJson(),
        'credentialChecklist': checklistJson(items: [checklistItemJson('t-lic', 'State licence (RN, LPN)', state: 'Submitted', done: true)], required: 1, done: 1, verified: 0),
      };
      await tester.pumpWidget(const SizedBox());
      await pumpCandidateApp(tester, handler: done.call, physicalHeight: 4600);
      await openFromHome(tester, 'application-a1');
      expect(find.text('1 of 1 done'), findsOneWidget);
      expect(find.text('Complete'), findsOneWidget);
    });

    testWidgets('only nice-to-have items show no progress bar', (tester) async {
      final s = AvailabilityServer();
      s.wallet.candidate.detail = {
        ...detailJson(),
        'credentialChecklist': checklistJson(items: [checklistItemJson('t-mmr', 'MMR immunisation', required: false)], required: 0, done: 0, verified: 0),
      };
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4600);
      await openFromHome(tester, 'application-a1');
      expect(find.byKey(const Key('checklist-progress-label')), findsOneWidget);
      expect(find.byKey(const Key('checklist-progress')), findsNothing);
    });
  });

  group('Recruiter candidate card', () {
    Map<String, dynamic> card({Map<String, dynamic>? availability, bool checklists = true}) => {
          ...candidateCardJson(),
          'availability': availability ?? availabilityJson(stale: true, days: 45),
          'checklists': checklists
              ? [
                  {'ticketId': 't1', 'jobId': 'job1', 'jobTitle': 'ICU RN', 'checklist': checklistJson()},
                ]
              : [],
        };

    Future<void> open(WidgetTester tester, Map<String, dynamic> cardJson, {double height = 4200, double textScale = 1}) async {
      await pumpRecruiterApp(
        tester,
        physicalHeight: height,
        textScale: textScale,
        handler: (r) async {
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
          if (p.endsWith('recruiter/candidates/c1')) return json(cardJson);
          if (p.endsWith('recruiter/candidates/c1/timeline')) return json(timelinePage([]));
          return null;
        },
      );
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
    }

    testWidgets('shows the availability summary with Last confirmed and the checklist per open application', (tester) async {
      await open(tester, card());
      expect(find.byKey(const Key('availability-summary')), findsOneWidget);
      expect(find.textContaining('Nights'), findsOneWidget);
      expect(find.textContaining('Last confirmed'), findsOneWidget);
      expect(find.textContaining('45 days ago'), findsOneWidget);
      expect(find.text('Needs a refresh'), findsOneWidget);
      expect(find.byKey(const Key('checklist-card-t1')), findsOneWidget);
      expect(find.text('1 of 3 done'), findsOneWidget);
      // Read-only: the recruiter's rows are not links.
      expect(find.byIcon(Icons.chevron_right_rounded), findsNothing);
    });

    testWidgets('a candidate who never filled it in says so, and a job without requirements has no checklist', (tester) async {
      await open(tester, card(availability: availabilityJson(exists: false), checklists: false));
      expect(find.byKey(const Key('availability-empty')), findsOneWidget);
      expect(find.text('Has not shared availability yet.'), findsOneWidget);
      expect(find.byKey(const Key('checklist-card-t1')), findsNothing);
    });
  });
}
