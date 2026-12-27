import 'package:flutter/material.dart';

import '../../core/storage/key_value_store.dart';

/// The user's theme choice (system by default, with an override in settings), persisted.
class ThemeController extends ChangeNotifier {
  ThemeController(this._store);

  static const storageKey = 'theme_mode';

  final KeyValueStore _store;
  ThemeMode _mode = ThemeMode.system;

  ThemeMode get mode => _mode;

  Future<void> load() async {
    final raw = await _store.read(storageKey);
    final loaded = ThemeMode.values.where((m) => m.name == raw);
    if (loaded.isNotEmpty && loaded.first != _mode) {
      _mode = loaded.first;
      notifyListeners();
    }
  }

  Future<void> setMode(ThemeMode mode) async {
    if (mode == _mode) return;
    _mode = mode;
    notifyListeners();
    await _store.write(storageKey, mode.name);
  }
}
