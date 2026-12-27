import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_timezone/flutter_timezone.dart';

import '../models/auth_models.dart';
import '../services/device_api.dart';
import '../session/session_service.dart';
import 'push_transport.dart';

/// Registers this device (and its FCM token when there is one) with the server through
/// `PUT devices/current`, shows foreground messages and routes taps (MOBILE-APP-PLAN.md 5.4, 6.5).
///
/// Works without Firebase: [available] is then false and the device is still registered, just
/// without a push token.
class PushService {
  PushService({
    required this._transport,
    required this._deviceApi,
    required this._session,
    required this.onOpenRoute,
    this.onForeground,
    Future<String?> Function()? timeZoneLookup,
    String Function()? localeLookup,
  })  : _timeZone = timeZoneLookup ?? _defaultTimeZone,
        _locale = localeLookup ?? _defaultLocale;

  final PushTransport _transport;
  final DeviceApi _deviceApi;
  final SessionService _session;
  final Future<String?> Function() _timeZone;
  final String Function() _locale;

  /// Called with a notification's `route` when the person taps it (background, terminated or a
  /// foreground banner).
  final void Function(String route) onOpenRoute;

  /// Called for every message received while the app is open.
  final void Function(PushMessage message)? onForeground;

  bool _available = false;
  StreamSubscription<String>? _refreshSub;
  final Set<String> _registered = {};
  bool _disposed = false;

  bool get available => _available;

  /// Initialises the transport and starts re-registering when the signed-in session changes.
  Future<void> start() async {
    try {
      _available = await _transport.initialize(
        onForeground: (m) => onForeground?.call(m),
        onOpen: onOpenRoute,
      );
    } catch (_) {
      _available = false;
    }
    _refreshSub = _transport.tokenRefreshes.listen((token) => registerDevice(token: token, force: true));
    _session.addListener(_onSessionChanged);
    await registerDevice();
  }

  void _onSessionChanged() {
    unawaited(registerDevice());
  }

  /// Registers the device for the active session and, for a candidate signed in to several
  /// agencies, for every agency (each agency keeps its own device registration, so a push for an
  /// agency that is not the active one still arrives). Skips what is already registered since the
  /// last call unless [force].
  Future<void> registerDevice({String? token, bool force = false}) async {
    if (_disposed || !_session.initialized) return;
    final side = _session.activeSide;
    if (side == null || (_session.locked)) return;
    if (force) _registered.clear();
    // Sessions that went away must be registered again if they come back.
    _registered.removeWhere((k) => k.startsWith('cand:') && !_session.hasCandidateFor(k.split(':')[1]));

    final activeKey = side == AppSide.staff ? 'staff' : 'cand:${_session.candidate?.tenantSlug}';
    final wanted = <String>[
      if (!_registered.contains('$activeKey:${_session.deviceId}')) '$activeKey:${_session.deviceId}',
      for (final c in _session.candidateSessions)
        if (!(side == AppSide.candidate && c.tenantSlug == _session.candidate?.tenantSlug) &&
            !_registered.contains('cand:${c.tenantSlug}:${_session.deviceId}'))
          'cand:${c.tenantSlug}:${_session.deviceId}',
    ];
    if (wanted.isEmpty) return;
    _registered.addAll(wanted);
    try {
      final pushToken = token ?? await _transport.requestToken();
      final timeZone = await _timeZone();
      for (final key in wanted) {
        try {
          if (key == '$activeKey:${_session.deviceId}') {
            await _upsert(pushToken, timeZone);
          } else {
            final slug = key.split(':')[1];
            await _session.callAsCandidate(slug, (bearer) => _upsert(pushToken, timeZone, bearer: bearer));
          }
        } catch (e) {
          // Retried on the next session change or app start; it must not surface.
          _registered.remove(key);
          debugPrint('Device registration failed: $e');
        }
      }
    } catch (e) {
      _registered.removeAll(wanted);
      debugPrint('Device registration failed: $e');
    }
  }

  Future<void> _upsert(String? pushToken, String? timeZone, {String? bearer}) => _deviceApi.upsertCurrent(
        deviceId: _session.deviceId,
        platform: _session.platform,
        appVersion: _session.appVersion,
        pushToken: pushToken,
        locale: _locale(),
        timeZone: timeZone,
        bearer: bearer,
      );

  static Future<String?> _defaultTimeZone() async {
    try {
      return (await FlutterTimezone.getLocalTimezone()).identifier;
    } catch (_) {
      return null;
    }
  }

  static String _defaultLocale() => PlatformDispatcher.instance.locale.toLanguageTag();

  void dispose() {
    _disposed = true;
    _refreshSub?.cancel();
    _session.removeListener(_onSessionChanged);
  }
}
