import 'dart:async';
import 'dart:convert';
import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';

import '../api/api_client.dart';
import '../api/api_exception.dart';
import '../models/auth_models.dart';
import '../services/auth_api.dart';
import '../storage/key_value_store.dart';
import 'biometric_authenticator.dart';
import 'session_models.dart';

/// The only source of truth for who is signed in (MOBILE-APP-PLAN.md 3.2 to 3.5).
///
/// * At most one staff session per device, and one candidate session PER AGENCY (tenant slug,
///   MOBILE-APP-PLAN.md 3.5). [activeSide] decides which shell is shown and [candidate] is the
///   active agency's session; switching side or agency needs no new sign-in. Each agency keeps its
///   own refresh token, so one agency's rejected token never signs the others out.
/// * Only the refresh tokens, the device id and a few settings are persisted (secure storage);
///   access tokens and profiles live in memory.
/// * The recruiter side sits behind a local biometric gate on launch and after
///   [lockAfter] in the background.
class SessionService extends ChangeNotifier {
  SessionService({
    required this._store,
    required this._api,
    required this._authApi,
    required this._biometrics,
    required this.appVersion,
    String? platform,
    DateTime Function()? clock,
    this.lockAfter = const Duration(minutes: 5),
  })  : platform = platform ?? _defaultPlatform(),
        _clock = clock ?? DateTime.now {
    _api
      ..accessTokenReader = _activeAccessToken
      ..tokenRefresher = _refreshActive;
    _unauthorizedSub = _api.onUnauthorized.listen((_) => _onUnauthorized());
  }

  static const _kDeviceId = 'device_id';
  static const _kStaffRefresh = 'staff_refresh';
  // Single-agency format of versions before multi-agency (read once, then migrated).
  static const _kLegacyCandidateRefresh = 'candidate_refresh';
  static const _kLegacyCandidateMeta = 'candidate_meta';
  static const _kCandidateSessions = 'candidate_sessions';
  static const _kActiveCandidate = 'active_candidate';
  static const _kRememberedSide = 'remembered_side';
  static const _kActiveSide = 'active_side';
  static const _kBiometric = 'biometric_enabled';
  static const _kBiometricAsked = 'biometric_asked';

  final KeyValueStore _store;
  final ApiClient _api;
  final AuthApi _authApi;
  final BiometricAuthenticator _biometrics;
  final DateTime Function() _clock;
  final String appVersion;
  final String platform;
  final Duration lockAfter;
  late final StreamSubscription<void> _unauthorizedSub;

  bool _initialized = false;
  String _deviceId = '';
  AppSide? _rememberedSide;
  AppSide? _activeSide;
  StaffSession? _staff;
  final Map<String, CandidateSession> _candidates = {};
  String? _activeCandidateSlug;
  final Map<String, Future<String?>> _candidateRefreshes = {};
  String? _rejectedSlug;
  Future<void> _persistQueue = Future<void>.value();
  bool _biometricEnabled = true;
  bool _biometricAsked = false;
  bool _staffLocked = false;
  DateTime? _backgroundedAt;

  bool get initialized => _initialized;
  String get deviceId => _deviceId;
  AppSide? get rememberedSide => _rememberedSide;
  AppSide? get activeSide => _activeSide;
  StaffSession? get staff => _staff;

  /// The active agency's candidate session.
  CandidateSession? get candidate => _candidates[_activeCandidateSlug];

  /// Every agency this device is signed in to, in the order they were added.
  List<CandidateSession> get candidateSessions => List.unmodifiable(_candidates.values);
  CandidateSession? candidateFor(String slug) => _candidates[slug.toLowerCase()];
  bool hasCandidateFor(String slug) => _candidates.containsKey(slug.toLowerCase());
  bool get hasStaff => _staff != null;
  bool get hasCandidate => _candidates.isNotEmpty;
  bool get hasBothSides => hasStaff && hasCandidate;
  bool get isSignedIn => _activeSide != null;
  bool get biometricEnabled => _biometricEnabled;
  bool get biometricAsked => _biometricAsked;

