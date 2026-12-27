import '../../core/api/api_exception.dart';

/// Where a screen's first load stands.
enum LoadStatus { loading, ready, error }

/// A user-facing message for a failed call (the server's problem text or a network hint).
String errorText(Object error) {
  if (error is ApiException) return error.message;
  return 'Something went wrong. Try again.';
}
