import 'package:flutter/material.dart';
import 'package:hirehub_mobile/core/badge/badge_scanner.dart';
import 'package:http/http.dart' as http;

import 'candidate_fakes.dart';
import 'fakes.dart';
import 'recruiter_fakes.dart';

/// A scanner stand-in: draws a placeholder where the camera would be, and a test calls [emit] to "scan" a QR or sets [issue] so the
/// camera reports that it cannot be used.
class FakeBadgeScanner extends BadgeScanner {
  FakeBadgeScanner({this.issue});

  /// What the camera reports as soon as it is built (permission refused, no camera); null for a working camera.
  ScannerIssue? issue;

  ValueChanged<String>? _onCode;
  int builds = 0;

  void emit(String raw) => _onCode!(raw);

  @override
  Widget build(BuildContext context, {required ValueChanged<String> onCode, required ValueChanged<ScannerIssue> onIssue}) {
    builds++;
    _onCode = onCode;
    final reported = issue;
    if (reported != null) WidgetsBinding.instance.addPostFrameCallback((_) => onIssue(reported));
    return const SizedBox.expand(key: Key('fake-scanner'));
  }
}

Map<String, dynamic> listItemJson(String id, String name, String email) => {'id': id, 'fullName': name, 'email': email, 'tags': [], 'applications': []};

/// The recruiter endpoints a badge scan touches: the scan, the candidate search, the card and the capture confirm.
class BadgeServer {
  /// What `recruiter/candidates/scan` answers (status, body); the default is a candidate the recruiter can see.
  int scanStatus = 200;
  Map<String, dynamic> scanBody = {'candidateId': 'c1', 'fullName': 'Alice Nurse', 'email': 'alice@example.com'};
  final List<Map<String, dynamic>> scans = [];

  /// The candidates the search finds (by email), and the searches asked.
  List<Map<String, dynamic>> searchable = [listItemJson('c1', 'Alice Nurse', 'alice@example.com')];
  final List<String> searches = [];

  int confirmStatus = 200;
  Map<String, dynamic> confirmProblem = {};
  final List<Map<String, dynamic>> confirms = [];
  final RequestLog log = RequestLog();

  Future<http.Response?> call(http.Request r) async {
    final p = r.url.path;
    if (p.endsWith('recruiter/candidates/scan')) {
      log.requests.add(r);
      scans.add(bodyOf(r));
      return json(scanStatus == 200 ? scanBody : {'title': 'Problem', 'status': scanStatus, 'detail': 'Nope'}, scanStatus);
    }
    if (p.endsWith('recruiter/candidates/capture/confirm')) {
      log.requests.add(r);
      final body = bodyOf(r);
      confirms.add(body);
      if (confirmStatus != 200) return json({'title': 'Problem', 'status': confirmStatus, ...confirmProblem}, confirmStatus);
      return json({'candidateId': 'new1', 'fullName': '${body['firstName']} ${body['lastName']}', 'candidateCreated': true, 'applicationId': null, 'alreadyApplied': false});
    }
    if (p.endsWith('recruiter/candidates') && r.method == 'GET') {
      final q = r.url.queryParameters['q'] ?? '';
      if (q.isNotEmpty) searches.add(q);
      final items = [for (final c in searchable) if (q.isEmpty || '${c['email']}'.toLowerCase().contains(q.toLowerCase())) c];
      return json({'items': items, 'page': 1, 'pageSize': 25, 'hasMore': false});
    }
    if (p.endsWith('recruiter/jobs')) return json({'items': [jobJson()]});
    if (p.endsWith('/timeline')) return json({'items': [], 'page': 1, 'pageSize': 25, 'hasMore': false});
    if (RegExp(r'recruiter/candidates/[^/]+$').hasMatch(p)) return json(candidateCardJson());
    return null;
  }
}

/// The candidate server plus `candidate/qr`.
class QrServer {
  final CandidateServer candidate = CandidateServer();
  int status = 200;
  String code = 'K7M2QX3TB4NC';
  DateTime expiresAt = DateTime.utc(2026, 10, 3, 15, 30);
  int requests = 0;

  RequestLog get log => candidate.log;

  Future<http.Response?> call(http.Request r) async {
    if (r.url.path.endsWith('candidate/qr')) {
      log.requests.add(r);
      requests++;
      if (status != 200) return json(problem('Down', status), status);
      return json({'code': code, 'expiresAt': expiresAt.toIso8601String()});
    }
    return candidate.call(r);
  }
}
