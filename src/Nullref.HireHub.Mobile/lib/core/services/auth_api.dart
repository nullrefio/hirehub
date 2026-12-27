import '../api/api_client.dart';
import '../models/auth_models.dart';

/// The anonymous auth endpoints of the MobileApi (staff login, candidate agency search, link and
/// code verification, refresh) plus logout.
class AuthApi {
  AuthApi(this._api);

  final ApiClient _api;

  Future<StaffLoginResponse> staffLogin({
    required String email,
    required String password,
    required DeviceInfo device,
  }) async {
    final json = await _api.post(
      'auth/staff/login',
      body: {'email': email, 'password': password, 'device': device.toJson()},
      anonymous: true,
    );
    return StaffLoginResponse.fromJson(json as Map<String, dynamic>);
  }

  Future<List<Agency>> searchAgencies(String query) async {
    final json = await _api.get('auth/candidate/agencies', query: {'q': query}, anonymous: true);
    return [
      for (final item in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
        Agency.fromJson(item as Map<String, dynamic>),
    ];
  }

  /// Demo login: the sample candidates of an agency. 404 when the server has demo off or the
  /// agency is unknown.
  Future<List<DemoAccount>> demoAccounts(String tenantSlug) async {
    final json = await _api.get('auth/candidate/demo-accounts', query: {'tenantSlug': tenantSlug}, anonymous: true);
    return [
      for (final item in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
        DemoAccount.fromJson(item as Map<String, dynamic>),
    ];
  }

  /// Demo login: signs in as a sample candidate (same answer as [verifyToken]). 404 on failure.
  Future<CandidateLoginResponse> demoLogin({
    required String tenantSlug,
    required String key,
    required DeviceInfo device,
  }) async {
    final json = await _api.post(
      'auth/candidate/demo-login',
      body: {'tenantSlug': tenantSlug, 'key': key, 'device': device.toJson()},
      anonymous: true,
    );
    return CandidateLoginResponse.fromJson(json as Map<String, dynamic>);
  }

  /// Always answers 202; the email carries the link and the 6-digit code.
  Future<void> requestLink({required String tenantSlug, required String email, required DeviceInfo device}) async {
    await _api.post(
      'auth/candidate/request-link',
      body: {'tenantSlug': tenantSlug, 'email': email, 'device': device.toJson()},
      anonymous: true,
    );
  }

  Future<CandidateLoginResponse> verifyToken({
    required String tenantSlug,
    required String token,
    required DeviceInfo device,
  }) async {
    final json = await _api.post(
      'auth/candidate/verify',
      body: {'tenantSlug': tenantSlug, 'token': token, 'device': device.toJson()},
      anonymous: true,
    );
    return CandidateLoginResponse.fromJson(json as Map<String, dynamic>);
  }

  Future<CandidateLoginResponse> verifyCode({
    required String tenantSlug,
    required String email,
    required String code,
    required DeviceInfo device,
  }) async {
    final json = await _api.post(
      'auth/candidate/verify-code',
      body: {'tenantSlug': tenantSlug, 'email': email, 'code': code, 'device': device.toJson()},
      anonymous: true,
    );
    return CandidateLoginResponse.fromJson(json as Map<String, dynamic>);
  }

  /// Exchanges a refresh token (the server rotates it). Throws [ApiException] 401 when rejected.
  Future<MobileTokens> refresh(String refreshToken) async {
    final json = await _api.post('auth/refresh', body: {'refreshToken': refreshToken}, anonymous: true);
    return MobileTokens.fromJson(json as Map<String, dynamic>);
  }

  /// Revokes the current session (needs the access token of the side being signed out).
  Future<void> logout({String? accessToken}) async {
    await _api.post('auth/logout', bearer: accessToken);
  }

  Future<StaffProfile> recruiterMe() async {
    final json = await _api.get('recruiter/me');
    return StaffProfile.fromJson(json as Map<String, dynamic>);
  }
}
