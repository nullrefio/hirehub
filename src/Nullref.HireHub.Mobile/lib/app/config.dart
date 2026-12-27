import 'dart:io';

import 'package:flutter/foundation.dart';

/// Build-time configuration: `--dart-define=API_BASE_URL=https://host/api/v1`.
abstract final class AppConfigDefaults {
  static const String defaultApiBaseUrl = 'https://mobile.hirehub.cc/api/v1';

  /// The local `Nullref.HireHub.MobileApi` dev server's port (launchSettings.json).
  static const int localDevPort = 56194;

  /// Build-time override; empty when not supplied.
  static const String apiBaseUrlOverride = String.fromEnvironment('API_BASE_URL');

  /// The override or the production default: what a release build uses. Debug builds use
  /// [resolveApiBaseUrl].
  static const String apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: defaultApiBaseUrl);

  /// The API base URL, resolved once at startup (copied from the NorthwindTherapy mobile app):
  /// 1. `--dart-define=API_BASE_URL=...` always wins.
  /// 2. A release build uses [defaultApiBaseUrl].
  /// 3. A debug build uses the local MobileApi: `http://10.0.2.2:56194/api/v1` on an Android
  ///    emulator (10.0.2.2 is the emulator's alias for the host's loopback), and
  ///    `http://localhost:56194/api/v1` anywhere else (iOS simulator; a real Android device needs
  ///    `adb reverse tcp:56194 tcp:56194`).
  static Future<String> resolveApiBaseUrl() async {
    if (apiBaseUrlOverride.isNotEmpty) return apiBaseUrlOverride;
    if (!kDebugMode) return defaultApiBaseUrl;
    return await _isAndroidEmulator()
        ? 'http://10.0.2.2:$localDevPort/api/v1'
        : 'http://localhost:$localDevPort/api/v1';
  }

  /// Debug builds only: asks `getprop` whether this is an emulator (`ro.kernel.qemu` is set).
  static Future<bool> _isAndroidEmulator() async {
    if (!Platform.isAndroid) return false;
    try {
      final result = await Process.run('getprop', ['ro.kernel.qemu'], runInShell: true);
      return result.stdout.toString().trim().isNotEmpty;
    } catch (_) {
      return false; // assume a real device rather than guess
    }
  }

  /// Demo login: instead of the real sign-in screens the app lists the seeded demo people and signs
  /// in with one tap (no email or password to know). On by default while HireHub is a demo;
  /// `--dart-define=DEMO_LOGIN=false` restores the real screens. Needs `DemoSite:CandidateLinksEnabled`
  /// on the MobileApi host and the MockData seeded with its default password (README, "Demo login").
  static const bool demoLogin = bool.fromEnvironment('DEMO_LOGIN', defaultValue: true);

  /// Where "Update" sends people when the installed version is below the minimum (store pages
  /// replace this once the apps are published).
  static const String updateUrl = 'https://hirehub.cc/app';
}
