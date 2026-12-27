import '../api/api_client.dart';

/// `PUT devices/current`: registers or updates the push token and device details of the active
/// session (either side).
class DeviceApi {
  DeviceApi(this._api);

  final ApiClient _api;

  Future<void> upsertCurrent({
    required String deviceId,
    required String platform,
    required String appVersion,
    String? pushToken,
    String? locale,
    String? timeZone,
    String? bearer,
  }) async {
    await _api.put('devices/current', body: {
      'deviceId': deviceId,
      'platform': platform,
      'appVersion': appVersion,
      'pushToken': pushToken,
      'locale': locale,
      'timeZone': timeZone,
    }, bearer: bearer);
  }
}
