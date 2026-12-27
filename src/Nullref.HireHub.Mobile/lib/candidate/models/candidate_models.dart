// Hand-written models of the MobileApi `candidate/*` endpoints (openapi-v1.json). Optional
// server fields are nullable; unknown enum values fall back to the safest member.

import '../../core/models/availability_models.dart';

DateTime? _date(Object? v) => v == null ? null : DateTime.parse(v as String);

List<T> _list<T>(Object? v, T Function(Map<String, dynamic>) map) =>
    [for (final i in (v as List<dynamic>? ?? const [])) map(i as Map<String, dynamic>)];

/// Where an application stands (the kind of its current stage).
enum CandidateStageKind {
  active,
  hired,
  rejected,
  withdrawn,
  onHold;

  static CandidateStageKind parse(Object? v) => switch (v) {
        'Hired' => hired,
        'Rejected' => rejected,
        'Withdrawn' => withdrawn,
        'OnHold' => onHold,
        _ => active,
      };

  bool get isClosed => this == hired || this == rejected || this == withdrawn;
}

/// What the candidate has to do next.
enum PendingActionKind {
  scheduleInterview,
  respondToOffer;

  static PendingActionKind? parse(Object? v) => switch (v) {
        'ScheduleInterview' => scheduleInterview,
        'RespondToOffer' => respondToOffer,
        _ => null,
      };
}

/// A pending action on one application: [referenceId] is the slot offer or offer id.
class PendingAction {
  const PendingAction({required this.kind, required this.referenceId, this.expiresAt});

  factory PendingAction.fromJson(Map<String, dynamic> j) => PendingAction(
        kind: PendingActionKind.parse(j['kind']) ?? PendingActionKind.scheduleInterview,
        referenceId: j['referenceId'] as String,
        expiresAt: _date(j['expiresAt']),
      );

  final PendingActionKind kind;
  final String referenceId;
  final DateTime? expiresAt;
}

/// A "Needs your attention" card on Home.
class AttentionItem {
  const AttentionItem({required this.kind, required this.referenceId, required this.ticketId, required this.jobTitle, this.expiresAt});

  factory AttentionItem.fromJson(Map<String, dynamic> j) => AttentionItem(
        kind: PendingActionKind.parse(j['kind']) ?? PendingActionKind.scheduleInterview,
        referenceId: j['referenceId'] as String,
        ticketId: j['ticketId'] as String,
        jobTitle: j['jobTitle'] as String? ?? '',
        expiresAt: _date(j['expiresAt']),
      );

  final PendingActionKind kind;
  final String referenceId;
  final String ticketId;
  final String jobTitle;
  final DateTime? expiresAt;
}

/// One application as listed: the stage is the candidate-facing name.
class CandidateApplication {
  const CandidateApplication({
    required this.id,
    required this.jobTitle,
    required this.stageLabel,
    required this.stageKind,
    required this.appliedAt,
    required this.lastUpdatedAt,
    this.facility,
    this.facilityId,
    this.clientId,
    this.location,
    this.contactName,
    this.contactEmail,
    this.outcomeReasonName,
    this.pendingActions = const [],
  });

  factory CandidateApplication.fromJson(Map<String, dynamic> j) => CandidateApplication(
        id: j['id'] as String,
        jobTitle: j['jobTitle'] as String? ?? '',
        facility: j['facility'] as String?,
        facilityId: j['facilityId'] as String?,
        clientId: j['clientId'] as String?,
        location: j['location'] as String?,
        stageLabel: j['stageLabel'] as String? ?? '',
        stageKind: CandidateStageKind.parse(j['stageKind']),
        appliedAt: DateTime.parse(j['appliedAt'] as String),
        lastUpdatedAt: DateTime.parse(j['lastUpdatedAt'] as String),
        contactName: j['contactName'] as String?,
        contactEmail: j['contactEmail'] as String?,
        outcomeReasonName: j['outcomeReasonName'] as String?,
        pendingActions: _list(j['pendingActions'], PendingAction.fromJson),
      );

