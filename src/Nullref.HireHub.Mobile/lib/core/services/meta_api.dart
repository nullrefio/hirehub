import '../api/api_client.dart';
import '../models/app_config.dart';

class MetaApi {
  MetaApi(this._api);

  final ApiClient _api;

  Future<AppConfig> appConfig() async {
    final json = await _api.get('meta/app-config', anonymous: true);
    return AppConfig.fromJson(json as Map<String, dynamic>);
  }
}
