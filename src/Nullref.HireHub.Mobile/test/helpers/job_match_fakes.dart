import 'package:http/http.dart' as http;

import 'candidate_fakes.dart';
import 'fakes.dart';

Map<String, dynamic> matchJson(
  String id,
  String title, {
  String? facility = 'Mercy Hospital',
  String? location = 'Dallas, TX',
  List<String> reasons = const ['Your specialty: ICU', 'Fits your dates'],
  int score = 80,
  bool interested = false,
  String? applicationId,
  double? min = 62,
  double? max = 68,
  String? period = 'Hourly',
  String? summary = 'Thirteen-week travel contract in a 28-bed ICU.',
}) =>
    {
      'jobId': id,
      'title': title,
      'facility': facility,
      'location': location,
      'specialty': 'ICU',
      'shift': 'Nights, 12 h',
      'employmentType': 'Travel',
      'summary': summary,
      'startDate': '2026-11-02T00:00:00Z',
      'durationWeeks': 13,
      'compensationMin': min,
      'compensationMax': max,
      'compensationCurrency': 'USD',
      'compensationPeriod': period,
      'postedAt': '2026-09-28T09:00:00Z',
      'matchReasons': reasons,
      'score': score,
      'alreadyInterested': interested,
      'applicationId': applicationId,
    };

Map<String, dynamic> matchPageJson(List<Map<String, dynamic>> items, {int page = 1, bool hasMore = false, bool hasAvailability = true}) =>
    {'items': items, 'page': page, 'pageSize': 25, 'hasMore': hasMore, 'hasAvailability': hasAvailability};

/// The candidate server plus `candidate/job-matches` and `candidate/jobs/{id}/interest`, in memory.
class JobMatchServer {
  JobMatchServer({List<Map<String, dynamic>>? matches, this.hasAvailability = true})
      : matches = matches ??
            [
              matchJson('j1', 'ICU RN, nights'),
              matchJson('j2', 'Telemetry RN', reasons: const ['Preferred state: TX'], score: 60, min: 55, max: 55),
              matchJson('j3', 'ER Nurse', reasons: const [], score: 40, min: null, max: null, period: null),
            ];

  final CandidateServer candidate = CandidateServer();
  List<Map<String, dynamic>> matches;
  bool hasAvailability;
  int matchesStatus = 200;

  /// What the next "I'm interested" answers with (status, code, detail); null for success.
  (int, String?, String)? interestFailure;
  bool interestAlready = false;
  Map<int, List<Map<String, dynamic>>> morePages = {};
  int _n = 0;

  RequestLog get log => candidate.log;

  Future<http.Response?> call(http.Request r) async {
    final p = r.url.path;
    if (p.endsWith('candidate/job-matches')) {
      log.requests.add(r);
      if (matchesStatus != 200) return json(problem('Down', matchesStatus), matchesStatus);
      final page = int.parse(r.url.queryParameters['page'] ?? '1');
      if (page > 1) return json(matchPageJson(morePages[page] ?? [], page: page, hasMore: morePages.containsKey(page + 1)));
      return json(matchPageJson(hasAvailability ? matches : [], hasMore: morePages.containsKey(2), hasAvailability: hasAvailability));
    }
    final m = RegExp(r'candidate/jobs/([^/]+)/interest$').firstMatch(p);
    if (m != null) {
      log.requests.add(r);
      final failure = interestFailure;
      if (failure != null) {
        return json({'title': 'Problem', 'status': failure.$1, 'detail': failure.$3, if (failure.$2 != null) 'code': failure.$2}, failure.$1);
      }
      final id = m.group(1)!;
      matches = [for (final x in matches) x['jobId'] == id ? {...x, 'alreadyInterested': true, 'applicationId': 'app-$id'} : x];
      _n++;
      return json({'jobId': id, 'applicationId': 'app-$id', 'alreadyInterested': interestAlready});
    }
    return candidate.call(r);
  }

  int get interestCalls => _n;
}
