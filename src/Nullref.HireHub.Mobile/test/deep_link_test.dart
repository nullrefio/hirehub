import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/routing/navigation_coordinator.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/core/deeplink/deep_link.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:flutter/widgets.dart';

import 'helpers/fakes.dart';

void main() {
  group('parseDeepLink', () {
    test('verify link: slug from the path, token from the fragment', () {
      final link = parseDeepLink(Uri.parse('https://hirehub.cc/careers/acme-staffing/my/verify#token=abc_DEF-123'));
      expect(link, isA<CandidateVerifyLink>());
      link as CandidateVerifyLink;
      expect(link.slug, 'acme-staffing');
      expect(link.token, 'abc_DEF-123');
    });

    test('verify link without a token falls back to the agency prefill', () {
      final link = parseDeepLink(Uri.parse('https://hirehub.cc/careers/acme/my/verify'));
      expect(link, isA<AgencyPrefillLink>());
      expect((link as AgencyPrefillLink).slug, 'acme');
    });

    test('a token in the query is accepted as a fallback', () {
      final link = parseDeepLink(Uri.parse('https://www.hirehub.cc/careers/acme/my/verify?token=q1'));
      expect((link as CandidateVerifyLink).token, 'q1');
    });

    test('get-the-app link prefills the agency', () {
      final link = parseDeepLink(Uri.parse('https://hirehub.cc/app/acme'));
      expect((link as AgencyPrefillLink).slug, 'acme');
    });

    test('custom scheme works the same', () {
      expect((parseDeepLink(Uri.parse('hirehub://app/acme')) as AgencyPrefillLink).slug, 'acme');
      expect(
        (parseDeepLink(Uri.parse('hirehub://careers/acme/my/verify#token=t')) as CandidateVerifyLink).token,
        't',
      );
    });

    test('other hosts and paths are ignored', () {
      expect(parseDeepLink(Uri.parse('https://evil.example/careers/acme/my/verify#token=t')), isNull);
      expect(parseDeepLink(Uri.parse('https://hirehub.cc/careers/acme/jobs')), isNull);
      expect(parseDeepLink(Uri.parse('https://hirehub.cc/app')), isNull);
      expect(parseDeepLink(Uri.parse('mailto:a@b.c')), isNull);
    });
  });

  group('Routes', () {
    test('the verify route keeps the token in the fragment', () {
      final uri = Uri.parse(Routes.candidateVerify('acme', 'a b+c'));
      expect(uri.path, '/auth/candidate/verify/acme');
      expect(Uri.splitQueryString(uri.fragment)['token'], 'a b+c');
    });
  });

  group('mapNotificationRoute', () {
    test('recruiter routes land on the recruiter tabs', () {
      expect(mapNotificationRoute('/recruiter/today')!.location, '/r/today');
      expect(mapNotificationRoute('/recruiter/jobs')!.location, '/r/pipeline');
      expect(mapNotificationRoute('/recruiter/candidates')!.location, '/r/candidates');
      expect(mapNotificationRoute('/recruiter/jobs/123')!.location, '/r/jobs/123', reason: 'a job opens its board');
      expect(mapNotificationRoute('/recruiter/candidates/9')!.location, '/r/candidates/9', reason: 'a candidate opens the card');
      expect(mapNotificationRoute('/recruiter/conversations/9')!.location, '/r/messages/9', reason: 'a conversation opens its thread');
      expect(mapNotificationRoute('/recruiter/conversations')!.location, '/r/messages');
      expect(mapNotificationRoute('/recruiter/approvals')!.location, '/r/approvals');
      expect(mapNotificationRoute('/recruiter/scorecards/p1')!.location, '/r/scorecards/p1', reason: 'a scorecard reminder opens the form');
      expect(mapNotificationRoute('/recruiter/scorecards')!.location, '/r/interviews');
      expect(mapNotificationRoute('/recruiter/interviews')!.location, '/r/interviews');
      expect(mapNotificationRoute('/recruiter/approvals')!.side, AppSide.staff);
    });

    test('candidate routes open their own screens, else the tab', () {
      expect(mapNotificationRoute('/candidate/applications/1')!.location, '/c/applications/1');
      expect(mapNotificationRoute('/candidate/applications')!.location, '/c/applications');
      expect(mapNotificationRoute('/candidate/interviews/slot-offers/9')!.location, '/c/interviews/9');
      expect(mapNotificationRoute('/candidate/interviews')!.location, '/c/applications');
      expect(mapNotificationRoute('/candidate/offers/5')!.location, '/c/offers/5');
      expect(mapNotificationRoute('/candidate/offers')!.location, '/c/applications');
      expect(mapNotificationRoute('/candidate/messages/1')!.location, '/c/messages/1');
      expect(mapNotificationRoute('/candidate/messages')!.location, '/c/messages');
      expect(mapNotificationRoute('/candidate/messages/1')!.side, AppSide.candidate);
      expect(mapNotificationRoute('/candidate/credentials')!.location, '/c/documents');
      expect(mapNotificationRoute('/candidate/credentials/k1')!.location, '/c/documents/k1');
      expect(mapNotificationRoute('/candidate/credentials/k1')!.side, AppSide.candidate);
      expect(mapNotificationRoute('/candidate')!.location, '/c/home');
    });


    test('unknown or empty routes map to nothing', () {
      expect(mapNotificationRoute(null), isNull);
      expect(mapNotificationRoute(''), isNull);
      expect(mapNotificationRoute('/other/thing'), isNull);
    });
  });

  group('NavigationCoordinator', () {
    late Harness h;
    late List<String> went;
    late List<AppSide> asked;
    late List<String> said;
    late bool answer;
    late NavigationCoordinator coordinator;

    Future<void> setUpWith(Map<String, String> stored) async {
      h = Harness(
        handler: (r) async => json({}, 404),
        store: MemoryKeyValueStore(stored),
        biometrics: FakeBiometrics(available: false),
      );
      went = [];
      asked = [];
      said = [];
      answer = true;
      coordinator = NavigationCoordinator(
        session: h.session,
        goTo: went.add,
        navigatorKey: GlobalKey<NavigatorState>(),
        prompter: (side) async {
          asked.add(side);
          return answer;
        },
        notify: said.add,
      );
      await h.session.restore();
    }

    const both = {
      'staff_refresh': 'acme.s',
      'candidate_refresh': 'acme.c',
      'candidate_meta': '{"tenantSlug":"acme","tenantName":"Acme","email":"n@e.c"}',
    };

    test('a verify link goes to the verify route', () async {
      await setUpWith({});
      coordinator.handleUri(Uri.parse('https://hirehub.cc/careers/acme/my/verify#token=t1'));
      expect(went.single, Routes.candidateVerify('acme', 't1'));
    });

    test('an app link prefills the agency unless a candidate is already signed in', () async {
      await setUpWith({});
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/acme'));
      expect(went.single, Routes.candidateEmailFor(slug: 'acme'));

      await setUpWith({'candidate_refresh': 'acme.c', 'candidate_meta': '{"tenantSlug":"acme","tenantName":"A","email":"e"}'});
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/acme'));
      expect(went, isEmpty);
    });

    test('a link that arrives before the session is restored waits', () async {
      h = Harness(handler: (r) async => json({}, 404), biometrics: FakeBiometrics(available: false));
      went = [];
      coordinator = NavigationCoordinator(session: h.session, goTo: went.add, navigatorKey: GlobalKey<NavigatorState>());
      coordinator.handleUri(Uri.parse('https://hirehub.cc/app/acme'));
      expect(went, isEmpty);
      await h.session.restore();
      expect(went.single, Routes.candidateEmailFor(slug: 'acme'));
    });

    test('a notification for the active side opens directly', () async {
      await setUpWith({'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
      await coordinator.openNotificationRoute('/recruiter/candidates/1');
      expect(went.single, '/r/candidates/1');
      expect(asked, isEmpty);
    });

    test('a notification for the inactive side asks first and never jumps silently', () async {
      await setUpWith({...both, 'biometric_enabled': '0', 'active_side': 'candidate'});
      expect(h.session.activeSide, AppSide.candidate);

      answer = false;
      await coordinator.openNotificationRoute('/recruiter/today');
      expect(asked, [AppSide.staff]);
      expect(went, isEmpty);
      expect(h.session.activeSide, AppSide.candidate);

      answer = true;
      await coordinator.openNotificationRoute('/recruiter/today');
      expect(h.session.activeSide, AppSide.staff);
      expect(went.single, '/r/today');
    });

    test('a notification for a side with no session explains instead of opening', () async {
      await setUpWith({'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
      await coordinator.openNotificationRoute('/candidate/applications/1');
      expect(went, isEmpty);
      expect(asked, isEmpty);
      expect(said.single, contains('candidate'));
    });
  });
}
