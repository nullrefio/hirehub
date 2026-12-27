import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/models/app_config.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/core/models/notification_models.dart';
import 'package:hirehub_mobile/core/version/version_gate.dart';

import 'helpers/fakes.dart';

void main() {
  test('StaffLoginResponse parses tokens and profile', () {
    final r = StaffLoginResponse.fromJson(staffLoginJson());
    expect(r.tokens.refreshToken, 'acme.staff-refresh');
    expect(r.tokens.accessTokenExpiresAtUtc.isUtc, isTrue);
    expect(r.profile.fullName, 'Rita Recruiter');
    expect(r.profile.can('ViewCandidates'), isTrue);
    expect(r.profile.can('ManageUsers'), isFalse);
  });

  test('StaffProfile tolerates a missing permission list', () {
    final json = profileJson()..remove('permissions');
    expect(StaffProfile.fromJson(json).permissions, isEmpty);
  });

  test('CandidateLoginResponse and Agency parse', () {
    final c = CandidateLoginResponse.fromJson(candidateLoginJson());
    expect(c.tenantSlug, 'acme');
    expect(c.email, 'nora@example.com');
    final a = Agency.fromJson({'name': 'Acme', 'slug': 'acme'});
    expect(a.logoUrl, isNull);
  });

  test('DeviceInfo serialises like MobileDeviceInfoModel', () {
    const d = DeviceInfo(deviceId: 'd', platform: 'Ios', appVersion: '1.2.3');
    expect(d.toJson(), {'deviceId': 'd', 'platform': 'Ios', 'appVersion': '1.2.3'});
    expect(const DeviceInfo(deviceId: 'd', platform: 'Ios', appVersion: '1', deviceName: 'iPhone').toJson()['deviceName'], 'iPhone');
  });

  test('AppConfig parses features and support email', () {
    final c = AppConfig.fromJson({'minSupportedVersion': '1.2.0', 'features': {'wallet': true, 'x': false}, 'supportEmail': 's@hirehub.cc'});
    expect(c.minSupportedVersion, '1.2.0');
    expect(c.features['wallet'], isTrue);
  });

  test('NotificationInbox parses items with the data block', () {
    final inbox = NotificationInbox.fromJson({
      'items': [
        {
          'id': '33333333-3333-3333-3333-333333333333',
          'type': 'NewApplicant',
          'title': 'New applicant',
          'body': 'ICU RN: 2 new today',
          'data': {'route': '/recruiter/jobs/1', 'tenantSlug': 'acme'},
          'createdAt': '2026-10-01T10:00:00Z',
          'readAt': null,
        }
      ],
      'page': 1,
      'pageSize': 25,
      'hasMore': false,
      'unreadCount': 1,
    });
    final n = inbox.items.single;
    expect(n.type, NotificationType.newApplicant);
    expect(n.isRead, isFalse);
    expect(n.route, '/recruiter/jobs/1');
    expect(inbox.unreadCount, 1);
  });

  test('NotificationPreference round-trips and unknown types do not crash', () {
    final p = NotificationPreference.fromJson({'type': 'InterviewSoon', 'pushEnabled': true, 'emailEnabled': false, 'quietHoursStart': '22:00:00', 'quietHoursEnd': '07:00:00'});
    expect(p.toJson()['type'], 'InterviewSoon');
    expect(p.quietHoursStart, '22:00:00');
    expect(NotificationType.parse('Something'), NotificationType.unknown);
  });

  test('MobileSessionInfo parses', () {
    final s = MobileSessionInfo.fromJson({
      'id': '44444444-4444-4444-4444-444444444444',
      'deviceId': 'd',
      'platform': 'Android',
      'appVersion': '1.0.0',
      'createdAt': '2026-10-01T10:00:00Z',
      'lastUsedAt': '2026-10-01T10:00:00Z',
      'expiresAt': '2026-12-30T10:00:00Z',
      'isCurrent': true,
    });
    expect(s.isCurrent, isTrue);
    expect(s.deviceName, isNull);
  });

  test('compareVersions orders dotted versions and ignores build suffixes', () {
    expect(compareVersions('1.0.0', '1.0.0'), 0);
    expect(compareVersions('1.0.0', '1.0.1'), lessThan(0));
    expect(compareVersions('1.10.0', '1.9.9'), greaterThan(0));
    expect(compareVersions('2.0', '1.99.99'), greaterThan(0));
    expect(compareVersions('1.2.0+7', '1.2.0'), 0);
    expect(compareVersions('1.2', '1.2.0'), 0);
  });
}
