// Hand-written models of the availability and credential-checklist parts of the MobileApi contract
// (openapi-v1.json): `candidate/availability`, the Home prompt, the application checklist and the
// recruiter card. Shared by both sides, so they live in core/. Unknown enum values fall back to the
// safest member.
library;

DateTime? _date(Object? v) => v == null ? null : DateTime.parse(v as String);

List<T> _list<T>(Object? v, T Function(Map<String, dynamic>) map) =>
    [for (final i in (v as List<dynamic>? ?? const [])) map(i as Map<String, dynamic>)];

/// `yyyy-MM-dd`, the wire form of a date without a time.
String wireDate(DateTime d) =>
    '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// A date range the candidate can start in (`AvailabilityWindowModel`): both ends are inclusive days.
class AvailabilityWindow {
  const AvailabilityWindow({required this.from, required this.to});

  factory AvailabilityWindow.fromJson(Map<String, dynamic> j) => AvailabilityWindow(from: _date(j['from'])!, to: _date(j['to'])!);

  final DateTime from;
  final DateTime to;

  Map<String, dynamic> toJson() => {'from': wireDate(from), 'to': wireDate(to)};

  @override
  bool operator ==(Object other) => other is AvailabilityWindow && other.from == from && other.to == to;

  @override
  int get hashCode => Object.hash(from, to);
}

/// `CandidateShiftPreferenceConstants`.
enum ShiftPreference {
  day('Day', 'Days'),
  night('Night', 'Nights'),
  rotating('Rotating', 'Rotating');

  const ShiftPreference(this.wire, this.label);
  final String wire;
  final String label;

  static ShiftPreference? parse(Object? v) => values.where((s) => s.wire == v).firstOrNull;
}

/// `CandidateTravelPreferenceConstants`.
enum TravelPreference {
  local('Local', 'Local only'),
  travel('Travel', 'Travel'),
  both('Both', 'Local or travel');

  const TravelPreference(this.wire, this.label);
  final String wire;
  final String label;

  static TravelPreference? parse(Object? v) => values.where((s) => s.wire == v).firstOrNull;
}

/// `CompensationPeriodConstants`, as far as a pay floor needs it.
enum RatePeriod {
  hourly('Hourly', 'per hour', '/hr'),
  daily('Daily', 'per day', '/day'),
  weekly('Weekly', 'per week', '/wk'),
  annual('Annual', 'per year', '/yr');

  const RatePeriod(this.wire, this.label, this.short);
  final String wire;
  final String label;
  final String short;

  static RatePeriod? parse(Object? v) => values.where((s) => s.wire == v).firstOrNull;
}

/// `CandidateAvailabilityModel` (and the body of `PUT candidate/availability`): when and where the
/// candidate can work, and when they last said it is still right. [exists] is false until they
/// filled it in once.
class CandidateAvailability {
  const CandidateAvailability({
    this.exists = false,
    this.windows = const [],
    this.preferredStates = const [],
    this.shift,
    this.minWeeks,
    this.maxWeeks,
    this.minRate,
    this.ratePeriod,
    this.specialties = const [],
    this.travelPreference,
    this.notes,
    this.confirmedAt,
    this.daysSinceConfirmed,
    this.isStale = false,
  });

  factory CandidateAvailability.fromJson(Map<String, dynamic> j) => CandidateAvailability(
        exists: j['exists'] as bool? ?? false,
        windows: _list(j['windows'], AvailabilityWindow.fromJson),
        preferredStates: [for (final s in (j['preferredStates'] as List<dynamic>? ?? const [])) s as String],
        shift: ShiftPreference.parse(j['shift']),
        minWeeks: j['minWeeks'] as int?,
        maxWeeks: j['maxWeeks'] as int?,
        minRate: (j['minRate'] as num?)?.toDouble(),
        ratePeriod: RatePeriod.parse(j['ratePeriod']),
        specialties: [for (final s in (j['specialties'] as List<dynamic>? ?? const [])) s as String],
        travelPreference: TravelPreference.parse(j['travelPreference']),
        notes: j['notes'] as String?,
        confirmedAt: _date(j['confirmedAt']),
        daysSinceConfirmed: j['daysSinceConfirmed'] as int?,
        isStale: j['isStale'] as bool? ?? false,
      );

  final bool exists;
  final List<AvailabilityWindow> windows;
  final List<String> preferredStates;
  final ShiftPreference? shift;
  final int? minWeeks;
  final int? maxWeeks;
  final double? minRate;
  final RatePeriod? ratePeriod;
  final List<String> specialties;
  final TravelPreference? travelPreference;
  final String? notes;
  final DateTime? confirmedAt;
  final int? daysSinceConfirmed;
  final bool isStale;

  /// `SaveCandidateAvailabilityModel`: the server normalises it (merges windows, trims, upper-cases states).
  Map<String, dynamic> toSaveJson() => {
        'windows': [for (final w in windows) w.toJson()],
        'preferredStates': preferredStates,
        'shift': shift?.wire,
        'minWeeks': minWeeks,
        'maxWeeks': maxWeeks,
        'minRate': minRate,
        'ratePeriod': minRate == null ? null : ratePeriod?.wire,
        'specialties': specialties,
        'travelPreference': travelPreference?.wire,
        'notes': (notes ?? '').trim().isEmpty ? null : notes!.trim(),
      };

