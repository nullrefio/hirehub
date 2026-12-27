import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;

import 'api_exception.dart';
import 'form_payload.dart';

/// Reads the access token of the active session (null when there is none or it is unknown).
typedef AccessTokenReader = String? Function();

/// Exchanges the stored refresh token for new tokens and returns the new access token, or null
/// when the session cannot be refreshed any more (the refresh token was rejected). A network
/// failure must throw an [ApiException] with status 0 instead, so the user is not signed out
/// because of a bad connection.
typedef TokenRefresher = Future<String?> Function();

/// Hand-written HTTP client of the MobileApi (`API_BASE_URL`, default
/// `https://mobile.hirehub.cc/api/v1`).
///
/// One place handles 401 (MOBILE-APP-PLAN.md 3.4): the request is retried once after a refresh, all
/// concurrent 401s share one in-flight refresh (a mutex), and a second 401 broadcasts
/// [onUnauthorized] so `SessionService` can sign out.
class ApiClient {
  ApiClient({required this.baseUrl, http.Client? httpClient}) : _http = httpClient ?? http.Client();

  final String baseUrl;
  final http.Client _http;
  final StreamController<void> _unauthorized = StreamController<void>.broadcast();

  AccessTokenReader? accessTokenReader;
  TokenRefresher? tokenRefresher;
  Future<String?>? _refreshing;

  /// Fires when an authenticated request is still refused after a refresh.
  Stream<void> get onUnauthorized => _unauthorized.stream;

  Uri _uri(String path, Map<String, dynamic>? query) {
    final root = baseUrl.replaceAll(RegExp(r'/+$'), '');
    final base = Uri.parse('$root/${path.replaceAll(RegExp(r'^/+'), '')}');
    if (query == null || query.isEmpty) return base;
    return base.replace(queryParameters: {
      ...base.queryParameters,
      for (final e in query.entries)
        if (e.value != null) e.key: e.value.toString(),
    });
  }

  /// [bearer] sends that exact token (no refresh, no retry): a call on behalf of an agency that is
  /// not the active one (`SessionService.callAsCandidate`).
  Future<dynamic> get(String path, {Map<String, dynamic>? query, bool anonymous = false, String? bearer}) =>
      _send('GET', path, query: query, anonymous: anonymous, bearer: bearer);

  /// A GET whose answer is a file (the resume): the raw body bytes, with the same 401 handling.
  Future<List<int>> getBytes(String path, {Map<String, dynamic>? query}) async =>
      (await _send('GET', path, query: query, anonymous: false, raw: true)) as List<int>;

  /// [bearer] sends that exact token (no refresh, no retry); used to sign out a side that is not
  /// the active one.
  Future<dynamic> post(String path, {Object? body, bool anonymous = false, String? bearer}) =>
      _send('POST', path, body: body, anonymous: anonymous, bearer: bearer);

  Future<dynamic> put(String path, {Object? body, bool anonymous = false, String? bearer}) =>
      _send('PUT', path, body: body, anonymous: anonymous, bearer: bearer);

  /// A `multipart/form-data` POST (a document upload); [onProgress] reports the share sent.
  Future<dynamic> postForm(String path, FormPayload form, {UploadProgress? onProgress}) =>
      _send('POST', path, anonymous: false, form: form, onProgress: onProgress);

  /// A `multipart/form-data` PUT.
  Future<dynamic> putForm(String path, FormPayload form, {UploadProgress? onProgress}) =>
      _send('PUT', path, anonymous: false, form: form, onProgress: onProgress);

  Future<dynamic> delete(String path, {bool anonymous = false}) => _send('DELETE', path, anonymous: anonymous);

