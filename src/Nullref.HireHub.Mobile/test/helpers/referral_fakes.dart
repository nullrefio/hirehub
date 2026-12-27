import 'package:http/http.dart' as http;

import 'candidate_fakes.dart';
import 'fakes.dart';
import 'job_match_fakes.dart';

Map<String, dynamic> referralJson(
  String id, {
  String status = 'Created',
  String? jobId = 'j1',
  String? jobTitle = 'ICU RN, nights',
  String? email,
  String? url,
  String code = 'K7M2QX9TB4NC',
}) =>
    {
      'id': id,
      'code': code,
      'url': url ?? 'https://acme.example.com/careers/acme/jobs/$jobId?ref=$code',
      'jobId': jobId,
      'jobTitle': jobTitle,
      'referredEmail': email,
      'status': status,
      'createdAt': '2026-09-28T09:00:00Z',
      'statusChangedAt': '2026-09-29T09:00:00Z',
    };

/// The candidate and job-match servers plus `candidate/referrals`, in memory.
class ReferralServer {
  ReferralServer({List<Map<String, dynamic>>? referrals}) : referrals = referrals ?? [] {
    final job = Map<String, dynamic>.from(matches.candidate.detail['job'] as Map<String, dynamic>)..['jobId'] = 'j1';
    matches.candidate.detail = {...matches.candidate.detail, 'job': job};
  }

  final JobMatchServer matches = JobMatchServer();
  List<Map<String, dynamic>> referrals;
  int listStatus = 200;

  /// What the next create answers with (status, code, detail); null for success.
  (int, String?, String)? createFailure;
  final List<Map<String, dynamic>> created = [];

  RequestLog get log => matches.log;

  Future<http.Response?> call(http.Request r) async {
    if (r.url.path.endsWith('candidate/referrals')) {
      log.requests.add(r);
      if (r.method == 'GET') return listStatus == 200 ? json({'items': referrals}) : json(problem('Down', listStatus), listStatus);
      final failure = createFailure;
      if (failure != null) {
        return json({'title': 'Problem', 'status': failure.$1, 'detail': failure.$3, if (failure.$2 != null) 'code': failure.$2}, failure.$1);
      }
      final body = bodyJson(r);
      final jobId = body['jobId'] as String?;
      final made = referralJson('r${referrals.length + 1}',
          jobId: jobId, jobTitle: jobId == null ? null : 'ICU RN, nights', email: body['referredEmail'] as String?, url: jobId == null ? 'https://acme.example.com/careers/acme?ref=NEWCODE1234' : null);
      created.add(body);
      referrals = [made, ...referrals];
      return json(made, 201);
    }
    return matches.call(r);
  }
}