  /// The ticket id: what messages and notifications call the application.
  final String id;
  final String jobTitle;
  final String? facility;

  /// Chunk 57b: the facility and client behind the `facility` name (null for a job placed before clients existed).
  final String? facilityId;
  final String? clientId;
  final String? location;
  final String stageLabel;
  final CandidateStageKind stageKind;
  final DateTime appliedAt;
  final DateTime lastUpdatedAt;
  final String? contactName;
  final String? contactEmail;
  final String? outcomeReasonName;
  final List<PendingAction> pendingActions;

  /// "Mercy Hospital  ·  Dallas, TX".
  String get place => [facility, location].where((s) => s != null && s.trim().isNotEmpty).join('  ·  ');
}

class TimelineEntry {
  const TimelineEntry({required this.label, required this.kind, required this.occurredAt});

  factory TimelineEntry.fromJson(Map<String, dynamic> j) => TimelineEntry(
        label: j['label'] as String? ?? '',
        kind: CandidateStageKind.parse(j['kind']),
        occurredAt: DateTime.parse(j['occurredAt'] as String),
      );

  final String label;
  final CandidateStageKind kind;
  final DateTime occurredAt;
}

class UpcomingInterview {
  const UpcomingInterview({required this.start, required this.end, this.location});

  factory UpcomingInterview.fromJson(Map<String, dynamic> j) => UpcomingInterview(
        start: DateTime.parse(j['scheduledStart'] as String),
        end: DateTime.parse(j['scheduledEnd'] as String),
        location: j['location'] as String?,
      );

  final DateTime start;
  final DateTime end;
  final String? location;
}

class JobDetails {
  const JobDetails({
    required this.title,
    this.jobId,
    this.facility,
    this.facilityId,
    this.clientId,
    this.location,
    this.specialty,
    this.employmentType,
    this.shift,
    this.startDate,
    this.durationWeeks,
    this.summary,
    this.description,
  });

  factory JobDetails.fromJson(Map<String, dynamic> j) => JobDetails(
        jobId: j['jobId'] as String?,
        title: j['title'] as String? ?? '',
        facility: j['facility'] as String?,
        facilityId: j['facilityId'] as String?,
        clientId: j['clientId'] as String?,
        location: j['location'] as String?,
        specialty: j['specialty'] as String?,
        employmentType: j['employmentType'] as String?,
        shift: j['shift'] as String?,
        startDate: _date(j['startDate']),
        durationWeeks: j['durationWeeks'] as int?,
        summary: j['summary'] as String?,
        description: j['description'] as String?,
      );

  /// The id in the public career-site address (used to make a referral link to the job).
  final String? jobId;
  final String title;
  final String? facility;
  final String? facilityId;
  final String? clientId;
  final String? location;
  final String? specialty;
  final String? employmentType;
  final String? shift;
  final DateTime? startDate;
  final int? durationWeeks;
  final String? summary;
  final String? description;
}

/// `GET candidate/applications/{id}`.
class ApplicationDetail {
  const ApplicationDetail({
    required this.application,
    required this.job,
    required this.timeline,
    required this.upcomingInterviews,
    this.credentialChecklist,
  });

  factory ApplicationDetail.fromJson(Map<String, dynamic> j) {
    final app = j['application'] as Map<String, dynamic>;
    return ApplicationDetail(
      application: CandidateApplication.fromJson(app),
      job: JobDetails.fromJson(j['job'] as Map<String, dynamic>? ?? {'title': app['jobTitle']}),
      timeline: _list(j['timeline'], TimelineEntry.fromJson),
      upcomingInterviews: _list(j['upcomingInterviews'], UpcomingInterview.fromJson),
      credentialChecklist: j['credentialChecklist'] == null ? null : CredentialChecklist.fromJson(j['credentialChecklist'] as Map<String, dynamic>),
    );
  }

  final CandidateApplication application;
  final JobDetails job;
  final List<TimelineEntry> timeline;
  final List<UpcomingInterview> upcomingInterviews;

