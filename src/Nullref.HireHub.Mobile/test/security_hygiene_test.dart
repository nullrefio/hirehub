import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// Static checks for the store-review security points of MOBILE-APP-PLAN.md section 8.
/// Runs from the package root (`flutter test`).
void main() {
  String read(String path) => File(path).readAsStringSync();
  final dartFiles = Directory('lib').listSync(recursive: true).whereType<File>().where((f) => f.path.endsWith('.dart')).toList();

  test('release traffic is HTTPS only on Android (cleartext only in the debug manifest) and iOS keeps ATS defaults', () {
    final main = read('android/app/src/main/AndroidManifest.xml');
    expect(main, contains('android:usesCleartextTraffic="false"'));
    expect(main, isNot(contains('networkSecurityConfig')));
    expect(main, contains('android:allowBackup="false"'), reason: 'refresh tokens must not be backed up');
    expect(read('android/app/src/debug/AndroidManifest.xml'), contains('android:usesCleartextTraffic="true"'));
    expect(read('android/app/src/profile/AndroidManifest.xml'), isNot(contains('usesCleartextTraffic="true"')));
    final plist = read('ios/Runner/Info.plist');
    expect(plist, isNot(contains('NSAppTransportSecurity')), reason: 'no ATS exceptions');
    expect(plist, isNot(contains('NSAllowsArbitraryLoads')));
  });

  test('the default API base URL is https', () {
    final config = dartFiles.firstWhere((f) => f.path.replaceAll('\\', '/').endsWith('app/config.dart'));
    expect(read(config.path), contains("'https://mobile.hirehub.cc/api/v1'"));
  });

  test('no print() or developer.log; debugPrint only logs the error object', () {
    for (final f in dartFiles) {
      final text = read(f.path);
      expect(RegExp(r'(?<![A-Za-z_.])print\(').hasMatch(text), isFalse, reason: '${f.path} uses print()');
      expect(text.contains('developer.log') || text.contains('dart:developer'), isFalse, reason: f.path);
      for (final m in RegExp(r'debugPrint\((.*)\)').allMatches(text)) {
        final args = m.group(1)!;
        final interpolations = RegExp(r'\$\{?(\w+)').allMatches(args).map((x) => x.group(1)).toList();
        expect(interpolations.every((i) => i == 'e' || i == 'error'), isTrue, reason: '${f.path}: $args could log personal data');
      }
    }
  });

  test('only the secure key-value store touches device storage, and no other persistence package is used', () {
    final pubspec = read('pubspec.yaml');
    for (final p in ['shared_preferences', 'sqflite', 'hive', 'isar', 'drift', 'path_provider']) {
      expect(pubspec.contains('  $p:'), isFalse, reason: 'unexpected persistence package $p');
    }
    for (final f in dartFiles) {
      final text = read(f.path);
      if (f.path.replaceAll('\\', '/').endsWith('core/storage/key_value_store.dart')) continue;
      expect(text.contains('FlutterSecureStorage'), isFalse, reason: '${f.path} must go through KeyValueStore');
      // The one allowed disk write: a resume is written to a temp file for the system viewer and deleted again
      // (contact_actions.dart, covered by recruiter_services_test).
      if (f.path.replaceAll('\\', '/').endsWith('recruiter/services/contact_actions.dart')) continue;
      expect(text.contains('writeAs'), isFalse, reason: '${f.path} writes files to disk');
    }
  });

  test('persisted keys are limited to the documented set', () {
    final text = read('lib/core/session/session_service.dart');
    final keys = RegExp(r"static const _k\w+ = '([^']+)'").allMatches(text).map((m) => m.group(1)).toSet();
    // Refresh tokens and the device id, plus non-sensitive UI state. No access tokens, no profile data.
    for (final k in keys) {
      expect(k, isNot(contains('access')), reason: 'access tokens are memory only');
    }
    expect(keys.where((k) => k!.contains('refresh')).length, 2);
    expect(keys.any((k) => k!.contains('device')), isTrue);
  });

  test('FLAG_SECURE is wired for the recruiter side and iOS blurs when inactive', () {
    final kotlin = read('android/app/src/main/kotlin/cc/hirehub/app/MainActivity.kt');
    expect(kotlin, contains('FLAG_SECURE'));
    expect(kotlin, contains('cc.hirehub.app/privacy'));
    final shield = read('lib/core/security/privacy_shield.dart');
    expect(shield, contains('BackdropFilter'));
    expect(shield, contains('AppLifecycleState.inactive'));
    expect(shield, contains('AppSide.staff'));
  });

  test('release builds are signed from key.properties which is git-ignored', () {
    final gradle = read('android/app/build.gradle.kts');
    expect(gradle, contains('key.properties'));
    expect(read('android/.gitignore'), contains('key.properties'));
    expect(read('android/.gitignore'), contains('*.jks'));
    expect(File('android/key.properties.example').existsSync(), isTrue);
    expect(File('android/key.properties').existsSync(), isFalse, reason: 'never commit real signing secrets');
  });
}
