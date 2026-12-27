// M17: referrals (models, the refer sheet, the Referrals screen, the entry points, the recruiter card).
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/candidate/services/referral_sharing.dart';
import 'package:hirehub_mobile/core/deeplink/deep_link.dart';
import 'package:hirehub_mobile/core/models/notification_models.dart';
import 'package:hirehub_mobile/core/models/referral_models.dart';
import 'package:hirehub_mobile/recruiter/models/recruiter_models.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';
import 'helpers/referral_fakes.dart';

class _Shares {
  final List<(String, String)> items = [];
  late final ReferralSharer sharer = ReferralSharer(sharer: (t, s) async => items.add((t, s)));
}

Future<void> _openReferrals(WidgetTester tester) async {
  await tapTab(tester, 'Profile');
  await tester.scrollUntilVisible(find.byKey(const Key('open-referrals')), 200, scrollable: find.byType(Scrollable).first);
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('open-referrals')));
  await tester.pumpAndSettle();
}

Future<void> _openMatchSheet(WidgetTester tester) async {
  await tapTab(tester, 'Applications');
  await tester.tap(find.byKey(const Key('open-job-matches')));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('job-match-j1')));
  await tester.pumpAndSettle();
  await tester.ensureVisible(find.byKey(const Key('refer-from-match')));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('refer-from-match')));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('models and words', () {
    test('a referral parses, and its labels read well', () {
      final r = Referral.fromJson(referralJson('r1', status: 'Applied', email: 'sam@example.com'));
      expect(r.status, ReferralStatus.applied);
      expect(r.forLabel, 'ICU RN, nights');
      expect(r.whoLabel, 'For sam@example.com');
      expect(r.canShare, isTrue);
      final general = Referral.fromJson(referralJson('r2', jobId: null, jobTitle: null));
      expect(general.forLabel, 'Any job at the agency');
      expect(general.whoLabel, 'For anyone with the link');
      expect(Referral.fromJson(referralJson('r3', status: 'Expired')).canShare, isFalse);
    });

    test('statuses parse in the server spelling and an unknown one is safe', () {
      for (final s in ['Created', 'Opened', 'Applied', 'Hired', 'Expired']) {
        expect(ReferralStatus.parse(s).wire, s);
      }
      expect(ReferralStatus.parse('Whatever'), ReferralStatus.unknown);
      expect(ReferralStatus.parse(null), ReferralStatus.unknown);
    });

    test('the share text names the job and the agency and carries the link', () {
      final m = ReferralText.message(url: 'https://x/y?ref=A', agency: 'Acme Staffing', jobTitle: 'ICU RN');
      expect(m, contains('ICU RN'));
      expect(m, contains('Acme Staffing'));
      expect(m, endsWith('https://x/y?ref=A'));
      expect(ReferralText.message(url: 'https://x', agency: null), startsWith('this agency has'));
      expect(ReferralText.subject(agency: 'Acme', jobTitle: 'ICU RN'), 'ICU RN at Acme');
      expect(ReferralText.subject(agency: 'Acme'), 'Assignments at Acme');
    });

    test('the push type and its link open the Referrals screen', () {
      expect(NotificationType.parse('ReferralUpdate'), NotificationType.referralUpdate);
      expect(mapNotificationRoute('/candidate/referrals')!.location, '/c/referrals');
    });

    test('the recruiter card carries who referred each application', () {
      final card = CandidateCard.fromJson({
        ...candidateCardJson(),
        'referrals': [
          {'ticketId': 't1', 'jobTitle': 'ICU RN', 'referrerName': 'Nora Patel', 'status': 'Hired'},
        ],
      });
      expect(card.referrals.single.referrerName, 'Nora Patel');
      expect(card.referrals.single.status, ReferralStatus.hired);
      expect(CandidateCard.fromJson(candidateCardJson()).referrals, isEmpty);
    });
  });

  group('Referrals screen', () {
    testWidgets('lists referrals with a status chip each, newest first', (tester) async {
      final s = ReferralServer(referrals: [
        referralJson('r1', status: 'Hired', email: 'sam@example.com'),
        referralJson('r2', status: 'Applied', code: 'AAAABBBBCCCC'),
        referralJson('r3', status: 'Created', jobId: null, jobTitle: null, code: 'DDDDEEEEFFFF'),
        referralJson('r4', status: 'Expired', code: 'GGGGHHHHJJJJ'),
      ]);
      await pumpCandidateApp(tester, handler: s.call);
      await _openReferrals(tester);
      expect(find.text('Referrals'), findsWidgets);
      expect(find.byKey(const Key('referral-list')), findsOneWidget);
      expect(find.text('Hired'), findsOneWidget);
      expect(find.text('Applied'), findsOneWidget);
      expect(find.text('Link created'), findsOneWidget);
      expect(find.text('For sam@example.com'), findsOneWidget);
      expect(find.text('Any job at the agency'), findsOneWidget);
      expect(find.byKey(const Key('share-r1')), findsOneWidget);
      expect(find.byKey(const Key('share-r4')), findsNothing);
    });

    testWidgets('an empty list invites the first referral', (tester) async {
      final s = ReferralServer();
      await pumpCandidateApp(tester, handler: s.call);
      await _openReferrals(tester);
      expect(find.text('Refer someone you know'), findsOneWidget);
    });

    testWidgets('a failed load shows Retry and recovers', (tester) async {
      final s = ReferralServer(referrals: [referralJson('r1')])..listStatus = 500;
      await pumpCandidateApp(tester, handler: s.call);
      await _openReferrals(tester);
      expect(find.text('Try again'), findsOneWidget);
      s.listStatus = 200;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('referral-r1')), findsOneWidget);
    });

    testWidgets('Share again hands the prefilled text to the share sheet', (tester) async {
      final shares = _Shares();
      final s = ReferralServer(referrals: [referralJson('r1')]);
      await pumpCandidateApp(tester, handler: s.call, referralSharer: shares.sharer);
      await _openReferrals(tester);
      await tester.tap(find.byKey(const Key('share-r1')));
      await tester.pumpAndSettle();
      expect(shares.items, hasLength(1));
      expect(shares.items.single.$1, contains('ICU RN, nights'));
      expect(shares.items.single.$1, contains('?ref=K7M2QX9TB4NC'));
    });

    testWidgets('making a new link from the screen adds it to the top', (tester) async {
      final shares = _Shares();
      final s = ReferralServer(referrals: [referralJson('r1', status: 'Applied')]);
      await pumpCandidateApp(tester, handler: s.call, referralSharer: shares.sharer);
      await _openReferrals(tester);
      await tester.tap(find.byKey(const Key('refer-new')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('refer-ready')), findsOneWidget);
      expect(shares.items, hasLength(1));
      expect(s.created.single['jobId'], isNull);
      await tester.tap(find.byKey(const Key('refer-done')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('referral-r2')), findsOneWidget);
    });

    testWidgets('is hidden from Profile when the Referrals feature is off', (tester) async {
      final s = ReferralServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (r.url.path.endsWith('meta/app-config')) return json({'minSupportedVersion': '1.0.0', 'features': {'Referrals': false}, 'supportEmail': 'support@hirehub.cc'});
        return s.call(r);
      });
      await tapTab(tester, 'Profile');
      expect(find.byKey(const Key('open-referrals')), findsNothing);
    });
  });

  group('Refer sheet', () {
    testWidgets('from a job match: creates a link for that job and shares the prefilled text', (tester) async {
      final shares = _Shares();
      final s = ReferralServer();
      await pumpCandidateApp(tester, handler: s.call, referralSharer: shares.sharer);
      await _openMatchSheet(tester);
      expect(find.byKey(const Key('refer-sheet')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('refer-email')), 'sam@example.com');
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(s.created.single, {'jobId': 'j1', 'referredEmail': 'sam@example.com'});
      expect(find.byKey(const Key('refer-ready')), findsOneWidget);
      expect(find.byKey(const Key('refer-url')), findsOneWidget);
      expect(shares.items.single.$1, contains('ICU RN, nights'));
      expect(shares.items.single.$1, contains('Acme Staffing'));
      await tester.tap(find.byKey(const Key('refer-share-again')));
      await tester.pumpAndSettle();
      expect(shares.items, hasLength(2));
    });

    testWidgets('a malformed or own email is refused before anything is sent', (tester) async {
      final s = ReferralServer();
      await pumpCandidateApp(tester, handler: s.call);
      await _openMatchSheet(tester);
      await tester.enterText(find.byKey(const Key('refer-email')), 'not-an-email');
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(find.textContaining('Enter a full email address'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('refer-email')), 'Nora@Example.com');
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(find.textContaining('your own address'), findsOneWidget);
      expect(s.created, isEmpty);
    });

    testWidgets('the server refusing a self-referral keeps the form with the message', (tester) async {
      final s = ReferralServer()..createFailure = (422, 'self_referral', 'You cannot refer yourself.');
      await pumpCandidateApp(tester, handler: s.call);
      await _openMatchSheet(tester);
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('refer-email')), findsOneWidget);
      expect(find.textContaining('your own address'), findsOneWidget);
    });

    testWidgets('a closed job offers the careers page instead, and that works', (tester) async {
      final shares = _Shares();
      final s = ReferralServer()..createFailure = (404, null, 'Not found');
      await pumpCandidateApp(tester, handler: s.call, referralSharer: shares.sharer);
      await _openMatchSheet(tester);
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('refer-closed')), findsOneWidget);
      s.createFailure = null;
      await tester.tap(find.byKey(const Key('refer-general')));
      await tester.pumpAndSettle();
      expect(s.created.single['jobId'], isNull);
      expect(find.byKey(const Key('refer-ready')), findsOneWidget);
      expect(shares.items.single.$1, isNot(contains('ICU RN')));
    });

    testWidgets('the daily limit, a missing careers site and a server failure each say so', (tester) async {
      final cases = <(int, String?, String)>[
        (422, 'referral_limit', 'Too many'),
        (429, null, 'Slow down'),
        (422, 'career_site_unavailable', 'No site'),
        (500, null, 'Server down'),
      ];
      final keys = ['refer-limit', 'refer-limit', 'refer-unavailable', 'refer-failed'];
      for (var i = 0; i < cases.length; i++) {
        final s = ReferralServer()..createFailure = cases[i];
        await pumpCandidateApp(tester, handler: s.call);
        await _openMatchSheet(tester);
        await tester.tap(find.byKey(const Key('refer-share')));
        await tester.pumpAndSettle();
        expect(find.byKey(Key(keys[i])), findsOneWidget, reason: '${cases[i]}');
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('no share sheet on the device: the link stays on screen with a hint to copy', (tester) async {
      final s = ReferralServer();
      await pumpCandidateApp(tester, handler: s.call, referralSharer: ReferralSharer(sharer: (t, u) async => throw Exception('no share')));
      await _openMatchSheet(tester);
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('refer-url')), findsOneWidget);
      expect(find.textContaining('Copy the link instead'), findsOneWidget);
    });

    testWidgets('from an application: Refer a colleague uses the job of that application', (tester) async {
      final s = ReferralServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4200);
      await tester.tap(find.byKey(const Key('application-a1')));
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byKey(const Key('refer-colleague')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('refer-colleague')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('refer-share')));
      await tester.pumpAndSettle();
      expect(s.created.single['jobId'], 'j1');
    });

    testWidgets('stays usable at the largest text size', (tester) async {
      final s = ReferralServer(referrals: [referralJson('r1', status: 'Applied', email: 'a.very.long.colleague.address@example-hospital-group.com')]);
      await pumpCandidateApp(tester, handler: s.call, textScale: 2);
      await _openReferrals(tester);
      expect(tester.takeException(), isNull);
      await tester.tap(find.byKey(const Key('refer-new')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.byKey(const Key('refer-share')), findsOneWidget);
    });
  });

  group('Recruiter candidate card', () {
    testWidgets('shows "Referred by" with the status', (tester) async {
      final card = {
        ...candidateCardJson(),
        'referrals': [
          {'ticketId': 't1', 'jobTitle': 'ICU RN', 'referrerName': 'Nora Patel', 'status': 'Applied'},
        ],
      };
      await pumpRecruiterApp(tester, handler: (r) async {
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
      await tester.scrollUntilVisible(find.byKey(const Key('referral-t1')), 300, scrollable: find.byType(Scrollable).first);
      expect(find.textContaining('Referred by Nora Patel'), findsOneWidget);
      expect(find.text('Applied'), findsWidgets);
    });
  });
}