  /// The credentials this job asks for with "N of M done"; null or empty when it asks for none.
  final CredentialChecklist? credentialChecklist;
}

/// `GET candidate/home`.
class CandidateHome {
  const CandidateHome({
    required this.firstName,
    required this.companyName,
    required this.tenantSlug,
    required this.needsAttention,
    required this.activeApplications,
    this.companyLogoUrl,
    this.availability,
  });

  factory CandidateHome.fromJson(Map<String, dynamic> j) => CandidateHome(
        firstName: j['firstName'] as String? ?? '',
        companyName: j['companyName'] as String? ?? '',
        companyLogoUrl: j['companyLogoUrl'] as String?,
        tenantSlug: j['tenantSlug'] as String? ?? '',
        needsAttention: _list(j['needsAttention'], AttentionItem.fromJson),
        activeApplications: _list(j['activeApplications'], CandidateApplication.fromJson),
        availability: j['availability'] == null ? null : AvailabilityPrompt.fromJson(j['availability'] as Map<String, dynamic>),
      );

  final String firstName;
  final String companyName;
  final String? companyLogoUrl;
  final String tenantSlug;
  final List<AttentionItem> needsAttention;
  final List<CandidateApplication> activeApplications;

  /// Whether to show the "Is this still right?" card.
  final AvailabilityPrompt? availability;
}

// ---- Interview slot offer -------------------------------------------------------------------

enum SlotOfferStatus {
  open,
  fulfilled,
  cancelled;

  static SlotOfferStatus parse(Object? v) => switch (v) {
        'Fulfilled' => fulfilled,
        'Cancelled' => cancelled,
        _ => open,
      };
}

class SlotOption {
  const SlotOption({required this.id, required this.start, required this.end, required this.wasSelected});

  factory SlotOption.fromJson(Map<String, dynamic> j) => SlotOption(
        id: j['id'] as String,
        start: DateTime.parse(j['start'] as String),
        end: DateTime.parse(j['end'] as String),
        wasSelected: j['wasSelected'] as bool? ?? false,
      );

  final String id;
  final DateTime start;
  final DateTime end;
  final bool wasSelected;
}

class SlotOffer {
  const SlotOffer({
    required this.id,
    required this.ticketId,
    required this.jobTitle,
    required this.companyName,
    required this.status,
    required this.isExpired,
    required this.expiresAt,
    required this.options,
  });

  factory SlotOffer.fromJson(Map<String, dynamic> j) => SlotOffer(
        id: j['id'] as String,
        ticketId: j['ticketId'] as String,
        jobTitle: j['jobTitle'] as String? ?? '',
        companyName: j['companyName'] as String? ?? '',
        status: SlotOfferStatus.parse(j['status']),
        isExpired: j['isExpired'] as bool? ?? false,
        expiresAt: DateTime.parse(j['expiresAt'] as String),
        options: _list(j['options'], SlotOption.fromJson),
      );

  final String id;
  final String ticketId;
  final String jobTitle;
  final String companyName;
  final SlotOfferStatus status;
  final bool isExpired;
  final DateTime expiresAt;
  final List<SlotOption> options;

  /// Still waiting for a choice.
  bool get isOpen => status == SlotOfferStatus.open && !isExpired;

  SlotOption? get selected => options.where((o) => o.wasSelected).firstOrNull;
}

/// `POST .../select`: the interview as booked.
class InterviewConfirmation {
  const InterviewConfirmation({required this.start, required this.end, this.location});

  factory InterviewConfirmation.fromJson(Map<String, dynamic> j) => InterviewConfirmation(
        start: DateTime.parse(j['scheduledStart'] as String),
        end: DateTime.parse(j['scheduledEnd'] as String),
        location: j['location'] as String?,
      );

  final DateTime start;
  final DateTime end;
  final String? location;
}

// ---- Offer ----------------------------------------------------------------------------------

enum CandidateOfferStatus {
  extended,
  accepted,
  declined,
  other;

