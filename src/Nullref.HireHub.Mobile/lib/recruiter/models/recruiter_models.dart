/// Hand-written models of the recruiter endpoints of the MobileApi contract (`openapi-v1.json`).
library;

import '../../core/models/availability_models.dart';
import '../../core/models/referral_models.dart';

DateTime _date(Object? v) => DateTime.parse(v as String);
DateTime? _dateOrNull(Object? v) => v == null ? null : DateTime.parse(v as String);
List<T> _list<T>(Object? v, T Function(Map<String, dynamic>) map) =>
    [for (final i in (v as List<dynamic>? ?? const [])) map(i as Map<String, dynamic>)];

/// `StageKindConstants`.
enum StageKind {
  active('Active'),
  hired('Hired'),
  rejected('Rejected'),
  withdrawn('Withdrawn'),
  onHold('OnHold');

  const StageKind(this.wire);
  final String wire;

  static StageKind parse(Object? value) => StageKind.values.firstWhere((k) => k.wire == value, orElse: () => StageKind.active);
}

/// `CandidateNoteKindConstants`.
enum NoteKind {
  note('Note'),
  call('Call'),
  text('Text'),
  email('Email'),
  voiceNote('VoiceNote');

  const NoteKind(this.wire);
  final String wire;

  static NoteKind parse(Object? value) => NoteKind.values.firstWhere((k) => k.wire == value, orElse: () => NoteKind.note);
}

/// `CandidateContactOutcomeConstants`.
enum ContactOutcome {
  connected('Connected', 'Connected'),
  voicemail('Voicemail', 'Voicemail'),
  noAnswer('NoAnswer', 'No answer'),
  texted('Texted', 'Texted');

  const ContactOutcome(this.wire, this.label);
  final String wire;
  final String label;

  static ContactOutcome? parse(Object? value) {
    for (final o in ContactOutcome.values) {
      if (o.wire == value) return o;
    }
    return null;
  }
}

/// `{items, page, pageSize, hasMore}`: the shape of every paged recruiter list.
class Paged<T> {
  const Paged({required this.items, required this.page, required this.pageSize, required this.hasMore});

  factory Paged.fromJson(Map<String, dynamic> json, T Function(Map<String, dynamic>) map) => Paged(
        items: _list(json['items'], map),
        page: json['page'] as int,
        pageSize: json['pageSize'] as int,
        hasMore: json['hasMore'] as bool,
      );

  final List<T> items;
  final int page;
  final int pageSize;
  final bool hasMore;
}

/// `RecruiterRejectReasonModel`: an outcome reason offered when rejecting.
class RejectReason {
  const RejectReason({required this.id, required this.name});

  factory RejectReason.fromJson(Map<String, dynamic> json) => RejectReason(id: json['id'] as String, name: json['name'] as String);

  final String id;
  final String name;
}

/// `RecruiterTicketCardModel`: one application of a candidate to a job, as a board card.
class TicketCard {
  const TicketCard({
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobId,
    required this.jobTitle,
    required this.stageId,
    required this.stageName,
    required this.stageKind,
    required this.stageEnteredAt,
    required this.daysInStage,
    required this.isStalled,
    required this.appliedAt,
    this.targetDays,
    this.blockedReason,
    this.assignedToUserId,
    this.source,
  });

  factory TicketCard.fromJson(Map<String, dynamic> json) => TicketCard(
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        stageId: json['stageId'] as String,
        stageName: json['stageName'] as String,
        stageKind: StageKind.parse(json['stageKind']),
        stageEnteredAt: _date(json['stageEnteredAt']),
        daysInStage: json['daysInStage'] as int,
        targetDays: json['targetDays'] as int?,
        isStalled: json['isStalled'] as bool,
        blockedReason: json['blockedReason'] as String?,
        assignedToUserId: json['assignedToUserId'] as String?,
        source: json['source'] as String?,
        appliedAt: _date(json['appliedAt']),
      );

  final String ticketId;
  final String candidateId;
  final String candidateName;
  final String jobId;
  final String jobTitle;
  final String stageId;
  final String stageName;
  final StageKind stageKind;
  final DateTime stageEnteredAt;
  final int daysInStage;
  final int? targetDays;
  final bool isStalled;

  /// Why the ticket cannot be moved right now (a rule, a missing opening, ...); null when it can.
  final String? blockedReason;
  final String? assignedToUserId;
  final String? source;
  final DateTime appliedAt;

  bool get isBlocked => blockedReason != null && blockedReason!.isNotEmpty;