  /// True while the recruiter shell must stay hidden behind the biometric prompt.
  bool get locked => _activeSide == AppSide.staff && _staff != null && _staffLocked;

  bool hasSession(AppSide side) => side == AppSide.staff ? hasStaff : hasCandidate;

  DeviceInfo get deviceInfo => DeviceInfo(deviceId: _deviceId, platform: platform, appVersion: appVersion);

  // ---- startup --------------------------------------------------------------------------

  /// Loads the persisted state. Call once before the first frame that needs a route decision.
  Future<void> restore() async {
    var id = await _store.read(_kDeviceId);
    if (id == null || id.isEmpty) {
      id = generateDeviceId();
      await _store.write(_kDeviceId, id);
    }
    _deviceId = id;
    _rememberedSide = _parseSide(await _store.read(_kRememberedSide));
    _biometricEnabled = (await _store.read(_kBiometric)) != '0';
    _biometricAsked = (await _store.read(_kBiometricAsked)) == '1';

    final staffRefresh = await _store.read(_kStaffRefresh);
    if (staffRefresh != null && staffRefresh.isNotEmpty) {
      _staff = StaffSession(refreshToken: staffRefresh);
    }
    await _restoreCandidates();

    final saved = _parseSide(await _store.read(_kActiveSide));
    if (saved != null && hasSession(saved)) {
      _activeSide = saved;
    } else if (hasStaff) {
      _activeSide = AppSide.staff;
    } else if (hasCandidate) {
      _activeSide = AppSide.candidate;
    }
    _rememberedSide ??= _activeSide;

    _staffLocked = hasStaff && _biometricEnabled && await _biometrics.isAvailable();
    _initialized = true;
    notifyListeners();

    if (_activeSide == AppSide.staff && !_staffLocked) {
      unawaited(loadStaffProfile());
    }
  }

  /// Loads the per-agency sessions; a device that still has the single-session format is migrated
  /// (new format written first, then the old keys removed) so existing users stay signed in.
  Future<void> _restoreCandidates() async {
    _candidates.clear();
    final raw = await _store.read(_kCandidateSessions);
    if (raw != null && raw.isNotEmpty) {
      try {
        for (final item in jsonDecode(raw) as List<dynamic>) {
          final m = item as Map<String, dynamic>;
          final refresh = m['refreshToken'] as String;
          if (refresh.isEmpty) continue;
          final slug = (m['tenantSlug'] as String).toLowerCase();
          _candidates[slug] = CandidateSession(
            refreshToken: refresh,
            tenantSlug: slug,
            tenantName: m['tenantName'] as String,
            email: m['email'] as String,
          );
        }
      } catch (_) {
        _candidates.clear();
        await _store.delete(_kCandidateSessions);
      }
    } else {
      final refresh = await _store.read(_kLegacyCandidateRefresh);
      final meta = await _store.read(_kLegacyCandidateMeta);
      if (refresh != null && refresh.isNotEmpty && meta != null) {
        try {
          final m = jsonDecode(meta) as Map<String, dynamic>;
          final slug = (m['tenantSlug'] as String).toLowerCase();
          _candidates[slug] = CandidateSession(
            refreshToken: refresh,
            tenantSlug: slug,
            tenantName: m['tenantName'] as String,
            email: m['email'] as String,
          );
          _activeCandidateSlug = slug;
          await _persistCandidates();
        } catch (_) {
          // Unreadable old format: the person signs in again.
        }
      }
    }
    // The old single-session keys must not linger next to the new format.
    await _store.delete(_kLegacyCandidateRefresh);
    await _store.delete(_kLegacyCandidateMeta);
    final active = (await _store.read(_kActiveCandidate))?.toLowerCase();
    _activeCandidateSlug = _candidates.containsKey(active) ? active : (_candidates.isEmpty ? null : _candidates.keys.first);
  }

