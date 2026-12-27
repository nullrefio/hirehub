/// A failed API call. [status] is 0 when the server could not be reached. [code] is the stable
/// snake_case identifier a coded problem carries (`resume_required`, `duplicate_candidate`), and
/// [extra] the other members of the problem body (`existingCandidateId`).
class ApiException implements Exception {
  const ApiException(this.status, this.message, {this.code, this.extra = const {}});

  final int status;
  final String message;
  final String? code;
  final Map<String, dynamic> extra;

  bool get isNetwork => status == 0;
  bool get isUnauthorized => status == 401;
  bool get isRateLimited => status == 429;

  @override
  String toString() => 'ApiException($status): $message';
}
