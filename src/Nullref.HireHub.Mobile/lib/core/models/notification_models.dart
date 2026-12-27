/// Models of the notification endpoints (inbox, preferences) of the MobileApi contract.
library;

/// `NotificationTypeConstants`, in the server's spelling.
enum NotificationType {
  newApplicant('NewApplicant'),
  candidateMessage('CandidateMessage'),
  approvalNeeded('ApprovalNeeded'),
  scorecardDue('ScorecardDue'),
  stageStalled('StageStalled'),
  interviewSoon('InterviewSoon'),
  candidateActionDone('CandidateActionDone'),
  statusChanged('StatusChanged'),
  interviewInvite('InterviewInvite'),
  interviewReminder('InterviewReminder'),
  offerReceived('OfferReceived'),
  newMessage('NewMessage'),
  documentReviewed('DocumentReviewed'),
  documentExpiring('DocumentExpiring'),
  jobMatches('JobMatches'),
  credentialsExpiring('CredentialsExpiring'),
  availabilityCheck('AvailabilityCheck'),
  referralUpdate('ReferralUpdate'),
  unknown('');

  const NotificationType(this.wire);
  final String wire;

  static NotificationType parse(String? value) =>
      NotificationType.values.firstWhere((t) => t.wire == value, orElse: () => NotificationType.unknown);
}

/// `NotificationModel`.
class NotificationItem {
  const NotificationItem({
    required this.id,
    required this.type,
    required this.title,
    required this.body,
    required this.data,
    required this.createdAt,
    this.readAt,
  });

  factory NotificationItem.fromJson(Map<String, dynamic> json) => NotificationItem(
        id: json['id'] as String,
        type: NotificationType.parse(json['type'] as String?),
        title: json['title'] as String,
        body: json['body'] as String,
        data: {
          for (final e in (json['data'] as Map<String, dynamic>? ?? const {}).entries) e.key: e.value?.toString() ?? '',
        },
        createdAt: DateTime.parse(json['createdAt'] as String),
        readAt: json['readAt'] == null ? null : DateTime.parse(json['readAt'] as String),
      );

  final String id;
  final NotificationType type;
  final String title;
  final String body;

  /// `route`, `tenantSlug`, `type` and entity ids.
  final Map<String, String> data;
  final DateTime createdAt;
  final DateTime? readAt;

  bool get isRead => readAt != null;
  String? get route => data['route'];
}

/// `NotificationInboxModel`.
class NotificationInbox {
  const NotificationInbox({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.hasMore,
    required this.unreadCount,
  });

  factory NotificationInbox.fromJson(Map<String, dynamic> json) => NotificationInbox(
        items: [
          for (final i in (json['items'] as List<dynamic>? ?? const [])) NotificationItem.fromJson(i as Map<String, dynamic>),
        ],
        page: json['page'] as int,
        pageSize: json['pageSize'] as int,
        hasMore: json['hasMore'] as bool,
        unreadCount: json['unreadCount'] as int,
      );

  final List<NotificationItem> items;
  final int page;
  final int pageSize;
  final bool hasMore;
  final int unreadCount;
}

/// `NotificationPreferenceModel`.
class NotificationPreference {
  const NotificationPreference({
    required this.type,
    required this.pushEnabled,
    required this.emailEnabled,
    this.quietHoursStart,
    this.quietHoursEnd,
  });

  factory NotificationPreference.fromJson(Map<String, dynamic> json) => NotificationPreference(
        type: NotificationType.parse(json['type'] as String?),
        pushEnabled: json['pushEnabled'] as bool,
        emailEnabled: json['emailEnabled'] as bool,
        quietHoursStart: json['quietHoursStart'] as String?,
        quietHoursEnd: json['quietHoursEnd'] as String?,
      );

  final NotificationType type;
  final bool pushEnabled;
  final bool emailEnabled;

  /// `HH:mm:ss` wall-clock times, applied by the server in the device time zone.
  final String? quietHoursStart;
  final String? quietHoursEnd;

  Map<String, dynamic> toJson() => {
        'type': type.wire,
        'pushEnabled': pushEnabled,
        'emailEnabled': emailEnabled,
        'quietHoursStart': quietHoursStart,
        'quietHoursEnd': quietHoursEnd,
      };
}

/// `MobileSessionModel` of `GET recruiter/sessions` and `GET candidate/sessions`.
class MobileSessionInfo {
  const MobileSessionInfo({
    required this.id,
    required this.deviceId,
    required this.platform,
    required this.appVersion,
    required this.createdAt,
    required this.lastUsedAt,
    required this.expiresAt,
    required this.isCurrent,
    this.deviceName,
  });

  factory MobileSessionInfo.fromJson(Map<String, dynamic> json) => MobileSessionInfo(
        id: json['id'] as String,
        deviceId: json['deviceId'] as String,
        platform: json['platform'] as String,
        appVersion: json['appVersion'] as String,
        deviceName: json['deviceName'] as String?,
        createdAt: DateTime.parse(json['createdAt'] as String),
        lastUsedAt: DateTime.parse(json['lastUsedAt'] as String),
        expiresAt: DateTime.parse(json['expiresAt'] as String),
        isCurrent: json['isCurrent'] as bool,
      );

  final String id;
  final String deviceId;
  final String platform;
  final String appVersion;
  final String? deviceName;
  final DateTime createdAt;
  final DateTime lastUsedAt;
  final DateTime expiresAt;
  final bool isCurrent;
}