  /// Writes every agency's session (and which one is active). Writes are queued and each one
  /// serialises the state as it is when it runs, so concurrent refreshes cannot leave an older
  /// snapshot behind.
  Future<void> _persistCandidates() {
    return _persistQueue = _persistQueue.then((_) async {
      try {
        if (_candidates.isEmpty) {
          await _store.delete(_kCandidateSessions);
          await _store.delete(_kActiveCandidate);
          return;
        }
        await _store.write(
          _kCandidateSessions,
          jsonEncode([
            for (final c in _candidates.values)
              {'tenantSlug': c.tenantSlug, 'tenantName': c.tenantName, 'email': c.email, 'refreshToken': c.refreshToken},
          ]),
        );
        await _store.write(_kActiveCandidate, _activeCandidateSlug ?? '');
      } catch (_) {
        // The in-memory state keeps working for this run.
      }
    });
  }

  static AppSide? _parseSide(String? raw) {
    for (final s in AppSide.values) {
      if (s.name == raw) return s;
    }
    return null;
  }

  /// A random v4 UUID (the app-generated device id of the plan).
  @visibleForTesting
  static String generateDeviceId([Random? random]) {
    final r = random ?? Random.secure();
    final b = List<int>.generate(16, (_) => r.nextInt(256));
    b[6] = (b[6] & 0x0f) | 0x40;
    b[8] = (b[8] & 0x3f) | 0x80;
    String hex(int from, int to) => b.sublist(from, to).map((x) => x.toRadixString(16).padLeft(2, '0')).join();
    return '${hex(0, 4)}-${hex(4, 6)}-${hex(6, 8)}-${hex(8, 10)}-${hex(10, 16)}';
  }

  static String _defaultPlatform() => defaultTargetPlatform == TargetPlatform.iOS ? 'Ios' : 'Android';

  // ---- sign in ----------------------------------------------------------------------------

  Future<void> signInStaff({required String email, required String password}) async {
    final response = await _authApi.staffLogin(email: email.trim(), password: password, device: deviceInfo);
    _staff = StaffSession(
      refreshToken: response.tokens.refreshToken,
      accessToken: response.tokens.accessToken,
      accessTokenExpiresAt: response.tokens.accessTokenExpiresAtUtc,
      profile: response.profile,
    );
    _staffLocked = false;
    await _store.write(_kStaffRefresh, response.tokens.refreshToken);
    await _setActive(AppSide.staff);
  }

  Future<void> signInCandidateWithCode({required String tenantSlug, required String email, required String code}) async {
    final response = await _authApi.verifyCode(
      tenantSlug: tenantSlug,
      email: email.trim(),
      code: code,
      device: deviceInfo,
    );
    await _applyCandidate(response);
  }

  /// Demo login: signs in as the sample candidate [key] of [tenantSlug] without an email.
  Future<void> signInCandidateDemo({required String tenantSlug, required String key}) async {
    final response = await _authApi.demoLogin(tenantSlug: tenantSlug, key: key, device: deviceInfo);
    await _applyCandidate(response);
  }

  Future<void> signInCandidateWithToken({required String tenantSlug, required String token}) async {
    final response = await _authApi.verifyToken(tenantSlug: tenantSlug, token: token, device: deviceInfo);
    await _applyCandidate(response);
  }

  /// Adds (or replaces, for the same agency) the candidate session of the agency in [response]
  /// and makes it the active one. Other agencies stay signed in.
  Future<void> _applyCandidate(CandidateLoginResponse response) async {
    final slug = response.tenantSlug.toLowerCase();
    _candidates[slug] = CandidateSession(
      refreshToken: response.tokens.refreshToken,
      accessToken: response.tokens.accessToken,
      accessTokenExpiresAt: response.tokens.accessTokenExpiresAtUtc,
      tenantSlug: slug,
      tenantName: response.tenantName,
      email: response.email,
    );
    _activeCandidateSlug = slug;
    await _persistCandidates();
    await _setActive(AppSide.candidate);
  }

