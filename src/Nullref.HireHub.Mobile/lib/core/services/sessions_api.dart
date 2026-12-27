import '../api/api_client.dart';
import '../models/notification_models.dart';

/// The devices signed in to one side's account (`GET/DELETE {side}/sessions`).
class SessionsApi {
  SessionsApi(this._api, this._prefix);

  /// The recruiter's devices.
  SessionsApi.recruiter(ApiClient api) : this(api, 'recruiter');

  /// The candidate's devices.
  SessionsApi.candidate(ApiClient api) : this(api, 'candidate');

  final ApiClient _api;
  final String _prefix;

  Future<List<MobileSessionInfo>> list() async {
    final json = await _api.get('$_prefix/sessions');
    return [
      for (final i in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
        MobileSessionInfo.fromJson(i as Map<String, dynamic>),
    ];
  }

  Future<void> revoke(String id) async {
    await _api.delete('$_prefix/sessions/$id');
  }
}
