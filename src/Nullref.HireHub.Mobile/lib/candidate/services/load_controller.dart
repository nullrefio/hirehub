import 'package:flutter/foundation.dart';

import '../../core/api/api_exception.dart';
import '../../core/util/load_status.dart';

/// A screen's data: loads once, keeps the last good data when a refresh fails (the screen shows a
/// "could not refresh" hint instead of an error page), and is safe against late answers after
/// the screen is gone.
class LoadController<T> extends ChangeNotifier {
  LoadController(this._fetch);

  final Future<T> Function() _fetch;

  LoadStatus status = LoadStatus.loading;
  String? error;
  String? refreshError;
  int? errorStatus;
  T? data;
  bool _disposed = false;

  Future<void> load() async {
    try {
      data = await _fetch();
      status = LoadStatus.ready;
      error = null;
      refreshError = null;
      errorStatus = null;
    } catch (e) {
      errorStatus = e is ApiException ? e.status : null;
      if (status == LoadStatus.ready) {
        refreshError = errorText(e);
      } else {
        status = LoadStatus.error;
        error = errorText(e);
      }
    }
    changed();
  }

  /// Replaces the data after an action returned the new state.
  void replace(T value) {
    data = value;
    status = LoadStatus.ready;
    refreshError = null;
    changed();
  }

  @protected
  void changed() {
    if (!_disposed) notifyListeners();
  }

  bool get disposed => _disposed;

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