  static CandidateOfferStatus parse(Object? v) => switch (v) {
        'Extended' => extended,
        'Accepted' => accepted,
        'Declined' => declined,
        _ => other,
      };
}

class DeclineReason {
  const DeclineReason({required this.id, required this.name});

  factory DeclineReason.fromJson(Map<String, dynamic> j) => DeclineReason(id: j['id'] as String, name: j['name'] as String? ?? '');

  final String id;
  final String name;
}

class CandidateOffer {
  const CandidateOffer({
    required this.id,
    required this.ticketId,
    required this.jobTitle,
    required this.companyName,
    required this.status,
    required this.subject,
    required this.body,
    required this.compensationAmount,
    required this.compensationCurrency,
    required this.startDate,
    required this.declineReasons,
    this.extendedAt,
    this.signedByName,
    this.signedAt,
    this.declinedAt,
  });

  factory CandidateOffer.fromJson(Map<String, dynamic> j) => CandidateOffer(
        id: j['id'] as String,
        ticketId: j['ticketId'] as String,
        jobTitle: j['jobTitle'] as String? ?? '',
        companyName: j['companyName'] as String? ?? '',
        status: CandidateOfferStatus.parse(j['status']),
        subject: j['renderedSubject'] as String? ?? '',
        body: j['renderedBody'] as String? ?? '',
        compensationAmount: (j['compensationAmount'] as num?)?.toDouble() ?? 0,
        compensationCurrency: j['compensationCurrency'] as String? ?? 'USD',
        startDate: DateTime.parse(j['startDate'] as String),
        extendedAt: _date(j['extendedAt']),
        signedByName: j['signedByName'] as String?,
        signedAt: _date(j['signedAt']),
        declinedAt: _date(j['declinedAt']),
        declineReasons: _list(j['declineReasons'], DeclineReason.fromJson),
      );

  final String id;
  final String ticketId;
  final String jobTitle;
  final String companyName;
  final CandidateOfferStatus status;
  final String subject;
  final String body;
  final double compensationAmount;
  final String compensationCurrency;
  final DateTime startDate;
  final DateTime? extendedAt;
  final String? signedByName;
  final DateTime? signedAt;
  final DateTime? declinedAt;
  final List<DeclineReason> declineReasons;

  bool get isOpen => status == CandidateOfferStatus.extended;
}

// ---- Profile --------------------------------------------------------------------------------

class CandidateProfile {
  const CandidateProfile({
    required this.firstName,
    required this.lastName,
    required this.email,
    required this.companyName,
    required this.tenantSlug,
    this.phone,
    this.companyLogoUrl,
  });

  factory CandidateProfile.fromJson(Map<String, dynamic> j) => CandidateProfile(
        firstName: j['firstName'] as String? ?? '',
        lastName: j['lastName'] as String? ?? '',
        email: j['email'] as String? ?? '',
        phone: j['phone'] as String?,
        companyName: j['companyName'] as String? ?? '',
        companyLogoUrl: j['companyLogoUrl'] as String?,
        tenantSlug: j['tenantSlug'] as String? ?? '',
      );

  final String firstName;
  final String lastName;
  final String email;
  final String? phone;
  final String companyName;
  final String? companyLogoUrl;
  final String tenantSlug;

  String get fullName => '$firstName $lastName'.trim();
}

enum DeletionStatus {
  pending,
  completed,
  declined;

  static DeletionStatus parse(Object? v) => switch (v) {
        'Completed' => completed,
        'Declined' => declined,
        _ => pending,
      };
}

class DataDeletionRequest {
  const DataDeletionRequest({required this.id, required this.status, required this.requestedAt, this.processedAt});

  factory DataDeletionRequest.fromJson(Map<String, dynamic> j) => DataDeletionRequest(
        id: j['id'] as String,
        status: DeletionStatus.parse(j['status']),
        requestedAt: DateTime.parse(j['requestedAt'] as String),
        processedAt: _date(j['processedAt']),
      );

