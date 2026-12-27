import 'package:flutter/material.dart';
import 'package:package_info_plus/package_info_plus.dart';

import 'app/app.dart';
import 'app/config.dart';
import 'core/storage/key_value_store.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final info = await PackageInfo.fromPlatform();
  final apiBaseUrl = await AppConfigDefaults.resolveApiBaseUrl();
  runApp(
    HireHubApp(
      dependencies: AppDependencies(
        store: SecureKeyValueStore(),
        apiBaseUrl: apiBaseUrl,
        appVersion: info.version,
      ),
    ),
  );
}
