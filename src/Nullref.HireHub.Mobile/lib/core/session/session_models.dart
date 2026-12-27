import '../models/auth_models.dart';

/// The staff (recruiter) session of this device. Only [refreshToken] is persisted.
class StaffSession {
  StaffSession({required this.refreshToken, this.accessToken, this.accessTokenExpiresAt, this.profile});

  String refreshToken;
  String? accessToken;
  DateTime? accessTokenExpiresAt;
  StaffProfile? profile;
}

/// The candidate session of this device (one agency per device in v1).
class CandidateSession {
  CandidateSession({
    required this.refreshToken,
    required this.tenantSlug,
    required this.tenantName,
    required this.email,
    this.accessToken,
    this.accessTokenExpiresAt,
  });

  String refreshToken;
  final String tenantSlug;
  final String tenantName;
  final String email;
  String? accessToken;
  DateTime? accessTokenExpiresAt;
}
