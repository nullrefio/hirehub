import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:http/http.dart' as http;

import 'helpers/fakes.dart';

Future<http.Response> _server(http.Request r) async {
  final path = r.url.path;
  if (path.endsWith('auth/staff/login')) return json(staffLoginJson());
  if (path.endsWith('auth/candidate/verify-code') || path.endsWith('auth/candidate/verify')) return json(candidateLoginJson());
  if (path.endsWith('auth/refresh')) return json(tokensJson(access: 'refreshed', refresh: 'acme.rotated'));
  if (path.endsWith('recruiter/me')) return json(profileJson());
  if (path.endsWith('auth/logout')) return http.Response('', 204);
  return http.Response('', 404);
}

void main() {
  test('first start generates and persists a device id', () async {
    final h = Harness(handler: _server);
    await h.session.restore();
    expect(h.session.initialized, isTrue);
    expect(h.session.deviceId, matches(RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$')));
    expect((h.store as MemoryKeyValueStore).values['device_id'], h.session.deviceId);
    expect(h.session.isSignedIn, isFalse);
    expect(h.session.rememberedSide, isNull);
  });

  test('staff sign-in stores only the refresh token and activates the staff side', () async {
    final h = Harness(handler: _server);
    await h.session.restore();
    await h.session.signInStaff(email: ' rita@agency.test ', password: 'pw');
    expect(h.session.activeSide, AppSide.staff);
    expect(h.session.staff!.profile!.fullName, 'Rita Recruiter');
    expect(h.session.locked, isFalse);
    final values = (h.store as MemoryKeyValueStore).values;
    expect(values['staff_refresh'], 'acme.staff-refresh');
    expect(values.values.any((v) => v.contains('staff-access')), isFalse, reason: 'access tokens stay in memory');
    final body = h.log.where('POST', 'auth/staff/login').single.body;
    expect(body, contains('"email":"rita@agency.test"'));
    expect(body, contains('"platform":"Android"'));
  });

  test('restore with a stored staff session locks behind the biometric gate and unlock opens it', () async {
    final store = MemoryKeyValueStore({'staff_refresh': 'acme.staff-refresh', 'device_id': 'dev-1', 'active_side': 'staff'});
    final h = Harness(handler: _server, store: store);
    await h.session.restore();
    expect(h.session.activeSide, AppSide.staff);
    expect(h.session.locked, isTrue);
    expect(h.log.requests, isEmpty, reason: 'no data is fetched while locked');

    h.biometrics.succeeds = false;
    expect(await h.session.unlock(), isFalse);
    expect(h.session.locked, isTrue);

    h.biometrics.succeeds = true;
    expect(await h.session.unlock(), isTrue);
    expect(h.session.locked, isFalse);
  });

  test('no gate when biometrics are unavailable or switched off', () async {
    final store = MemoryKeyValueStore({'staff_refresh': 'acme.r', 'biometric_enabled': '0'});
    final h = Harness(handler: _server, store: store);
    await h.session.restore();
    expect(h.session.locked, isFalse);

    final h2 = Harness(handler: _server, store: MemoryKeyValueStore({'staff_refresh': 'acme.r'}), biometrics: FakeBiometrics(available: false));
    await h2.session.restore();
    expect(h2.session.locked, isFalse);
  });

  test('five minutes in the background locks the recruiter side, a short trip does not', () async {
    var now = DateTime(2030, 1, 1, 12);
    final h = Harness(handler: _server, clock: () => now);
    await h.session.restore();
    await h.session.signInStaff(email: 'a@b.c', password: 'pw');
    expect(h.session.locked, isFalse);

    h.session.didChangeLifecycle(AppLifecycleState.paused);
    now = now.add(const Duration(minutes: 4, seconds: 59));
    h.session.didChangeLifecycle(AppLifecycleState.resumed);
    await Future<void>.delayed(Duration.zero);
    expect(h.session.locked, isFalse);

    h.session.didChangeLifecycle(AppLifecycleState.paused);
    now = now.add(const Duration(minutes: 5));
    h.session.didChangeLifecycle(AppLifecycleState.resumed);
    await Future<void>.delayed(Duration.zero);
    expect(h.session.locked, isTrue);
  });

  test('candidate sign-in by code and by link activates the candidate side', () async {
    final h = Harness(handler: _server);
    await h.session.restore();
    await h.session.signInCandidateWithCode(tenantSlug: 'acme', email: 'nora@example.com', code: '123456');
    expect(h.session.activeSide, AppSide.candidate);
    expect(h.session.candidate!.tenantName, 'Acme Staffing');
    expect(h.log.where('POST', 'verify-code').single.body, contains('"code":"123456"'));

    final h2 = Harness(handler: _server);
    await h2.session.restore();
    await h2.session.signInCandidateWithToken(tenantSlug: 'acme', token: 'tok');
    expect(h2.session.activeSide, AppSide.candidate);
    expect(h2.log.where('POST', 'candidate/verify').single.body, contains('"token":"tok"'));
  });

  test('both sessions: switching sides needs no sign-in and is remembered', () async {
    final h = Harness(handler: _server, biometrics: FakeBiometrics(available: false));
    await h.session.restore();
    await h.session.signInStaff(email: 'a@b.c', password: 'pw');
    await h.session.signInCandidateWithCode(tenantSlug: 'acme', email: 'n@e.c', code: '111111');
    expect(h.session.hasBothSides, isTrue);
    expect(h.session.activeSide, AppSide.candidate);

    expect(await h.session.switchSide(AppSide.staff), isTrue);
    expect(h.session.activeSide, AppSide.staff);
    expect((h.store as MemoryKeyValueStore).values['remembered_side'], 'staff');

    final again = Harness(handler: _server, store: h.store, biometrics: FakeBiometrics(available: false));
    await again.session.restore();
    expect(again.session.activeSide, AppSide.staff);
    expect(again.session.hasBothSides, isTrue);
  });

  test('switching to a side with no session is refused', () async {
    final h = Harness(handler: _server);
    await h.session.restore();
    expect(await h.session.switchSide(AppSide.candidate), isFalse);
  });

  test('a 401 that cannot be refreshed signs the active side out and falls back to the other', () async {
    final h = Harness(
      biometrics: FakeBiometrics(available: false),
      handler: (r) async {
        final path = r.url.path;
        if (path.endsWith('auth/refresh')) return http.Response('', 401);
        if (path.endsWith('recruiter/me')) return http.Response('', 401);
        return _server(r);
      },
    );
    await h.session.restore();
    await h.session.signInCandidateWithCode(tenantSlug: 'acme', email: 'n@e.c', code: '111111');
    await h.session.signInStaff(email: 'a@b.c', password: 'pw');
    expect(h.session.activeSide, AppSide.staff);

    expect(await h.session.loadStaffProfile(), isFalse);
    await Future<void>.delayed(const Duration(milliseconds: 20));
    expect(h.session.hasStaff, isFalse);
    expect(h.session.activeSide, AppSide.candidate);
    expect((h.store as MemoryKeyValueStore).values.containsKey('staff_refresh'), isFalse);
  });

  test('refresh rotates the refresh token and persists the new one', () async {
    var meCalls = 0;
    final h = Harness(
      biometrics: FakeBiometrics(available: false),
      handler: (r) async {
        if (r.url.path.endsWith('recruiter/me')) {
          meCalls++;
          // The first call (stale access token) is refused, the retry with the refreshed token works.
          return r.headers['Authorization'] == 'Bearer refreshed' ? json(profileJson()) : http.Response('', 401);
        }
        return _server(r);
      },
    );
    await h.session.restore();
    await h.session.signInStaff(email: 'a@b.c', password: 'pw');
    h.session.staff!.profile = null;
    expect(await h.session.loadStaffProfile(), isTrue);
    expect(meCalls, 2);
    expect((h.store as MemoryKeyValueStore).values['staff_refresh'], 'acme.rotated');
    expect(h.log.where('POST', 'auth/refresh').single.body, contains('acme.staff-refresh'));
  });

  test('sign-out revokes the server session and clears storage; with nothing left the welcome choice resets', () async {
    final h = Harness(handler: _server, biometrics: FakeBiometrics(available: false));
    await h.session.restore();
    await h.session.signInStaff(email: 'a@b.c', password: 'pw');
    await h.session.signOut(AppSide.staff);
    expect(h.session.isSignedIn, isFalse);
    expect(h.session.rememberedSide, isNull);
    expect(h.log.where('POST', 'auth/logout').single.headers['Authorization'], 'Bearer staff-access');
    expect((h.store as MemoryKeyValueStore).values.containsKey('staff_refresh'), isFalse);
  });

  test('biometric opt-in needs a successful check; opt-out never prompts', () async {
    final h = Harness(handler: _server);
    await h.session.restore();
    h.biometrics.succeeds = false;
    expect(await h.session.setBiometricEnabled(true), isFalse);
    h.biometrics.succeeds = true;
    expect(await h.session.setBiometricEnabled(true), isTrue);
    final prompts = h.biometrics.prompts;
    expect(await h.session.setBiometricEnabled(false), isTrue);
    expect(h.biometrics.prompts, prompts);
    expect(h.session.biometricEnabled, isFalse);
  });
}