  /// The same card in another stage (what an optimistic move shows until the server answers).
  TicketCard inStage(String id, String name, StageKind kind) => TicketCard(
        ticketId: ticketId,
        candidateId: candidateId,
        candidateName: candidateName,
        jobId: jobId,
        jobTitle: jobTitle,
        stageId: id,
        stageName: name,
        stageKind: kind,
        stageEnteredAt: DateTime.now(),
        daysInStage: 0,
        isStalled: false,
        blockedReason: null,
        assignedToUserId: assignedToUserId,
        source: source,
        appliedAt: appliedAt,
      );
}

/// `RecruiterStageCountModel`.
class StageCount {
  const StageCount({required this.stageId, required this.name, required this.ordinal, required this.kind, required this.count, this.targetDays});

  factory StageCount.fromJson(Map<String, dynamic> json) => StageCount(
        stageId: json['stageId'] as String,
        name: json['name'] as String,
        ordinal: json['ordinal'] as int,
        kind: StageKind.parse(json['kind']),
        targetDays: json['targetDays'] as int?,
        count: json['count'] as int,
      );

  final String stageId;
  final String name;
  final int ordinal;
  final StageKind kind;
  final int? targetDays;
  final int count;

  StageCount withCount(int value) =>
      StageCount(stageId: stageId, name: name, ordinal: ordinal, kind: kind, targetDays: targetDays, count: value < 0 ? 0 : value);
}

/// `RecruiterJobModel`: one row of the Pipeline job list.
class RecruiterJob {
  const RecruiterJob({
    required this.jobId,
    required this.title,
    required this.isConfidential,
    required this.isOwner,
    required this.myRoles,
    required this.activeCount,
    required this.stages,
    this.location,
    this.facility,
    this.facilityId,
    this.clientId,
    this.specialty,
  });

  factory RecruiterJob.fromJson(Map<String, dynamic> json) => RecruiterJob(
        jobId: json['jobId'] as String,
        title: json['title'] as String,
        location: json['location'] as String?,
        facility: json['facility'] as String?,
        facilityId: json['facilityId'] as String?,
        clientId: json['clientId'] as String?,
        specialty: json['specialty'] as String?,
        isConfidential: json['isConfidential'] as bool,
        isOwner: json['isOwner'] as bool,
        myRoles: [for (final r in (json['myRoles'] as List<dynamic>? ?? const [])) r as String],
        activeCount: json['activeCount'] as int,
        stages: _list(json['stages'], StageCount.fromJson),
      );

  final String jobId;
  final String title;
  final String? location;
  final String? facility;
  final String? facilityId;
  final String? clientId;
  final String? specialty;
  final bool isConfidential;
  final bool isOwner;
  final List<String> myRoles;
  final int activeCount;
  final List<StageCount> stages;

  /// "Facility, Location" with whichever parts exist.
  String get place => [facility, location].where((p) => p != null && p.isNotEmpty).join(', ');
}

/// `RecruiterJobBoardModel`: the stages (with counts) and one page of the selected stage's cards.
class JobBoardPage {
  const JobBoardPage({
    required this.jobId,
    required this.jobTitle,
    required this.selectedStageId,
    required this.stages,
    required this.cards,
    required this.page,
    required this.pageSize,
    required this.hasMore,
    required this.rejectReasons,
  });

  factory JobBoardPage.fromJson(Map<String, dynamic> json) => JobBoardPage(
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        selectedStageId: json['selectedStageId'] as String,
        stages: _list(json['stages'], StageCount.fromJson),
        cards: _list(json['cards'], TicketCard.fromJson),
        page: json['page'] as int,
        pageSize: json['pageSize'] as int,
        hasMore: json['hasMore'] as bool,
        rejectReasons: _list(json['rejectReasons'], RejectReason.fromJson),
      );

  final String jobId;
  final String jobTitle;
  final String selectedStageId;
  final List<StageCount> stages;
  final List<TicketCard> cards;
  final int page;
  final int pageSize;
  final bool hasMore;
  final List<RejectReason> rejectReasons;
}

/// `AvailableTransitionModel`: a stage a ticket may move to (or why it may not).
class StageTransition {
  const StageTransition({
    required this.stageId,
    required this.stageName,
    required this.isAvailable,
    this.stageTransitionId,
    this.transitionName,
    this.disabledReasons = const [],
  });

