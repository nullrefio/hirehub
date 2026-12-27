import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/push/push_service.dart';
import 'package:hirehub_mobile/core/push/push_transport.dart';
import 'package:hirehub_mobile/core/services/device_api.dart';
import 'package:hirehub_mobile/core/services/meta_api.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:hirehub_mobile/core/version/version_gate.dart';
import 'package:http/http.dart' as http;

import 'helpers/fakes.dart';

class _FakeTransport implements PushTransport {
  final bool ready = true;
  final String token = 'fcm-token-1';
  final refreshes = StreamController<String>.broadcast();
  void Function(String route)? open;

  @override
  Future<bool> initialize({required void Function(PushMessage message) onForeground, required void Function(String route) onOpen}) async {
    open = onOpen;
    return ready;
  }

  @override
  Future<String?> requestToken() async => ready ? token : null;

  @override
  Stream<String> get tokenRefreshes => refreshes.stream;
}

Future<http.Response> _ok(http.Request r) async {
  if (r.url.path.endsWith('devices/current')) return json({});
  if (r.url.path.endsWith('auth/refresh')) return json(tokensJson());
  if (r.url.path.endsWith('recruiter/me')) return json(profileJson());
  return json({}, 404);
}

void main() {
  Future<(Harness, PushService, List<String>)> setUp(PushTransport transport) async {
    final h = Harness(
      handler: _ok,
      store: MemoryKeyValueStore({'staff_refresh': 'acme.s', 'biometric_enabled': '0', 'device_id': 'dev-1'}),
    );
    final opened = <String>[];
    final push = PushService(
      transport: transport,
      deviceApi: DeviceApi(h.api),
      session: h.session,
      onOpenRoute: opened.add,
      timeZoneLookup: () async => 'America/Chicago',
      localeLookup: () => 'en-US',
    );
    await h.session.restore();
    h.session.staff!.accessToken = 'tok';
    return (h, push, opened);
  }

  test('without Firebase the device is still registered, just without a token', () async {
    final (h, push, _) = await setUp(NoPushTransport());
    await push.start();
    expect(push.available, isFalse);
    final put = h.log.where('PUT', 'devices/current').single;
    expect(put.body, contains('"deviceId":"dev-1"'));
    expect(put.body, contains('"pushToken":null'));
    expect(put.body, contains('"timeZone":"America/Chicago"'));
    push.dispose();
  });

  test('with a token it is sent on registration and again when it refreshes', () async {
    final transport = _FakeTransport();
    final (h, push, _) = await setUp(transport);
    await push.start();
    expect(push.available, isTrue);
    expect(h.log.where('PUT', 'devices/current').single.body, contains('"pushToken":"fcm-token-1"'));

    transport.refreshes.add('fcm-token-2');
    await Future<void>.delayed(const Duration(milliseconds: 200));
    final puts = h.log.where('PUT', 'devices/current');
    expect(puts, hasLength(2));
    expect(puts.last.body, contains('fcm-token-2'));
    push.dispose();
  });

  test('a tap on a notification is routed through onOpenRoute', () async {
    final transport = _FakeTransport();
    final (_, push, opened) = await setUp(transport);
    await push.start();
    transport.open!('/recruiter/today');
    expect(opened, ['/recruiter/today']);
    push.dispose();
  });

  test('registration failure never throws', () async {
    final h = Harness(
      handler: (r) async => throw http.ClientException('offline'),
      store: MemoryKeyValueStore({'staff_refresh': 'acme.s', 'biometric_enabled': '0'}),
    );
    await h.session.restore();
    h.session.staff!.accessToken = 'tok';
    final push = PushService(transport: NoPushTransport(), deviceApi: DeviceApi(h.api), session: h.session, onOpenRoute: (_) {});
    await push.start();
    push.dispose();
  });

  test('VersionGate blocks only when the installed version is below the minimum', () async {
    Future<VersionGate> gate(String installed, String min) async {
      final h = Harness(handler: (r) async => json({'minSupportedVersion': min, 'features': {}, 'supportEmail': 's@hirehub.cc'}));
      final g = VersionGate(metaApi: MetaApi(h.api), installedVersion: installed);
      await g.check();
      return g;
    }

    expect((await gate('1.0.0', '1.0.0')).updateRequired, isFalse);
    expect((await gate('1.0.0', '1.1.0')).updateRequired, isTrue);
    expect((await gate('2.0.0', '1.9.0')).updateRequired, isFalse);

    final failing = VersionGate(
      metaApi: MetaApi(Harness(handler: (r) async => http.Response('', 500)).api),
      installedVersion: '0.0.1',
    );
    await failing.check();
    expect(failing.updateRequired, isFalse, reason: 'a failed check never locks people out');
  });
}