  final String id;
  final DeletionStatus status;
  final DateTime requestedAt;
  final DateTime? processedAt;
}

// ---- Messages -------------------------------------------------------------------------------

class ConversationSummary {
  const ConversationSummary({
    required this.conversationId,
    required this.subject,
    required this.lastMessageAt,
    required this.unreadCount,
    required this.otherNames,
    this.ticketId,
    this.jobTitle,
    this.lastMessagePreview,
  });

  factory ConversationSummary.fromJson(Map<String, dynamic> j) => ConversationSummary(
        conversationId: j['conversationId'] as String,
        ticketId: j['ticketId'] as String?,
        jobTitle: j['jobTitle'] as String?,
        subject: j['subject'] as String? ?? '',
        lastMessageAt: DateTime.parse(j['lastMessageTimestamp'] as String),
        lastMessagePreview: j['lastMessagePreview'] as String?,
        unreadCount: j['unreadCount'] as int? ?? 0,
        otherNames: _others(j['participants']),
      );

  final String conversationId;
  final String? ticketId;
  final String? jobTitle;
  final String subject;
  final DateTime lastMessageAt;
  final String? lastMessagePreview;
  final int unreadCount;

  /// The staff the candidate is talking to.
  final String otherNames;

  /// What the list shows as the headline: the job, else the subject.
  String get title => (jobTitle != null && jobTitle!.isNotEmpty) ? jobTitle! : subject;
}

String _others(Object? participants) {
  final names = [
    for (final p in (participants as List<dynamic>? ?? const []))
      if ((p as Map<String, dynamic>)['isSelf'] != true) (p['displayName'] as String? ?? ''),
  ].where((n) => n.isNotEmpty).toList();
  return names.isEmpty ? 'Your recruiter' : names.join(', ');
}

class ChatMessage {
  const ChatMessage({
    required this.messageId,
    required this.senderName,
    required this.body,
    required this.sentAt,
    required this.isMine,
    this.pending = false,
    this.failed = false,
  });

  factory ChatMessage.fromJson(Map<String, dynamic> j) => ChatMessage(
        messageId: j['messageId'] as String,
        senderName: j['senderDisplayName'] as String? ?? '',
        body: j['body'] as String? ?? '',
        sentAt: DateTime.parse(j['sentTimestamp'] as String),
        isMine: j['isMine'] as bool? ?? false,
      );

  final String messageId;
  final String senderName;
  final String body;
  final DateTime sentAt;
  final bool isMine;

  /// A reply on its way (shown at once, not yet confirmed by the server).
  final bool pending;

  /// A reply the server refused: stays in the thread with Retry and Discard.
  final bool failed;

  ChatMessage copyWith({bool? pending, bool? failed}) => ChatMessage(
        messageId: messageId,
        senderName: senderName,
        body: body,
        sentAt: sentAt,
        isMine: isMine,
        pending: pending ?? this.pending,
        failed: failed ?? this.failed,
      );
}

class ConversationThread {
  const ConversationThread({required this.summary, required this.messages});

  factory ConversationThread.fromJson(Map<String, dynamic> j) => ConversationThread(
        summary: ConversationSummary.fromJson({...j, 'unreadCount': 0}),
        messages: _list(j['messages'], ChatMessage.fromJson),
      );

  final ConversationSummary summary;
  final List<ChatMessage> messages;
}

/// `CandidateQrModel`: the opaque code behind "My QR". The QR itself encodes `badgeLinkFor(code)`; nothing about the person is in it.
class CandidateQr {
  const CandidateQr({required this.code, required this.expiresAt});

  factory CandidateQr.fromJson(Map<String, dynamic> j) => CandidateQr(code: j['code'] as String, expiresAt: DateTime.parse(j['expiresAt'] as String));

  final String code;
  final DateTime expiresAt;

  /// The code in groups of four to read out or type: `K7M2-QX3T-B4NC`.
  String get grouped => [for (var i = 0; i < code.length; i += 4) code.substring(i, i + 4 > code.length ? code.length : i + 4)].join('-');
}