  factory StageTransition.fromJson(Map<String, dynamic> json) => StageTransition(
        stageId: json['stageId'] as String,
        stageName: json['stageName'] as String,
        stageTransitionId: json['stageTransitionId'] as String?,
        transitionName: json['transitionName'] as String?,
        isAvailable: json['isAvailable'] as bool,
        disabledReasons: [for (final r in (json['disabledReasons'] as List<dynamic>? ?? const [])) r as String],
      );

  final String stageId;
  final String stageName;
  final String? stageTransitionId;
  final String? transitionName;
  final bool isAvailable;
  final List<String> disabledReasons;
}

/// `RecruiterNoteModel`: a note, or a logged call, text or email.
class RecruiterNote {
  const RecruiterNote({
    required this.id,
    required this.kind,
    required this.body,
    required this.authorUserId,
    required this.createdAt,
    this.outcome,
    this.durationSeconds,
    this.authorName,
  });

  factory RecruiterNote.fromJson(Map<String, dynamic> json) => RecruiterNote(
        id: json['id'] as String,
        kind: NoteKind.parse(json['kind']),
        body: json['body'] as String,
        outcome: ContactOutcome.parse(json['outcome']),
        durationSeconds: json['durationSeconds'] as int?,
        authorUserId: json['authorUserId'] as String,
        authorName: json['authorName'] as String?,
        createdAt: _date(json['createdAt']),
      );

  final String id;
  final NoteKind kind;
  final String body;
  final ContactOutcome? outcome;
  final int? durationSeconds;
  final String authorUserId;
  final String? authorName;
  final DateTime createdAt;
}

/// `RecruiterResumeInfoModel`.
class ResumeInfo {
  const ResumeInfo({required this.hasResume, this.fileName, this.contentType});

  factory ResumeInfo.fromJson(Map<String, dynamic> json) =>
      ResumeInfo(hasResume: json['hasResume'] as bool, fileName: json['fileName'] as String?, contentType: json['contentType'] as String?);

  final bool hasResume;
  final String? fileName;
  final String? contentType;
}

/// `RecruiterCandidateCardModel`: everything the candidate card shows in one call.
class CandidateCard {
  const CandidateCard({
    required this.id,
    required this.firstName,
    required this.lastName,
    required this.fullName,
    required this.tags,
    required this.createdAt,
    required this.applications,
    required this.resume,
    required this.notes,
    required this.notesTotal,
    required this.rejectReasons,
    this.email,
    this.phone,
    this.source,
    this.specialty,
    this.lastContactAt,
    this.availability = const CandidateAvailability(),
    this.checklists = const [],
    this.referrals = const [],
  });

  factory CandidateCard.fromJson(Map<String, dynamic> json) => CandidateCard(
        id: json['id'] as String,
        firstName: json['firstName'] as String,
        lastName: json['lastName'] as String,
        fullName: json['fullName'] as String,
        email: json['email'] as String?,
        phone: json['phone'] as String?,
        source: json['source'] as String?,
        tags: [for (final t in (json['tags'] as List<dynamic>? ?? const [])) t as String],
        specialty: json['specialty'] as String?,
        createdAt: _date(json['createdAt']),
        applications: _list(json['applications'], TicketCard.fromJson),
        resume: ResumeInfo.fromJson(json['resume'] as Map<String, dynamic>),
        notes: _list(json['notes'], RecruiterNote.fromJson),
        notesTotal: json['notesTotal'] as int,
        lastContactAt: _dateOrNull(json['lastContactAt']),
        rejectReasons: _list(json['rejectReasons'], RejectReason.fromJson),
        availability: json['availability'] == null ? const CandidateAvailability() : CandidateAvailability.fromJson(json['availability'] as Map<String, dynamic>),
        checklists: _list(json['checklists'], ApplicationChecklist.fromJson),
        referrals: _list(json['referrals'], RecruiterReferral.fromJson),
      );

  final String id;
  final String firstName;
  final String lastName;
  final String fullName;
  final String? email;
  final String? phone;
  final String? source;
  final List<String> tags;
  final String? specialty;
  final DateTime createdAt;
  final List<TicketCard> applications;
  final ResumeInfo resume;
  final List<RecruiterNote> notes;
  final int notesTotal;
  final DateTime? lastContactAt;
  final List<RejectReason> rejectReasons;

  /// What the candidate said about when and where they can work (read-only); `exists` is false when they never did.
  final CandidateAvailability availability;

  /// "N of M done" of each open application whose job asks for credentials.
  final List<ApplicationChecklist> checklists;

  /// Who referred each application that came through a candidate's referral link, and how far it got.
  final List<RecruiterReferral> referrals;