  /// Makes another signed-in agency the active candidate session (and the candidate side the
  /// active side). False when this device has no session for [slug].
  Future<bool> switchCandidateAgency(String slug) async {
    final key = slug.toLowerCase();
    if (!_candidates.containsKey(key)) return false;
    if (_activeCandidateSlug != key) {
      _activeCandidateSlug = key;
      await _persistCandidates();
    }
    if (_activeSide != AppSide.candidate) {
      await _setActive(AppSide.candidate);
    } else {
      notifyListeners();
    }
    return true;
  }

  Future<void> _setActive(AppSide side) async {
    _activeSide = side;
    _rememberedSide = side;
    await _store.write(_kActiveSide, side.name);
    await _store.write(_kRememberedSide, side.name);
    notifyListeners();
  }

  /// Remembers the side chosen on the welcome screen (it only picks which sign-in to show).
  Future<void> rememberSide(AppSide side) async {
    _rememberedSide = side;
    await _store.write(_kRememberedSide, side.name);
    notifyListeners();
  }

  // ---- side switching ----------------------------------------------------------------------

  /// Swaps the shell without signing in again. Returns false when there is no such session.
  Future<bool> switchSide(AppSide side) async {
    if (!hasSession(side)) return false;
    if (_activeSide == side) return true;
    await _setActive(side);
    return true;
  }

  // ---- biometric gate ---------------------------------------------------------------------

  /// Prompts for the biometric check; true when the recruiter side is now visible.
  Future<bool> unlock() async {
    if (!_staffLocked) return true;
    final ok = await _biometrics.authenticate('Unlock HireHub to see your candidates');
    if (!ok) return false;
    _staffLocked = false;
    notifyListeners();
    unawaited(loadStaffProfile());
    return true;
  }

  Future<void> markBiometricAsked() async {
    _biometricAsked = true;
    await _store.write(_kBiometricAsked, '1');
    notifyListeners();
  }

  Future<bool> biometricsAvailable() => _biometrics.isAvailable();

  /// Turns the gate on (after one successful check) or off.
  Future<bool> setBiometricEnabled(bool enabled) async {
    if (enabled) {
      if (!await _biometrics.isAvailable()) return false;
      if (!await _biometrics.authenticate('Turn on the HireHub lock')) return false;
    }
    _biometricEnabled = enabled;
    await _store.write(_kBiometric, enabled ? '1' : '0');
    if (!enabled) _staffLocked = false;
    notifyListeners();
    return true;
  }

  /// Feed the app lifecycle here: after [lockAfter] in the background the recruiter side locks.
  void didChangeLifecycle(AppLifecycleState state) {
    switch (state) {
      case AppLifecycleState.paused:
      case AppLifecycleState.hidden:
        _backgroundedAt ??= _clock();
      case AppLifecycleState.resumed:
        final since = _backgroundedAt;
        _backgroundedAt = null;
        if (since != null && hasStaff && _biometricEnabled && _clock().difference(since) >= lockAfter && !_staffLocked) {
          _biometrics.isAvailable().then((available) {
            if (available) {
              _staffLocked = true;
              notifyListeners();
            }
          });
        }
      case AppLifecycleState.inactive:
      case AppLifecycleState.detached:
        break;
    }
  }

  // ---- tokens -----------------------------------------------------------------------------

  String? _activeAccessToken() {
    final side = _activeSide;
    if (side == null) return null;
    final String? token;
    final DateTime? expires;
    if (side == AppSide.staff) {
      token = _staff?.accessToken;
      expires = _staff?.accessTokenExpiresAt;
    } else {
      token = candidate?.accessToken;
      expires = candidate?.accessTokenExpiresAt;
    }
    if (token == null) return null;
    // Treat a token that is about to expire as unknown, so the client refreshes first.
    if (expires != null && !_clock().toUtc().isBefore(expires.subtract(const Duration(seconds: 30)))) return null;
    return token;
  }

