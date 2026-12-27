// Hand-written models of the credential wallet endpoints of the MobileApi (`candidate/credential-types`,
// `candidate/credentials`, openapi-v1.json). Unknown enum values fall back to the safest member.

DateTime? _date(Object? v) => v == null ? null : DateTime.parse(v as String);

/// `CredentialCategoryConstants`.
enum CredentialCategory {
  license('License', 'Licences'),
  certification('Certification', 'Certifications'),
  health('Health', 'Health records'),
  identity('Identity', 'Identity'),
  other('Other', 'Other');

  const CredentialCategory(this.wire, this.title);
  final String wire;

  /// The heading of the group in the type picker.
  final String title;

  static CredentialCategory parse(Object? v) => values.firstWhere((c) => c.wire == v, orElse: () => other);
}

/// `CandidateCredentialStatusConstants`: where the agency's review stands.
enum CredentialStatus {
  submitted('Submitted'),
  verified('Verified'),
  rejected('Rejected');

  const CredentialStatus(this.wire);
  final String wire;

  static CredentialStatus parse(Object? v) => values.firstWhere((s) => s.wire == v, orElse: () => submitted);
}

/// `CredentialExpiryStateConstants`: derived by the server from the expiry date (Expiring is 30 days or less).
enum CredentialExpiryState {
  noExpiry('NoExpiry'),
  valid('Valid'),
  expiring('Expiring'),
  expired('Expired');

  const CredentialExpiryState(this.wire);
  final String wire;

  static CredentialExpiryState parse(Object? v) => values.firstWhere((s) => s.wire == v, orElse: () => noExpiry);
}

/// The one label a wallet card shows: a problem (rejected, expired, expiring) outranks "verified"
/// and "submitted".
enum CredentialChipKind { verified, submitted, rejected, expiring, expired }

/// `CredentialTypeModel`: a kind of document the agency accepts and what its details form must ask for.
class CredentialType {
  const CredentialType({
    required this.id,
    required this.name,
    required this.category,
    required this.requiresExpiry,
    required this.requiresNumber,
    required this.requiresIssuingState,
    this.description,
  });

  factory CredentialType.fromJson(Map<String, dynamic> j) => CredentialType(
        id: j['id'] as String,
        name: j['name'] as String,
        description: j['description'] as String?,
        category: CredentialCategory.parse(j['category']),
        requiresExpiry: j['requiresExpiry'] as bool? ?? false,
        requiresNumber: j['requiresNumber'] as bool? ?? false,
        requiresIssuingState: j['requiresIssuingState'] as bool? ?? false,
      );

  final String id;
  final String name;
  final String? description;
  final CredentialCategory category;
  final bool requiresExpiry;
  final bool requiresNumber;
  final bool requiresIssuingState;
}

/// `CandidateCredentialModel`: one document of the candidate's wallet. Dates are calendar dates (no time).
class Credential {
  const Credential({
    required this.id,
    required this.credentialTypeId,
    required this.typeName,
    required this.category,
    required this.status,
    required this.expiryState,
    required this.fileName,
    required this.contentType,
    required this.sizeBytes,
    required this.createdAt,
    required this.updatedAt,
    this.number,
    this.issuingState,
    this.issuedOn,
    this.expiresOn,
    this.daysUntilExpiry,
    this.rejectionReason,
    this.reviewedAt,
  });

  factory Credential.fromJson(Map<String, dynamic> j) => Credential(
        id: j['id'] as String,
        credentialTypeId: j['credentialTypeId'] as String,
        typeName: j['typeName'] as String,
        category: CredentialCategory.parse(j['category']),
        number: j['number'] as String?,
        issuingState: j['issuingState'] as String?,
        issuedOn: _date(j['issuedOn']),
        expiresOn: _date(j['expiresOn']),
        status: CredentialStatus.parse(j['status']),
        expiryState: CredentialExpiryState.parse(j['expiryState']),
        daysUntilExpiry: j['daysUntilExpiry'] as int?,
        rejectionReason: j['rejectionReason'] as String?,
        reviewedAt: _date(j['reviewedAt']),
        fileName: j['fileName'] as String? ?? '',
        contentType: j['contentType'] as String? ?? '',
        sizeBytes: (j['sizeBytes'] as num?)?.toInt() ?? 0,
        createdAt: DateTime.parse(j['createdAt'] as String),
        updatedAt: DateTime.parse(j['updatedAt'] as String),
      );

  final String id;
  final String credentialTypeId;
  final String typeName;
  final CredentialCategory category;
  final String? number;
  final String? issuingState;
  final DateTime? issuedOn;
  final DateTime? expiresOn;
  final CredentialStatus status;
  final CredentialExpiryState expiryState;
  final int? daysUntilExpiry;

  /// Only present while the document is rejected.
  final String? rejectionReason;
  final DateTime? reviewedAt;
  final String fileName;
  final String contentType;
  final int sizeBytes;
  final DateTime createdAt;
  final DateTime updatedAt;

  CredentialChipKind get chip {
    if (status == CredentialStatus.rejected) return CredentialChipKind.rejected;
    if (expiryState == CredentialExpiryState.expired) return CredentialChipKind.expired;
    if (expiryState == CredentialExpiryState.expiring) return CredentialChipKind.expiring;
    return status == CredentialStatus.verified ? CredentialChipKind.verified : CredentialChipKind.submitted;
  }

  bool get isImage => contentType.startsWith('image/');

  /// Shown inside the app (JPEG and PNG); HEIC and PDF are handed to another app.
  bool get canPreview => contentType == 'image/jpeg' || contentType == 'image/png';
  bool get isPdf => contentType == 'application/pdf';

  /// Needs the candidate to do something (a new file, or a renewal).
  bool get needsAttention => chip == CredentialChipKind.rejected || chip == CredentialChipKind.expired || chip == CredentialChipKind.expiring;
}