  bool get hasPhone => phone != null && phone!.trim().isNotEmpty;
  bool get hasEmail => email != null && email!.trim().isNotEmpty;

  CandidateCard copyWith({List<RecruiterNote>? notes, int? notesTotal, DateTime? lastContactAt}) => CandidateCard(
        id: id,
        firstName: firstName,
        lastName: lastName,
        fullName: fullName,
        email: email,
        phone: phone,
        source: source,
        tags: tags,
        specialty: specialty,
        createdAt: createdAt,
        applications: applications,
        resume: resume,
        notes: notes ?? this.notes,
        notesTotal: notesTotal ?? this.notesTotal,
        lastContactAt: lastContactAt ?? this.lastContactAt,
        rejectReasons: rejectReasons,
        availability: availability,
        checklists: checklists,
        referrals: referrals,
      );
}

/// `RecruiterApplicationSummaryModel`.
class ApplicationSummary {
  const ApplicationSummary({required this.ticketId, required this.jobId, required this.jobTitle, required this.stageName, required this.stageKind});

  factory ApplicationSummary.fromJson(Map<String, dynamic> json) => ApplicationSummary(
        ticketId: json['ticketId'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        stageName: json['stageName'] as String,
        stageKind: StageKind.parse(json['stageKind']),
      );

  final String ticketId;
  final String jobId;
  final String jobTitle;
  final String stageName;
  final StageKind stageKind;
}

/// `RecruiterCandidateListItemModel`: a row of the candidate search.
class CandidateListItem {
  const CandidateListItem({required this.id, required this.fullName, required this.tags, required this.applications, this.email, this.phone, this.source});

  factory CandidateListItem.fromJson(Map<String, dynamic> json) => CandidateListItem(
        id: json['id'] as String,
        fullName: json['fullName'] as String,
        email: json['email'] as String?,
        phone: json['phone'] as String?,
        source: json['source'] as String?,
        tags: [for (final t in (json['tags'] as List<dynamic>? ?? const [])) t as String],
        applications: _list(json['applications'], ApplicationSummary.fromJson),
      );

  final String id;
  final String fullName;
  final String? email;
  final String? phone;
  final String? source;
  final List<String> tags;
  final List<ApplicationSummary> applications;
}

/// `RecruiterTimelineKindConstants`.
enum TimelineKind {
  created('Created'),
  applied('Applied'),
  stageChanged('StageChanged'),
  note('Note'),
  call('Call'),
  text('Text'),
  emailLogged('EmailLogged'),
  voiceNote('VoiceNote'),
  emailSent('EmailSent'),
  messageFromCandidate('MessageFromCandidate'),
  messageToCandidate('MessageToCandidate');

  const TimelineKind(this.wire);
  final String wire;

  static TimelineKind parse(Object? value) => TimelineKind.values.firstWhere((k) => k.wire == value, orElse: () => TimelineKind.note);
}

/// `RecruiterTimelineItemModel`.
class TimelineItem {
  const TimelineItem({
    required this.kind,
    required this.occurredAt,
    required this.title,
    this.detail,
    this.jobId,
    this.jobTitle,
    this.ticketId,
    this.actorUserId,
    this.actorName,
    this.outcome,
    this.durationSeconds,
  });

  factory TimelineItem.fromJson(Map<String, dynamic> json) => TimelineItem(
        kind: TimelineKind.parse(json['kind']),
        occurredAt: _date(json['occurredAt']),
        title: json['title'] as String,
        detail: json['detail'] as String?,
        jobId: json['jobId'] as String?,
        jobTitle: json['jobTitle'] as String?,
        ticketId: json['ticketId'] as String?,
        actorUserId: json['actorUserId'] as String?,
        actorName: json['actorName'] as String?,
        outcome: ContactOutcome.parse(json['outcome']),
        durationSeconds: json['durationSeconds'] as int?,
      );

  final TimelineKind kind;
  final DateTime occurredAt;
  final String title;
  final String? detail;
  final String? jobId;
  final String? jobTitle;
  final String? ticketId;
  final String? actorUserId;
  final String? actorName;
  final ContactOutcome? outcome;
  final int? durationSeconds;
}

/// `TodayScorecardDueModel`.
class ScorecardDue {
  const ScorecardDue({
    required this.interviewPanelId,
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobId,
    required this.jobTitle,
    required this.interviewEndedAt,
  });

  factory ScorecardDue.fromJson(Map<String, dynamic> json) => ScorecardDue(
        interviewPanelId: json['interviewPanelId'] as String,
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        interviewEndedAt: _date(json['interviewEndedAt']),
      );