  /// The [TokenRefresher] of the API client: rotates the active side's refresh token.
  Future<String?> _refreshActive() async {
    final side = _activeSide;
    if (side == null) return null;
    if (side == AppSide.candidate) {
      final active = candidate;
      if (active == null) return null;
      final token = await _refreshCandidate(active);
      if (token == null) _rejectedSlug = active.tenantSlug;
      return token;
    }
    final refreshToken = _staff?.refreshToken;
    if (refreshToken == null) return null;
    try {
      final tokens = await _authApi.refresh(refreshToken);
      _staff
        ?..refreshToken = tokens.refreshToken
        ..accessToken = tokens.accessToken
        ..accessTokenExpiresAt = tokens.accessTokenExpiresAtUtc;
      await _store.write(_kStaffRefresh, tokens.refreshToken);
      return tokens.accessToken;
    } on ApiException catch (e) {
      if (e.isNetwork) rethrow;
      // Rejected (401 or anything else definitive): the session cannot continue.
      return null;
    }
  }

  /// Rotates one agency's refresh token. One in-flight refresh per agency (the server revokes the
  /// chain when an old token is presented twice); agencies never share or affect each other.
  /// Returns null when the token was rejected, throws for a network failure.
  Future<String?> _refreshCandidate(CandidateSession session) {
    final running = _candidateRefreshes[session.tenantSlug];
    if (running != null) return running;
    // A block body: whenComplete would wait for a Future returned from the callback, and the map
    // holds this very future.
    final future = _doRefreshCandidate(session).whenComplete(() {
      _candidateRefreshes.remove(session.tenantSlug);
    });
    _candidateRefreshes[session.tenantSlug] = future;
    return future;
  }

  Future<String?> _doRefreshCandidate(CandidateSession session) async {
    try {
      final tokens = await _authApi.refresh(session.refreshToken);
      // The agency may have been signed out while the call was in flight.
      if (!identical(_candidates[session.tenantSlug], session)) return _candidates[session.tenantSlug]?.accessToken;
      session
        ..refreshToken = tokens.refreshToken
        ..accessToken = tokens.accessToken
        ..accessTokenExpiresAt = tokens.accessTokenExpiresAtUtc;
      await _persistCandidates();
      return tokens.accessToken;
    } on ApiException catch (e) {
      if (e.isNetwork) rethrow;
      return null;
    }
  }

  /// A valid access token of one agency's session (refreshing it when needed), or null when this
  /// device has no such session or the refresh was rejected. A rejected refresh removes only that
  /// agency; a network failure throws and changes nothing.
  Future<String?> accessTokenForCandidate(String slug, {bool forceRefresh = false}) async {
    final session = candidateFor(slug);
    if (session == null) return null;
    final token = session.accessToken;
    final expires = session.accessTokenExpiresAt;
    final fresh = token != null && (expires == null || _clock().toUtc().isBefore(expires.subtract(const Duration(seconds: 30))));
    if (fresh && !forceRefresh) return token;
    final refreshed = await _refreshCandidate(session);
    if (refreshed == null) {
      await _dropCandidate(session.tenantSlug);
      return null;
    }
    return refreshed;
  }

  /// Runs [call] with one agency's access token, not necessarily the active one. A 401 is retried
  /// once with a refreshed token; an agency whose session is gone yields a 401 [ApiException].
  Future<T> callAsCandidate<T>(String slug, Future<T> Function(String accessToken) call) async {
    const ended = ApiException(401, 'Your session has ended. Please sign in again.');
    var token = await accessTokenForCandidate(slug);
    if (token == null) throw ended;
    try {
      return await call(token);
    } on ApiException catch (e) {
      if (e.status != 401) rethrow;
      token = await accessTokenForCandidate(slug, forceRefresh: true);
      if (token == null) throw ended;
      return await call(token);
    }
  }

