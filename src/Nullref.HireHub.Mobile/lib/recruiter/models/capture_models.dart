// Hand-written models of the event CV capture part of the MobileApi contract (openapi-v1.json):
// `POST recruiter/candidates/capture` (draft) and `.../capture/confirm`.
library;

/// An existing candidate with the same email as the draft (`CaptureDuplicateModel`).
class CaptureDuplicate {
  const CaptureDuplicate({required this.candidateId, required this.fullName});

  factory CaptureDuplicate.fromJson(Map<String, dynamic> j) => CaptureDuplicate(candidateId: j['candidateId'] as String, fullName: j['fullName'] as String);

  final String candidateId;
  final String fullName;
}

/// What the parser read from the scanned CV (`CaptureDraftModel`).
class CaptureDraft {
  const CaptureDraft({
    required this.captureKey,
    required this.fileName,
    required this.parsed,
    this.firstName,
    this.lastName,
    this.email,
    this.phone,
    this.specialty,
    this.yearsExperience,
    this.duplicate,
  });

  factory CaptureDraft.fromJson(Map<String, dynamic> j) => CaptureDraft(
        captureKey: j['captureKey'] as String,
        fileName: j['fileName'] as String? ?? '',
        parsed: j['parsed'] as bool? ?? false,
        firstName: j['firstName'] as String?,
        lastName: j['lastName'] as String?,
        email: j['email'] as String?,
        phone: j['phone'] as String?,
        specialty: j['specialty'] as String?,
        yearsExperience: (j['yearsExperience'] as num?)?.toInt(),
        duplicate: j['duplicate'] == null ? null : CaptureDuplicate.fromJson(j['duplicate'] as Map<String, dynamic>),
      );

  final String captureKey;
  final String fileName;

  /// False when the engine found nothing: the review form is then empty.
  final bool parsed;
  final String? firstName;
  final String? lastName;
  final String? email;
  final String? phone;
  final String? specialty;
  final int? yearsExperience;
  final CaptureDuplicate? duplicate;
}

/// The reviewed details sent to `capture/confirm` (`CaptureConfirmModel`).
class CaptureConfirm {
  const CaptureConfirm({
    required this.firstName,
    required this.lastName,
    this.captureKey,
    this.fileName,
    this.email,
    this.phone,
    this.specialty,
    this.note,
    this.jobId,
    this.existingCandidateId,
  });

  final String firstName;
  final String lastName;
  final String? captureKey;
  final String? fileName;
  final String? email;
  final String? phone;
  final String? specialty;
  final String? note;
  final String? jobId;
  final String? existingCandidateId;

  CaptureConfirm useExisting(String candidateId) => CaptureConfirm(
        firstName: firstName,
        lastName: lastName,
        captureKey: captureKey,
        fileName: fileName,
        email: email,
        phone: phone,
        specialty: specialty,
        note: note,
        jobId: jobId,
        existingCandidateId: candidateId,
      );

  static String? _blank(String? v) => v == null || v.trim().isEmpty ? null : v.trim();

  Map<String, dynamic> toJson() => {
        'captureKey': captureKey,
        'fileName': fileName,
        'firstName': firstName.trim(),
        'lastName': lastName.trim(),
        'email': _blank(email),
        'phone': _blank(phone),
        'specialty': _blank(specialty),
        'note': _blank(note),
        'jobId': jobId,
        'existingCandidateId': existingCandidateId,
      };
}

/// The outcome of `capture/confirm` (`CaptureResultModel`).
class CaptureResult {
  const CaptureResult({required this.candidateId, required this.fullName, required this.candidateCreated, required this.alreadyApplied, this.applicationId});

  factory CaptureResult.fromJson(Map<String, dynamic> j) => CaptureResult(
        candidateId: j['candidateId'] as String,
        fullName: j['fullName'] as String,
        candidateCreated: j['candidateCreated'] as bool? ?? true,
        applicationId: j['applicationId'] as String?,
        alreadyApplied: j['alreadyApplied'] as bool? ?? false,
      );

  final String candidateId;
  final String fullName;
  final bool candidateCreated;
  final String? applicationId;
  final bool alreadyApplied;
}

/// The answer of `POST recruiter/candidates/scan` (`BadgeScanResultModel`): who a scanned HireHub QR stands for. [candidateId] is set when
/// the person is a candidate the recruiter can see (open the card); otherwise only [email] is known.
class BadgeScanResult {
  const BadgeScanResult({required this.email, this.candidateId, this.fullName});

  factory BadgeScanResult.fromJson(Map<String, dynamic> j) => BadgeScanResult(
        candidateId: j['candidateId'] as String?,
        fullName: j['fullName'] as String?,
        email: j['email'] as String? ?? '',
      );

  final String? candidateId;
  final String? fullName;
  final String email;
}

/// What the Capture CV review form starts with when it comes from a badge instead of a document: no file, only the details read from a QR.
class BadgePrefill {
  const BadgePrefill({this.firstName, this.lastName, this.email, this.phone});

  final String? firstName;
  final String? lastName;
  final String? email;
  final String? phone;
}