  final String interviewPanelId;
  final String ticketId;
  final String candidateId;
  final String candidateName;
  final String jobId;
  final String jobTitle;
  final DateTime interviewEndedAt;
}

/// `TodayCredentialExpiringModel`: a candidate document that is about to expire (or just did).
class CredentialExpiring {
  const CredentialExpiring({
    required this.credentialId,
    required this.candidateId,
    required this.candidateName,
    required this.typeName,
    required this.expiresOn,
    required this.daysLeft,
    required this.isExpired,
    required this.status,
  });

  factory CredentialExpiring.fromJson(Map<String, dynamic> json) => CredentialExpiring(
        credentialId: json['credentialId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        typeName: json['typeName'] as String,
        expiresOn: DateTime.parse(json['expiresOn'] as String),
        daysLeft: json['daysLeft'] as int,
        isExpired: json['isExpired'] as bool? ?? (json['daysLeft'] as int) < 0,
        status: json['status'] as String? ?? 'Submitted',
      );

  final String credentialId;
  final String candidateId;
  final String candidateName;
  final String typeName;

  /// A date without a time (`yyyy-MM-dd` on the wire).
  final DateTime expiresOn;

  /// Negative once expired.
  final int daysLeft;
  final bool isExpired;

  /// `Submitted` or `Verified` (a rejected document is not listed).
  final String status;
}

/// `TodayOfferApprovalModel`.
class OfferApprovalDue {
  const OfferApprovalDue({
    required this.offerId,
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobId,
    required this.jobTitle,
    required this.startDate,
    required this.submittedAt,
    this.compensationAmount,
    this.compensationCurrency,
  });

  factory OfferApprovalDue.fromJson(Map<String, dynamic> json) => OfferApprovalDue(
        offerId: json['offerId'] as String,
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        compensationAmount: (json['compensationAmount'] as num?)?.toDouble(),
        compensationCurrency: json['compensationCurrency'] as String?,
        startDate: _date(json['startDate']),
        submittedAt: _date(json['submittedAt']),
      );

  final String offerId;
  final String ticketId;
  final String candidateId;
  final String candidateName;
  final String jobId;
  final String jobTitle;
  final double? compensationAmount;
  final String? compensationCurrency;
  final DateTime startDate;
  final DateTime submittedAt;
}

/// `TodayInterviewModel`.
class TodayInterview {
  const TodayInterview({
    required this.interviewPanelId,
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobId,
    required this.jobTitle,
    required this.scheduledStart,
    required this.scheduledEnd,
    this.location,
  });

  factory TodayInterview.fromJson(Map<String, dynamic> json) => TodayInterview(
        interviewPanelId: json['interviewPanelId'] as String,
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        scheduledStart: _date(json['scheduledStart']),
        scheduledEnd: _date(json['scheduledEnd']),
        location: json['location'] as String?,
      );

  final String interviewPanelId;
  final String ticketId;
  final String candidateId;
  final String candidateName;
  final String jobId;
  final String jobTitle;
  final DateTime scheduledStart;
  final DateTime scheduledEnd;
  final String? location;
}

/// `TodayUnreadConversationModel`.
class UnreadConversation {
  const UnreadConversation({
    required this.conversationId,
    required this.subject,
    required this.unreadCount,
    required this.lastMessageAt,
    this.ticketId,
    this.lastMessagePreview,
  });

  factory UnreadConversation.fromJson(Map<String, dynamic> json) => UnreadConversation(
        conversationId: json['conversationId'] as String,
        subject: json['subject'] as String,
        ticketId: json['ticketId'] as String?,
        unreadCount: json['unreadCount'] as int,
        lastMessageAt: _date(json['lastMessageAt']),
        lastMessagePreview: json['lastMessagePreview'] as String?,
      );

  final String conversationId;
  final String subject;
  final String? ticketId;
  final int unreadCount;
  final DateTime lastMessageAt;
  final String? lastMessagePreview;
}

/// `RecruiterTodayModel`: the prioritised action feed.
class RecruiterToday {
  const RecruiterToday({
    required this.generatedAt,
    required this.isHiringManagerMode,
    required this.actionCount,
    required this.newApplicants,
    required this.newApplicantsTotal,
    required this.stalled,
    required this.stalledTotal,
    required this.toReview,
    required this.toReviewTotal,
    required this.scorecardsOwed,
    required this.scorecardsOwedTotal,
    required this.offerApprovals,
    required this.offerApprovalsTotal,
    required this.interviewsToday,
    required this.interviewsTodayTotal,
    required this.unreadMessages,
    required this.unreadMessagesTotal,
    required this.unreadMessagesConversations,
    this.credentialsExpiring = const [],
    this.credentialsExpiringTotal = 0,
  });

