/// Hand-written models of MobileApi's auth contract (`openapi-v1.json`), no code generation.
library;

DateTime _date(Object? v) => DateTime.parse(v as String).toUtc();

/// Which half of the app a session or a screen belongs to.
enum AppSide { staff, candidate }

/// `MobileTokensModel`: the result of `POST auth/refresh` (either side).
class MobileTokens {
  const MobileTokens({
    required this.accessToken,
    required this.accessTokenExpiresAtUtc,
    required this.refreshToken,
    required this.refreshTokenExpiresAtUtc,
  });

  factory MobileTokens.fromJson(Map<String, dynamic> json) => MobileTokens(
        accessToken: json['accessToken'] as String,
        accessTokenExpiresAtUtc: _date(json['accessTokenExpiresAtUtc']),
        refreshToken: json['refreshToken'] as String,
        refreshTokenExpiresAtUtc: _date(json['refreshTokenExpiresAtUtc']),
      );

  final String accessToken;
  final DateTime accessTokenExpiresAtUtc;
  final String refreshToken;
  final DateTime refreshTokenExpiresAtUtc;
}

/// `MobileStaffProfileModel`.
class StaffProfile {
  const StaffProfile({
    required this.userId,
    required this.email,
    required this.firstName,
    required this.lastName,
    required this.tenantId,
    required this.tenantName,
    required this.tenantSlug,
    this.permissions = const [],
  });

  factory StaffProfile.fromJson(Map<String, dynamic> json) => StaffProfile(
        userId: json['userId'] as String,
        email: json['email'] as String,
        firstName: json['firstName'] as String,
        lastName: json['lastName'] as String,
        tenantId: json['tenantId'] as String,
        tenantName: json['tenantName'] as String,
        tenantSlug: json['tenantSlug'] as String,
        permissions: [
          for (final p in (json['permissions'] as List<dynamic>? ?? const [])) p as String,
        ],
      );

  final String userId;
  final String email;
  final String firstName;
  final String lastName;
  final String tenantId;
  final String tenantName;
  final String tenantSlug;

  /// Names of `PermissionConstants`; only used to show or hide actions in the UI.
  final List<String> permissions;

  String get fullName => '$firstName $lastName'.trim();
  bool can(String permission) => permissions.contains(permission);
}

/// `StaffLoginResponseModel`.
class StaffLoginResponse {
  const StaffLoginResponse({required this.tokens, required this.profile});

  factory StaffLoginResponse.fromJson(Map<String, dynamic> json) => StaffLoginResponse(
        tokens: MobileTokens.fromJson(json),
        profile: StaffProfile.fromJson(json['profile'] as Map<String, dynamic>),
      );

  final MobileTokens tokens;
  final StaffProfile profile;
}

/// `CandidateLoginResponseModel`.
class CandidateLoginResponse {
  const CandidateLoginResponse({
    required this.tokens,
    required this.tenantSlug,
    required this.tenantName,
    required this.email,
  });

  factory CandidateLoginResponse.fromJson(Map<String, dynamic> json) => CandidateLoginResponse(
        tokens: MobileTokens.fromJson(json),
        tenantSlug: json['tenantSlug'] as String,
        tenantName: json['tenantName'] as String,
        email: json['email'] as String,
      );

  final MobileTokens tokens;
  final String tenantSlug;
  final String tenantName;
  final String email;
}

/// `AgencyModel`: an agency a candidate can sign in to.
class Agency {
  const Agency({required this.name, required this.slug, this.logoUrl});

  factory Agency.fromJson(Map<String, dynamic> json) => Agency(
        name: json['name'] as String,
        slug: json['slug'] as String,
        logoUrl: json['logoUrl'] as String?,
      );

  final String name;
  final String slug;
  final String? logoUrl;
}

/// One sample candidate of `GET auth/candidate/demo-accounts` (demo login only).
class DemoAccount {
  const DemoAccount({required this.key, required this.displayName, this.headline});

  factory DemoAccount.fromJson(Map<String, dynamic> json) => DemoAccount(
        key: json['key'] as String,
        displayName: json['displayName'] as String,
        headline: json['headline'] as String?,
      );

  final String key;
  final String displayName;
  final String? headline;
}

/// `MobileDeviceInfoModel` (`device` of the login and verify bodies).
class DeviceInfo {
  const DeviceInfo({
    required this.deviceId,
    required this.platform,
    required this.appVersion,
    this.deviceName,
  });

  final String deviceId;

  /// `Ios` or `Android` (`MobilePlatformConstants`).
  final String platform;
  final String appVersion;
  final String? deviceName;

  Map<String, dynamic> toJson() => {
        'deviceId': deviceId,
        'platform': platform,
        'appVersion': appVersion,
        if (deviceName != null) 'deviceName': deviceName,
      };
}