  Future<void> _onUnauthorized() async {
    final side = _activeSide;
    if (side == null) return;
    if (side == AppSide.candidate) {
      // Only the agency whose session was refused: the others keep working.
      final slug = _rejectedSlug ?? _activeCandidateSlug;
      _rejectedSlug = null;
      if (slug != null) await _dropCandidate(slug);
      return;
    }
    await _clearSide(side);
  }

  /// Fetches the recruiter profile (name, agency, permissions). False on failure.
  Future<bool> loadStaffProfile() async {
    final session = _staff;
    if (session == null) return false;
    try {
      final profile = await _authApi.recruiterMe();
      session.profile = profile;
      notifyListeners();
      return true;
    } catch (_) {
      return false;
    }
  }

  // ---- sign out ---------------------------------------------------------------------------

  /// Signs one side out: revokes the server session (best effort) and forgets the tokens. For
  /// the candidate side that means every agency ([signOutCandidate] signs out just one).
  Future<void> signOut(AppSide side) async {
    if (side == AppSide.candidate) {
      await signOutAllCandidates();
      return;
    }
    final token = _staff?.accessToken;
    if (token != null) {
      try {
        await _authApi.logout(accessToken: token);
      } catch (_) {
        // The server session expires on its own; local sign-out must never fail.
      }
    }
    await _clearSide(side);
  }

  Future<void> signOutActive() async {
    final side = _activeSide;
    if (side != null) await signOut(side);
  }

  /// Signs out of one agency only. The device stays signed in to the others; the next agency
  /// (in the order they were added) becomes the active one.
  Future<void> signOutCandidate(String slug) async {
    final session = candidateFor(slug);
    if (session == null) return;
    await _revoke(session);
    await _dropCandidate(session.tenantSlug);
  }

  /// "Sign out of all": every agency, server sessions revoked best effort.
  Future<void> signOutAllCandidates() async {
    for (final session in candidateSessions) {
      await _revoke(session);
    }
    await _clearSide(AppSide.candidate);
  }

  Future<void> _revoke(CandidateSession session) async {
    final token = session.accessToken;
    if (token == null) return;
    try {
      await _authApi.logout(accessToken: token);
    } catch (_) {
      // The server session expires on its own; local sign-out must never fail.
    }
  }

  /// Forgets one agency. When it was the active one another agency takes over; with none left the
  /// candidate side ends.
  Future<void> _dropCandidate(String slug) async {
    if (_candidates.remove(slug) == null) return;
    if (_candidates.isEmpty) {
      await _clearSide(AppSide.candidate);
      return;
    }
    if (_activeCandidateSlug == slug) _activeCandidateSlug = _candidates.keys.first;
    await _persistCandidates();
    notifyListeners();
  }

  Future<void> _clearSide(AppSide side) async {
    if (side == AppSide.staff) {
      _staff = null;
      _staffLocked = false;
      await _store.delete(_kStaffRefresh);
    } else {
      _candidates.clear();
      _activeCandidateSlug = null;
      await _persistCandidates();
    }
    if (_activeSide == side) {
      final other = side == AppSide.staff ? AppSide.candidate : AppSide.staff;
      _activeSide = hasSession(other) ? other : null;
      if (_activeSide != null) {
        await _store.write(_kActiveSide, other.name);
        _rememberedSide = other;
      } else {
        // Nothing left: back to the welcome screen, as the plan asks.
        _rememberedSide = null;
        await _store.delete(_kActiveSide);
        await _store.delete(_kRememberedSide);
      }
    }
    notifyListeners();
  }

  @override
  void dispose() {
    _unauthorizedSub.cancel();
    super.dispose();
  }
}
