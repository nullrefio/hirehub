import 'package:flutter/foundation.dart';

import '../services/meta_api.dart';

/// Compares dotted versions like `1.4.2` (a `+build` or `-pre` suffix is ignored). Returns a
/// negative number when [a] is older than [b].
int compareVersions(String a, String b) {
  List<int> parts(String v) => v
      .split(RegExp(r'[+\-]'))
      .first
      .split('.')
      .map((p) => int.tryParse(p) ?? 0)
      .toList();
  final x = parts(a);
  final y = parts(b);
  final n = x.length > y.length ? x.length : y.length;
  for (var i = 0; i < n; i++) {
    final xi = i < x.length ? x[i] : 0;
    final yi = i < y.length ? y[i] : 0;
    if (xi != yi) return xi.compareTo(yi);
  }
  return 0;
}

/// The minimum-version gate: `GET meta/app-config` says which app version is still supported.
/// A failed fetch never blocks the app.
class VersionGate extends ChangeNotifier {
  VersionGate({required this._metaApi, required this.installedVersion});

  final MetaApi _metaApi;
  final String installedVersion;

  String? _minVersion;
  String? _supportEmail;
  Map<String, bool> _features = const {};

  bool get updateRequired => _minVersion != null && compareVersions(installedVersion, _minVersion!) < 0;
  String? get minVersion => _minVersion;
  String? get supportEmail => _supportEmail;

  /// A server-side feature switch. A feature the server does not mention (or the config has not
  /// arrived yet) counts as on, so only an explicit `false` hides it.
  bool featureEnabled(String key) => _features[key] != false;

  Future<void> check() async {
    try {
      final config = await _metaApi.appConfig();
      _minVersion = config.minSupportedVersion;
      _supportEmail = config.supportEmail;
      _features = config.features;
      notifyListeners();
    } catch (_) {
      // Offline or server error: do not lock people out because the check failed.
    }
  }
}