  Future<dynamic> _send(
    String method,
    String path, {
    Map<String, dynamic>? query,
    Object? body,
    required bool anonymous,
    String? bearer,
    bool raw = false,
    FormPayload? form,
    UploadProgress? onProgress,
  }) async {
    if (bearer != null) {
      return _decode(await _once(method, path, query, body, bearer), raw);
    }
    String? token = anonymous ? null : accessTokenReader?.call();
    if (!anonymous && token == null && tokenRefresher != null) {
      // Signed in, but the access token is not known yet (cold start): refresh first.
      token = await _refreshOnce(null);
      if (token == null) {
        _unauthorized.add(null);
        throw const ApiException(401, 'Your session has ended. Please sign in again.');
      }
    }
    var response = await _once(method, path, query, body, token, form, onProgress);
    if (response.statusCode == 401 && !anonymous && tokenRefresher != null) {
      final current = accessTokenReader?.call();
      // Another request may already have refreshed while this one was in flight.
      final fresh = (current != null && current != token) ? current : await _refreshOnce(token);
      if (fresh == null) {
        _unauthorized.add(null);
        throw const ApiException(401, 'Your session has ended. Please sign in again.');
      }
      response = await _once(method, path, query, body, fresh, form, onProgress);
      if (response.statusCode == 401) {
        _unauthorized.add(null);
        throw const ApiException(401, 'Your session has ended. Please sign in again.');
      }
    }
    return _decode(response, raw);
  }

  Future<String?> _refreshOnce(String? failedToken) {
    final running = _refreshing;
    if (running != null) return running;
    final refresher = tokenRefresher!;
    final future = refresher().whenComplete(() => _refreshing = null);
    _refreshing = future;
    return future;
  }

  Future<http.Response> _once(
    String method,
    String path,
    Map<String, dynamic>? query,
    Object? body,
    String? token, [
    FormPayload? form,
    UploadProgress? onProgress,
  ]) async {
    final http.BaseRequest request;
    var timeout = const Duration(seconds: 30);
    if (form != null) {
      final boundary = 'hirehub-${DateTime.now().microsecondsSinceEpoch}';
      request = ProgressRequest(method, _uri(path, query), form.encode(boundary), onProgress)
        ..headers['Accept'] = 'application/json'
        ..headers['Content-Type'] = 'multipart/form-data; boundary=$boundary';
      timeout = const Duration(minutes: 3);
    } else {
      final plain = http.Request(method, _uri(path, query))
        ..headers['Accept'] = 'application/json'
        ..headers['Content-Type'] = 'application/json';
      if (body != null) plain.body = jsonEncode(body);
      request = plain;
    }
    if (token != null) request.headers['Authorization'] = 'Bearer $token';
    try {
      return await http.Response.fromStream(await _http.send(request).timeout(timeout));
    } catch (_) {
      throw const ApiException(0, 'Could not reach HireHub. Check your connection and try again.');
    }
  }

  dynamic _decode(http.Response response, [bool raw = false]) {
    final status = response.statusCode;
    if (status >= 200 && status < 300) {
      if (raw) return response.bodyBytes;
      if (response.bodyBytes.isEmpty) return null;
      return jsonDecode(utf8.decode(response.bodyBytes));
    }
    final body = _problemBody(response);
    final code = body?['code'];
    throw ApiException(status, _problemMessage(response) ?? 'Request failed ($status).', code: code is String ? code : null, extra: body ?? const {});
  }

  Map<String, dynamic>? _problemBody(http.Response response) {
    try {
      final body = jsonDecode(utf8.decode(response.bodyBytes));
      return body is Map<String, dynamic> ? body : null;
    } catch (_) {
      return null;
    }
  }

  String? _problemMessage(http.Response response) {
    try {
      final body = jsonDecode(utf8.decode(response.bodyBytes));
      if (body is Map<String, dynamic>) {
        final detail = body['detail'] ?? body['title'] ?? body['errorMessage'];
        if (detail is String && detail.isNotEmpty) return detail;
      }
    } catch (_) {
      // Not JSON (the host answers bare 400s and 401s): use the status message.
    }
    return null;
  }

  void dispose() {
    _unauthorized.close();
    _http.close();
  }
}
