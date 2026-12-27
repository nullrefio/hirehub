// Hand-written models of the job-match part of the MobileApi contract (openapi-v1.json):
// `GET candidate/job-matches` and `POST candidate/jobs/{jobId}/interest`.
library;

import '../../core/models/availability_models.dart';

DateTime? _date(Object? v) => v == null ? null : DateTime.parse(v as String);

/// One open job of the agency that fits the candidate's availability and preferences (`JobMatchModel`).
class JobMatch {
  const JobMatch({
    required this.jobId,
    required this.title,
    required this.matchReasons,
    required this.score,
    required this.alreadyInterested,
    this.facility,
    this.location,
    this.specialty,
    this.shift,
    this.employmentType,
    this.summary,
    this.startDate,
    this.durationWeeks,
    this.compensationMin,
    this.compensationMax,
    this.compensationCurrency,
    this.compensationPeriod,
    this.postedAt,
    this.applicationId,
  });

  factory JobMatch.fromJson(Map<String, dynamic> j) => JobMatch(
        jobId: j['jobId'] as String,
        title: j['title'] as String,
        facility: j['facility'] as String?,
        location: j['location'] as String?,
        specialty: j['specialty'] as String?,
        shift: j['shift'] as String?,
        employmentType: j['employmentType'] as String?,
        summary: j['summary'] as String?,
        startDate: _date(j['startDate']),
        durationWeeks: (j['durationWeeks'] as num?)?.toInt(),
        compensationMin: (j['compensationMin'] as num?)?.toDouble(),
        compensationMax: (j['compensationMax'] as num?)?.toDouble(),
        compensationCurrency: j['compensationCurrency'] as String?,
        compensationPeriod: RatePeriod.parse(j['compensationPeriod']),
        postedAt: _date(j['postedAt']),
        matchReasons: [for (final r in (j['matchReasons'] as List<dynamic>? ?? const [])) r as String],
        score: (j['score'] as num?)?.toInt() ?? 0,
        alreadyInterested: j['alreadyInterested'] as bool? ?? false,
        applicationId: j['applicationId'] as String?,
      );

  final String jobId;
  final String title;
  final String? facility;
  final String? location;
  final String? specialty;
  final String? shift;
  final String? employmentType;
  final String? summary;
  final DateTime? startDate;
  final int? durationWeeks;
  final double? compensationMin;
  final double? compensationMax;
  final String? compensationCurrency;
  final RatePeriod? compensationPeriod;
  final DateTime? postedAt;

  /// Why the job is on the list, in plain words ("Your specialty: ICU").
  final List<String> matchReasons;
  final int score;
  final bool alreadyInterested;
  final String? applicationId;

  /// "Mercy Hospital  ·  Dallas, TX".
  String get whereLine => [facility, location].whereType<String>().where((s) => s.trim().isNotEmpty).join('  ·  ');

  /// "$55-$65/hr", "$60/hr", "From $60/hr", or null when no pay is shown.
  String? get payLabel {
    final lo = compensationMin;
    final hi = compensationMax;
    if (lo == null && hi == null) return null;
    final unit = compensationPeriod?.short ?? '';
    final symbol = (compensationCurrency == null || compensationCurrency == 'USD') ? r'$' : '${compensationCurrency!} ';
    String money(double v) => v == v.roundToDouble() ? '$symbol${_group(v.round())}' : '$symbol${v.toStringAsFixed(2)}';
    if (lo != null && hi != null && lo != hi) return '${money(lo)}-${money(hi)}$unit';
    if (lo != null && hi == null) return 'From ${money(lo)}$unit';
    if (lo == null && hi != null) return 'Up to ${money(hi)}$unit';
    return '${money((lo ?? hi)!)}$unit';
  }

  /// "13 weeks".
  String? get durationLabel => durationWeeks == null ? null : (durationWeeks == 1 ? '1 week' : '$durationWeeks weeks');

  static String _group(int n) {
    final s = n.toString();
    final out = StringBuffer();
    for (var i = 0; i < s.length; i++) {
      if (i > 0 && (s.length - i) % 3 == 0) out.write(',');
      out.write(s[i]);
    }
    return out.toString();
  }

  JobMatch asInterested(String applicationId) => JobMatch(
        jobId: jobId,
        title: title,
        facility: facility,
        location: location,
        specialty: specialty,
        shift: shift,
        employmentType: employmentType,
        summary: summary,
        startDate: startDate,
        durationWeeks: durationWeeks,
        compensationMin: compensationMin,
        compensationMax: compensationMax,
        compensationCurrency: compensationCurrency,
        compensationPeriod: compensationPeriod,
        postedAt: postedAt,
        matchReasons: matchReasons,
        score: score,
        alreadyInterested: true,
        applicationId: applicationId,
      );
}

/// A page of matches, best first (`JobMatchPageModel`). [hasAvailability] is false for a candidate
/// who never filled in their availability: the list is then empty.
class JobMatchPage {
  const JobMatchPage({required this.items, required this.page, required this.pageSize, required this.hasMore, required this.hasAvailability});

  factory JobMatchPage.fromJson(Map<String, dynamic> j) => JobMatchPage(
        items: [for (final i in (j['items'] as List<dynamic>? ?? const [])) JobMatch.fromJson(i as Map<String, dynamic>)],
        page: (j['page'] as num?)?.toInt() ?? 1,
        pageSize: (j['pageSize'] as num?)?.toInt() ?? 25,
        hasMore: j['hasMore'] as bool? ?? false,
        hasAvailability: j['hasAvailability'] as bool? ?? false,
      );

  final List<JobMatch> items;
  final int page;
  final int pageSize;
  final bool hasMore;
  final bool hasAvailability;
}

/// The answer of "I'm interested" (`JobInterestResultModel`).
class JobInterestResult {
  const JobInterestResult({required this.jobId, required this.applicationId, required this.alreadyInterested});

  factory JobInterestResult.fromJson(Map<String, dynamic> j) => JobInterestResult(
        jobId: j['jobId'] as String,
        applicationId: j['applicationId'] as String,
        alreadyInterested: j['alreadyInterested'] as bool? ?? false,
      );

  final String jobId;
  final String applicationId;

  /// True when the candidate already had a live application (nothing new was created).
  final bool alreadyInterested;
}