  /// "13-26 weeks", "At least 8 weeks", "Up to 13 weeks"; null when no bound was given.
  String? get weeksLabel {
    final lo = minWeeks;
    final hi = maxWeeks;
    if (lo != null && hi != null) return lo == hi ? '$lo weeks' : '$lo-$hi weeks';
    if (lo != null) return 'At least $lo weeks';
    if (hi != null) return 'Up to $hi weeks';
    return null;
  }

  /// "$60/hr"; null when no pay floor was given.
  String? get rateLabel {
    final r = minRate;
    if (r == null) return null;
    final number = r == r.roundToDouble() ? r.toStringAsFixed(0) : r.toStringAsFixed(2);
    return '\$$number${ratePeriod?.short ?? ''}';
  }

  /// The recruiter card's one-line summary, e.g. "Nights · TX, CA · 13-26 weeks · $60/hr · ICU".
  /// Empty when the candidate gave nothing but dates.
  String get summary => [
        ?shift?.label,
        if (preferredStates.isNotEmpty) preferredStates.join(', '),
        ?weeksLabel,
        ?rateLabel,
        if (specialties.isNotEmpty) specialties.join(', '),
        ?travelPreference?.label,
      ].join('  ·  ');
}

/// `CandidateAvailabilityPromptModel` on `GET candidate/home`: drives the "Is this still right?" card.
class AvailabilityPrompt {
  const AvailabilityPrompt({required this.hasAvailability, required this.isStale, this.confirmedAt});

  factory AvailabilityPrompt.fromJson(Map<String, dynamic> j) => AvailabilityPrompt(
        hasAvailability: j['hasAvailability'] as bool? ?? false,
        isStale: j['isStale'] as bool? ?? false,
        confirmedAt: _date(j['confirmedAt']),
      );

  final bool hasAvailability;
  final bool isStale;
  final DateTime? confirmedAt;
}

/// `CredentialChecklistStateConstants`.
enum ChecklistState {
  missing('Missing'),
  submitted('Submitted'),
  verified('Verified'),
  rejected('Rejected'),
  expired('Expired');

  const ChecklistState(this.wire);
  final String wire;

  static ChecklistState parse(Object? v) => values.firstWhere((s) => s.wire == v, orElse: () => missing);
}

/// `CredentialChecklistItemModel`: one credential type a job asks for and where the candidate stands.
class ChecklistItem {
  const ChecklistItem({
    required this.credentialTypeId,
    required this.typeName,
    required this.isRequired,
    required this.state,
    required this.isDone,
    this.credentialId,
    this.expiresOn,
    this.daysUntilExpiry,
    this.rejectionReason,
  });

  factory ChecklistItem.fromJson(Map<String, dynamic> j) => ChecklistItem(
        credentialTypeId: j['credentialTypeId'] as String,
        typeName: j['typeName'] as String,
        isRequired: j['isRequired'] as bool? ?? true,
        state: ChecklistState.parse(j['state']),
        isDone: j['isDone'] as bool? ?? false,
        credentialId: j['credentialId'] as String?,
        expiresOn: _date(j['expiresOn']),
        daysUntilExpiry: j['daysUntilExpiry'] as int?,
        rejectionReason: j['rejectionReason'] as String?,
      );

  final String credentialTypeId;
  final String typeName;
  final bool isRequired;
  final ChecklistState state;

  /// Counted towards "N of M done": the best document of this type is Submitted or Verified and not expired.
  final bool isDone;
  final String? credentialId;
  final DateTime? expiresOn;
  final int? daysUntilExpiry;
  final String? rejectionReason;
}

/// `CredentialChecklistModel`: [requiredCount] counts only the required items, and [doneCount] those of
/// them that are done (Submitted or Verified, not expired). Nice-to-have items are listed, not counted.
class CredentialChecklist {
  const CredentialChecklist({required this.items, required this.requiredCount, required this.doneCount, required this.verifiedCount});

  factory CredentialChecklist.fromJson(Map<String, dynamic> j) => CredentialChecklist(
        items: _list(j['items'], ChecklistItem.fromJson),
        requiredCount: j['requiredCount'] as int? ?? 0,
        doneCount: j['doneCount'] as int? ?? 0,
        verifiedCount: j['verifiedCount'] as int? ?? 0,
      );

  final List<ChecklistItem> items;
  final int requiredCount;
  final int doneCount;
  final int verifiedCount;

  bool get isEmpty => items.isEmpty;
  bool get isComplete => requiredCount > 0 && doneCount >= requiredCount;
}

/// `RecruiterApplicationChecklistModel`: the checklist of one open application on the recruiter card.
class ApplicationChecklist {
  const ApplicationChecklist({required this.ticketId, required this.jobId, required this.jobTitle, required this.checklist});

  factory ApplicationChecklist.fromJson(Map<String, dynamic> j) => ApplicationChecklist(
        ticketId: j['ticketId'] as String,
        jobId: j['jobId'] as String,
        jobTitle: j['jobTitle'] as String,
        checklist: CredentialChecklist.fromJson(j['checklist'] as Map<String, dynamic>),
      );

  final String ticketId;
  final String jobId;
  final String jobTitle;
  final CredentialChecklist checklist;
}
