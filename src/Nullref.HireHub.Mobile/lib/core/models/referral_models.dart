// Hand-written models of the referral part of the MobileApi contract (openapi-v1.json):
// `POST|GET candidate/referrals` and the recruiter card's `referrals`.
library;

DateTime _date(Object? v) => DateTime.parse(v as String);

/// `ReferralStatusConstants`, in the server's spelling.
enum ReferralStatus {
  created('Created', 'Link created'),
  opened('Opened', 'Opened'),
  applied('Applied', 'Applied'),
  hired('Hired', 'Hired'),
  expired('Expired', 'Expired'),
  unknown('', 'Unknown');

  const ReferralStatus(this.wire, this.label);

  final String wire;

  /// What the chip says.
  final String label;

  static ReferralStatus parse(Object? value) => ReferralStatus.values.firstWhere((s) => s.wire == value, orElse: () => ReferralStatus.unknown);

  /// A sentence for the screen reader and the detail line.
  String get explanation => switch (this) {
        created => 'Nobody has opened the link yet.',
        opened => 'Someone opened the link.',
        applied => 'Someone applied through your link.',
        hired => 'The person you referred was hired. Thank you.',
        expired => 'The link was not used and has expired.',
        unknown => '',
      };
}

/// `CandidateReferralModel`: one of my referral links and where it stands.
class Referral {
  const Referral({
    required this.id,
    required this.code,
    required this.status,
    required this.createdAt,
    required this.statusChangedAt,
    this.url,
    this.jobId,
    this.jobTitle,
    this.referredEmail,
  });

  factory Referral.fromJson(Map<String, dynamic> j) => Referral(
        id: j['id'] as String,
        code: j['code'] as String,
        url: j['url'] as String?,
        jobId: j['jobId'] as String?,
        jobTitle: j['jobTitle'] as String?,
        referredEmail: j['referredEmail'] as String?,
        status: ReferralStatus.parse(j['status']),
        createdAt: _date(j['createdAt']),
        statusChangedAt: _date(j['statusChangedAt']),
      );

  final String id;
  final String code;

  /// The link to share; null when the server has no public site address.
  final String? url;
  final String? jobId;
  final String? jobTitle;

  /// Who the referrer said the link was for (a hint), if they did.
  final String? referredEmail;
  final ReferralStatus status;
  final DateTime createdAt;
  final DateTime statusChangedAt;

  /// "ICU RN" or "Any job at the agency".
  String get forLabel => jobTitle ?? 'Any job at the agency';

  /// "For colleague@example.com" or "For anyone with the link".
  String get whoLabel => referredEmail == null ? 'For anyone with the link' : 'For $referredEmail';

  bool get canShare => url != null && status != ReferralStatus.expired;
}

/// `RecruiterReferralModel` on the candidate card: who referred an application and how far it got.
class RecruiterReferral {
  const RecruiterReferral({required this.ticketId, required this.jobTitle, required this.referrerName, required this.status});

  factory RecruiterReferral.fromJson(Map<String, dynamic> j) => RecruiterReferral(
        ticketId: j['ticketId'] as String,
        jobTitle: j['jobTitle'] as String? ?? '',
        referrerName: j['referrerName'] as String? ?? 'A candidate',
        status: ReferralStatus.parse(j['status']),
      );

  final String ticketId;
  final String jobTitle;
  final String referrerName;
  final ReferralStatus status;
}