  factory RecruiterToday.fromJson(Map<String, dynamic> json) => RecruiterToday(
        generatedAt: _date(json['generatedAt']),
        isHiringManagerMode: json['isHiringManagerMode'] as bool,
        actionCount: json['actionCount'] as int,
        newApplicants: _list(json['newApplicants'], TicketCard.fromJson),
        newApplicantsTotal: json['newApplicantsTotal'] as int,
        stalled: _list(json['stalled'], TicketCard.fromJson),
        stalledTotal: json['stalledTotal'] as int,
        toReview: _list(json['toReview'], TicketCard.fromJson),
        toReviewTotal: json['toReviewTotal'] as int,
        scorecardsOwed: _list(json['scorecardsOwed'], ScorecardDue.fromJson),
        scorecardsOwedTotal: json['scorecardsOwedTotal'] as int,
        offerApprovals: _list(json['offerApprovals'], OfferApprovalDue.fromJson),
        offerApprovalsTotal: json['offerApprovalsTotal'] as int,
        interviewsToday: _list(json['interviewsToday'], TodayInterview.fromJson),
        interviewsTodayTotal: json['interviewsTodayTotal'] as int,
        unreadMessages: _list(json['unreadMessages'], UnreadConversation.fromJson),
        unreadMessagesTotal: json['unreadMessagesTotal'] as int,
        unreadMessagesConversations: json['unreadMessagesConversations'] as int,
        credentialsExpiring: _list(json['credentialsExpiring'], CredentialExpiring.fromJson),
        credentialsExpiringTotal: json['credentialsExpiringTotal'] as int? ?? 0,
      );

  final DateTime generatedAt;
  final bool isHiringManagerMode;
  final int actionCount;
  final List<TicketCard> newApplicants;
  final int newApplicantsTotal;
  final List<TicketCard> stalled;
  final int stalledTotal;
  final List<TicketCard> toReview;
  final int toReviewTotal;
  final List<ScorecardDue> scorecardsOwed;
  final int scorecardsOwedTotal;
  final List<OfferApprovalDue> offerApprovals;
  final int offerApprovalsTotal;
  final List<TodayInterview> interviewsToday;
  final int interviewsTodayTotal;
  final List<UnreadConversation> unreadMessages;
  final int unreadMessagesTotal;
  final int unreadMessagesConversations;

  /// Candidate documents expiring within 30 days or expired in the last 30 (candidates on my open jobs only).
  final List<CredentialExpiring> credentialsExpiring;
  final int credentialsExpiringTotal;

  /// A copy without the ticket [ticketId] in "Candidates to review" (the hiring manager reviewed it).
  RecruiterToday withoutToReview(String ticketId) {
    final kept = toReview.where((c) => c.ticketId != ticketId).toList();
    if (kept.length == toReview.length) return this;
    return RecruiterToday(
      generatedAt: generatedAt,
      isHiringManagerMode: isHiringManagerMode,
      actionCount: actionCount,
      newApplicants: newApplicants,
      newApplicantsTotal: newApplicantsTotal,
      stalled: stalled,
      stalledTotal: stalledTotal,
      toReview: kept,
      toReviewTotal: toReviewTotal > 0 ? toReviewTotal - 1 : 0,
      scorecardsOwed: scorecardsOwed,
      scorecardsOwedTotal: scorecardsOwedTotal,
      offerApprovals: offerApprovals,
      offerApprovalsTotal: offerApprovalsTotal,
      interviewsToday: interviewsToday,
      interviewsTodayTotal: interviewsTodayTotal,
      unreadMessages: unreadMessages,
      unreadMessagesTotal: unreadMessagesTotal,
      unreadMessagesConversations: unreadMessagesConversations,
      credentialsExpiring: credentialsExpiring,
      credentialsExpiringTotal: credentialsExpiringTotal,
    );
  }

  bool get isEmpty =>
      newApplicants.isEmpty &&
      stalled.isEmpty &&
      toReview.isEmpty &&
      scorecardsOwed.isEmpty &&
      offerApprovals.isEmpty &&
      interviewsToday.isEmpty &&
      unreadMessages.isEmpty &&
      credentialsExpiring.isEmpty;
}
