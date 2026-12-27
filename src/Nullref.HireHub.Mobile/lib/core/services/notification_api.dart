import '../api/api_client.dart';
import '../models/notification_models.dart';

class NotificationApi {
  NotificationApi(this._api);

  final ApiClient _api;

  Future<NotificationInbox> inbox({int page = 1}) async {
    final json = await _api.get('notifications', query: {'page': page});
    return NotificationInbox.fromJson(json as Map<String, dynamic>);
  }

  Future<void> markRead(String id) async {
    await _api.post('notifications/$id/read');
  }

  Future<void> markAllRead() async {
    await _api.post('notifications/read-all');
  }

  Future<List<NotificationPreference>> preferences() async {
    final json = await _api.get('notification-preferences');
    return _prefs(json);
  }

  Future<List<NotificationPreference>> updatePreferences(List<NotificationPreference> preferences) async {
    final json = await _api.put('notification-preferences', body: {
      'preferences': [for (final p in preferences) p.toJson()],
    });
    return _prefs(json);
  }

  List<NotificationPreference> _prefs(dynamic json) => [
        for (final item in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
          NotificationPreference.fromJson(item as Map<String, dynamic>),
      ];
}
