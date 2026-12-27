import 'dart:async';
import 'dart:convert';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/painting.dart' show Color;
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

import '../deeplink/deep_link.dart' show routeWithTenant;

/// A push message as the app needs it: generic copy plus the data block `{type, route, tenantSlug}`.
class PushMessage {
  const PushMessage({this.title, this.body, this.data = const {}});

  final String? title;
  final String? body;
  final Map<String, String> data;

  String? get route => data['route'];
}

/// The platform side of push (Firebase and local notifications), behind an interface so the
/// service logic is testable and the app runs without Firebase configured.
abstract class PushTransport {
  /// Sets the transport up. Returns false when push is not available (no Firebase config,
  /// unsupported platform); never throws.
  Future<bool> initialize({required void Function(PushMessage message) onForeground, required void Function(String route) onOpen});

  /// Asks for notification permission and returns the FCM token, or null when unavailable.
  Future<String?> requestToken();

  Stream<String> get tokenRefreshes;
}

/// Used where push does not exist (tests, unconfigured builds).
class NoPushTransport implements PushTransport {
  @override
  Future<bool> initialize({required void Function(PushMessage message) onForeground, required void Function(String route) onOpen}) async =>
      false;

  @override
  Future<String?> requestToken() async => null;

  @override
  Stream<String> get tokenRefreshes => const Stream.empty();
}

/// Firebase Cloud Messaging plus `flutter_local_notifications` for foreground display.
///
/// Firebase needs per-environment files that are not in the repo (see README, "Firebase setup").
/// Until they exist `Firebase.initializeApp()` throws and [initialize] reports false: the app keeps
/// working and only registers the device without a token.
class FirebasePushTransport implements PushTransport {
  static const _channelId = 'hirehub_default';
  /// White-on-transparent status-bar icon (android/app/src/main/res/drawable-*/ic_stat_hirehub.png) and brand violet accent.
  static const _smallIcon = 'ic_stat_hirehub';
  static const _accent = Color(0xFF6252F0);
  static const _channelName = 'HireHub notifications';

  final FlutterLocalNotificationsPlugin _local = FlutterLocalNotificationsPlugin();
  bool _ready = false;
  int _nextId = 1;

  @override
  Future<bool> initialize({required void Function(PushMessage message) onForeground, required void Function(String route) onOpen}) async {
    try {
      await Firebase.initializeApp();
      final messaging = FirebaseMessaging.instance;

      await _local.initialize(
        settings: const InitializationSettings(
          android: AndroidInitializationSettings(_smallIcon),
          iOS: DarwinInitializationSettings(
            requestAlertPermission: false,
            requestBadgePermission: false,
            requestSoundPermission: false,
          ),
        ),
        onDidReceiveNotificationResponse: (response) {
          final route = _routeFromPayload(response.payload);
          if (route != null) onOpen(route);
        },
      );

      await messaging.setForegroundNotificationPresentationOptions(alert: false, badge: true, sound: false);

      FirebaseMessaging.onMessage.listen((m) {
        final message = PushMessage(
          title: m.notification?.title,
          body: m.notification?.body,
          data: {for (final e in m.data.entries) e.key: e.value?.toString() ?? ''},
        );
        onForeground(message);
        _showLocal(message);
      });
      FirebaseMessaging.onMessageOpenedApp.listen((m) {
        final route = m.data['route']?.toString();
        if (route != null) onOpen(routeWithTenant(route, m.data['tenantSlug']?.toString()));
      });
      final initial = await messaging.getInitialMessage();
      final initialRoute = initial?.data['route']?.toString();
      if (initialRoute != null) onOpen(routeWithTenant(initialRoute, initial?.data['tenantSlug']?.toString()));

      _ready = true;
      return true;
    } catch (e) {
      debugPrint('Push disabled (Firebase is not configured): $e');
      return false;
    }
  }

  Future<void> _showLocal(PushMessage message) async {
    try {
      await _local.show(
        id: _nextId++,
        title: message.title,
        body: message.body,
        notificationDetails: const NotificationDetails(
          android: AndroidNotificationDetails(
            _channelId,
            _channelName,
            icon: _smallIcon,
            color: _accent,
            importance: Importance.high,
            priority: Priority.high,
          ),
          iOS: DarwinNotificationDetails(),
        ),
        payload: jsonEncode(message.data),
      );
    } catch (_) {
      // A failed foreground banner must never break message handling.
    }
  }

  static String? _routeFromPayload(String? payload) {
    if (payload == null || payload.isEmpty) return null;
    try {
      final data = jsonDecode(payload) as Map<String, dynamic>;
      final route = data['route'] as String?;
      return route == null ? null : routeWithTenant(route, data['tenantSlug'] as String?);
    } catch (_) {
      return null;
    }
  }

  @override
  Future<String?> requestToken() async {
    if (!_ready) return null;
    try {
      final messaging = FirebaseMessaging.instance;
      final settings = await messaging.requestPermission();
      if (settings.authorizationStatus == AuthorizationStatus.denied) return null;
      return await messaging.getToken();
    } catch (_) {
      return null;
    }
  }

  @override
  Stream<String> get tokenRefreshes {
    if (!_ready) return const Stream.empty();
    return FirebaseMessaging.instance.onTokenRefresh;
  }
}
