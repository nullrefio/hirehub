import 'package:http/http.dart' as http;

import 'candidate_fakes.dart';
import 'credential_fakes.dart';
import 'fakes.dart';

Map<String, dynamic> availabilityJson({
  bool exists = true,
  bool stale = false,
  List<Map<String, String>>? windows,
  List<String> states = const ['TX', 'CA'],
  String? shift = 'Night',
  int? minWeeks = 13,
  int? maxWeeks = 26,
  double? minRate = 60,
  String? ratePeriod = 'Hourly',
  List<String> specialties = const ['ICU'],
  String? travel = 'Both',
  String? notes = 'Flexible on start date.',
  String? confirmedAt = '2026-09-20T10:00:00Z',
  int? days = 12,
}) =>
    {
      'exists': exists,
      'windows': exists ? (windows ?? [{'from': '2026-11-02', 'to': '2027-02-01'}]) : [],
      'preferredStates': exists ? states : [],
      'shift': exists ? shift : null,
      'minWeeks': exists ? minWeeks : null,
      'maxWeeks': exists ? maxWeeks : null,
      'minRate': exists ? minRate : null,
      'ratePeriod': exists ? ratePeriod : null,
      'specialties': exists ? specialties : [],
      'travelPreference': exists ? travel : null,
      'notes': exists ? notes : null,
      'confirmedAt': exists ? confirmedAt : null,
      'daysSinceConfirmed': exists ? days : null,
      'isStale': stale,
    };

Map<String, dynamic> promptJson({bool has = true, bool stale = true, String? confirmedAt = '2026-08-20T10:00:00Z'}) =>
    {'hasAvailability': has, 'isStale': stale, 'confirmedAt': has ? confirmedAt : null};

Map<String, dynamic> checklistItemJson(
  String typeId,
  String name, {
  bool required = true,
  String state = 'Missing',
  bool done = false,
  String? credentialId,
  String? reason,
}) =>
    {
      'credentialTypeId': typeId,
      'typeName': name,
      'category': 'License',
      'isRequired': required,
      'state': state,
      'isDone': done,
      'credentialId': credentialId,
      'expiresOn': null,
      'daysUntilExpiry': null,
      'rejectionReason': reason,
    };

/// 1 of 2 required done, one rejected, one nice to have.
Map<String, dynamic> checklistJson({List<Map<String, dynamic>>? items, int required = 3, int done = 1, int verified = 1}) => {
      'items': items ??
          [
            checklistItemJson('t-lic', 'State licence (RN, LPN)', state: 'Verified', done: true, credentialId: 'c1'),
            checklistItemJson('t-bls', 'BLS', state: 'Rejected', reason: 'The photo is blurry', credentialId: 'c2'),
            checklistItemJson('t-flu', 'Influenza vaccination'),
            checklistItemJson('t-mmr', 'MMR immunisation', required: false),
          ],
      'requiredCount': required,
      'doneCount': done,
      'verifiedCount': verified,
    };

/// The credential wallet server plus `candidate/availability`, in memory.
class AvailabilityServer {
  AvailabilityServer({Map<String, dynamic>? availability, bool homeStale = true}) : availability = availability ?? availabilityJson(exists: false) {
    wallet.candidate.home = {...homeJson(), 'availability': promptJson(has: this.availability['exists'] == true, stale: homeStale)};
    wallet.candidate.detail = {...detailJson(), 'credentialChecklist': checklistJson()};
  }

  final CredentialServer wallet = CredentialServer(
    credentials: [
      credentialJson('c1', typeId: 't-lic', typeName: 'State licence (RN, LPN)', category: 'License', status: 'Verified', number: 'RN 1', state: 'TX', expiresOn: '2027-08-31', days: 334),
    ],
  );
  Map<String, dynamic> availability;
  int saveStatus = 200;
  String saveDetail = 'Weeks are out of range.';
  int confirmStatus = 200;

  RequestLog get log => wallet.log;

  Future<http.Response?> call(http.Request r) async {
    final p = r.url.path;
    if (p.endsWith('candidate/availability/confirm')) {
      log.requests.add(r);
      if (confirmStatus != 200) return json(problem('Not found', confirmStatus), confirmStatus);
      availability = {...availability, 'isStale': false, 'confirmedAt': '2026-10-02T10:00:00Z', 'daysSinceConfirmed': 0};
      wallet.candidate.home = {...wallet.candidate.home, 'availability': promptJson(stale: false, confirmedAt: '2026-10-02T10:00:00Z')};
      return json(availability);
    }
    if (p.endsWith('candidate/availability')) {
      log.requests.add(r);
      if (r.method == 'GET') return json(availability);
      if (saveStatus != 200) return json(problem(saveDetail, saveStatus), saveStatus);
      final b = bodyJson(r);
      availability = {
        ...b,
        'exists': true,
        'confirmedAt': '2026-10-02T10:00:00Z',
        'daysSinceConfirmed': 0,
        'isStale': false,
      };
      wallet.candidate.home = {...wallet.candidate.home, 'availability': promptJson(stale: false, confirmedAt: '2026-10-02T10:00:00Z')};
      return json(availability);
    }
    return wallet.call(r);
  }
}
