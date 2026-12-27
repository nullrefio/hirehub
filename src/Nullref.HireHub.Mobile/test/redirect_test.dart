import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/routing/redirect.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';

import 'helpers/fakes.dart';

Future<Harness> _harness({Map<String, String>? stored}) async {
  final h = Harness(
    handler: (r) async => json({}, 404),
    store: MemoryKeyValueStore(stored),
    biometrics: FakeBiometrics(available: false),
  );
  await h.session.restore();
  return h;
}

String? _go(Harness h, String location) => appRedirect(h.session, Uri.parse(location), demo: false);

void main() {
  test('before the session is restored everything goes to the splash screen', () {
    final h = Harness(handler: (r) async => json({}));
    expect(appRedirect(h.session, Uri.parse('/welcome')), Routes.splash);
    expect(appRedirect(h.session, Uri.parse(Routes.splash)), isNull);
  });

  test('signed out with no remembered side starts at welcome', () async {
    final h = await _harness();
    expect(_go(h, '/'), Routes.welcome);
    expect(_go(h, Routes.splash), Routes.welcome);
    expect(_go(h, Routes.welcome), isNull);
  });

  test('signed out with a remembered side starts at that side sign-in', () async {
    expect(_go(await _harness(stored: {'remembered_side': 'staff'}), '/'), Routes.staffSignIn);
    expect(_go(await _harness(stored: {'remembered_side': 'candidate'}), '/'), Routes.candidateAgency);
  });

  test('signed out cannot open either shell or the inbox', () async {
    final h = await _harness();
    expect(_go(h, Routes.today), Routes.welcome);
    expect(_go(h, Routes.home), Routes.welcome);
    expect(_go(h, Routes.notifications), Routes.welcome);
  });

  test('the staff side sees /r/* and is bounced from /c/*', () async {
    final h = await _harness(stored: {'staff_refresh': 'acme.r'});
    expect(_go(h, '/'), Routes.today);
    expect(_go(h, Routes.pipeline), isNull);
    expect(_go(h, Routes.home), Routes.today);
    expect(_go(h, Routes.staffSignIn), Routes.today);
    expect(_go(h, Routes.notifications), isNull);
  });

  test('the candidate side sees /c/* and is bounced from /r/*', () async {
    final h = await _harness(stored: {
      'candidate_refresh': 'acme.c',
      'candidate_meta': '{"tenantSlug":"acme","tenantName":"Acme","email":"n@e.c"}',
    });
    expect(_go(h, '/'), Routes.home);
    expect(_go(h, Routes.applications), isNull);
    expect(_go(h, Routes.today), Routes.home);
    expect(_go(h, Routes.candidateAgency), Routes.home);
    // The verify deep link still runs (it replaces the candidate session on this device).
    expect(_go(h, '/auth/candidate/verify/acme'), isNull);
    // A recruiter sign-in is allowed from the candidate side (adds the second session).
    expect(_go(h, Routes.staffSignIn), isNull);
  });

  test('the verify deep link is reachable from the recruiter side', () async {
    final h = await _harness(stored: {'staff_refresh': 'acme.r'});
    expect(_go(h, '/auth/candidate/verify/acme'), isNull);
    expect(_go(h, Routes.candidateAgency), isNull);
  });
}
