/// `AppConfigModel` of `GET meta/app-config`.
class AppConfig {
  const AppConfig({
    required this.minSupportedVersion,
    required this.features,
    required this.supportEmail,
  });

  factory AppConfig.fromJson(Map<String, dynamic> json) => AppConfig(
        minSupportedVersion: json['minSupportedVersion'] as String,
        features: {
          for (final e in (json['features'] as Map<String, dynamic>? ?? const {}).entries) e.key: e.value == true,
        },
        supportEmail: json['supportEmail'] as String,
      );

  final String minSupportedVersion;
  final Map<String, bool> features;
  final String supportEmail;
}
