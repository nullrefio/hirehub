/// Hand-written models of the M9 recruiter endpoints (approvals, interviews, scorecards, messages)
/// of the MobileApi contract (`openapi-v1.json`).
library;

DateTime _date(Object? v) => DateTime.parse(v as String);
DateTime? _dateOrNull(Object? v) => v == null ? null : DateTime.parse(v as String);
List<T> _list<T>(Object? v, T Function(Map<String, dynamic>) map) =>
    [for (final i in (v as List<dynamic>? ?? const [])) map(i as Map<String, dynamic>)];

/// `ApprovalOfferModel`: an offer waiting for my approval.
class ApprovalOffer {
  const ApprovalOffer({
    required this.offerId,
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobId,
    required this.jobTitle,
    required this.startDate,
    required this.submittedAt,
    this.jobLocation,
    this.compensationAmount,
    this.compensationCurrency,
  });

  factory ApprovalOffer.fromJson(Map<String, dynamic> json) => ApprovalOffer(
        offerId: json['offerId'] as String,
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        jobLocation: json['jobLocation'] as String?,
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
  final String? jobLocation;
  final double? compensationAmount;
  final String? compensationCurrency;
  final DateTime startDate;
  final DateTime submittedAt;

  /// "USD 85,000", or null when the offer has no amount.
  String? get compensationLabel {
    final amount = compensationAmount;
    if (amount == null) return null;
    final whole = amount.truncateToDouble() == amount;
    final digits = whole ? amount.toStringAsFixed(0) : amount.toStringAsFixed(2);
    final parts = digits.split('.');
    final grouped = parts[0].replaceAllMapped(RegExp(r'\B(?=(\d{3})+(?!\d))'), (_) => ',');
    final number = parts.length > 1 ? '$grouped.${parts[1]}' : grouped;
    return '${compensationCurrency ?? ''} $number'.trim();
  }
}

/// `ApprovalOpeningModel`: an opening waiting for my approval.
class ApprovalOpening {
  const ApprovalOpening({
    required this.openingId,
    required this.openingCode,
    required this.jobId,
    required this.jobTitle,
    required this.requestedAt,
    this.jobLocation,
  });

  factory ApprovalOpening.fromJson(Map<String, dynamic> json) => ApprovalOpening(
        openingId: json['openingId'] as String,
        openingCode: json['openingCode'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        jobLocation: json['jobLocation'] as String?,
        requestedAt: _date(json['requestedAt']),
      );

  final String openingId;
  final String openingCode;
  final String jobId;
  final String jobTitle;
  final String? jobLocation;
  final DateTime requestedAt;
}

/// `ApprovalKickoffModel`: a job kickoff waiting for my sign-off in one or more roles.
class ApprovalKickoff {
  const ApprovalKickoff({
    required this.jobId,
    required this.jobTitle,
    required this.rolesToSign,
    required this.objectives,
    required this.qualifications,
    required this.signedCount,
    this.jobLocation,
  });

  factory ApprovalKickoff.fromJson(Map<String, dynamic> json) => ApprovalKickoff(
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        jobLocation: json['jobLocation'] as String?,
        rolesToSign: [for (final r in (json['rolesToSign'] as List<dynamic>? ?? const [])) r as String],
        objectives: json['objectives'] as String? ?? '',
        qualifications: json['qualifications'] as String? ?? '',
        signedCount: json['signedCount'] as int? ?? 0,
      );

  final String jobId;
  final String jobTitle;
  final String? jobLocation;

  /// `JobRoleConstants` wire names (HiringManager, Recruiter, Coordinator).
  final List<String> rolesToSign;
  final String objectives;
  final String qualifications;
  final int signedCount;
}

/// `RecruiterApprovalsModel`.
class RecruiterApprovals {
  const RecruiterApprovals({required this.offers, required this.openings, required this.kickoffs});

  factory RecruiterApprovals.fromJson(Map<String, dynamic> json) => RecruiterApprovals(
        offers: _list(json['offers'], ApprovalOffer.fromJson),
        openings: _list(json['openings'], ApprovalOpening.fromJson),
        kickoffs: _list(json['kickoffs'], ApprovalKickoff.fromJson),
      );

  final List<ApprovalOffer> offers;
  final List<ApprovalOpening> openings;
  final List<ApprovalKickoff> kickoffs;

  int get total => offers.length + openings.length + kickoffs.length;
  bool get isEmpty => total == 0;
}

/// `InterviewScorecardStateConstants`.
enum ScorecardState {
  notAvailable('NotAvailable'),
  notStarted('NotStarted'),
  draft('Draft'),
  submitted('Submitted');

  const ScorecardState(this.wire);
  final String wire;

  static ScorecardState parse(Object? value) => ScorecardState.values.firstWhere((s) => s.wire == value, orElse: () => ScorecardState.notAvailable);
}

/// `RecruiterInterviewModel`.
class RecruiterInterview {
  const RecruiterInterview({
    required this.interviewPanelId,
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobId,
    required this.jobTitle,
    required this.stageName,
    required this.scheduledStart,
    required this.scheduledEnd,
    required this.otherInterviewers,
    required this.scorecardState,
    required this.scorecardDue,
    this.location,
    this.joinUrl,
  });

  factory RecruiterInterview.fromJson(Map<String, dynamic> json) => RecruiterInterview(
        interviewPanelId: json['interviewPanelId'] as String,
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobId: json['jobId'] as String,
        jobTitle: json['jobTitle'] as String,
        stageName: json['stageName'] as String? ?? '',
        scheduledStart: _date(json['scheduledStart']),
        scheduledEnd: _date(json['scheduledEnd']),
        location: json['location'] as String?,
        joinUrl: json['joinUrl'] as String?,
        otherInterviewers: [for (final n in (json['otherInterviewers'] as List<dynamic>? ?? const [])) n as String],
        scorecardState: ScorecardState.parse(json['scorecardState']),
        scorecardDue: json['scorecardDue'] as bool? ?? false,
      );

  final String interviewPanelId;
  final String ticketId;
  final String candidateId;
  final String candidateName;
  final String jobId;
  final String jobTitle;
  final String stageName;
  final DateTime scheduledStart;
  final DateTime scheduledEnd;
  final String? location;
  final String? joinUrl;
  final List<String> otherInterviewers;
  final ScorecardState scorecardState;
  final bool scorecardDue;

  bool get hasJoinUrl => joinUrl != null && joinUrl!.isNotEmpty;
}

/// `RecruiterInterviewsModel`: the interviews in a window plus the scorecards I still owe.
class RecruiterInterviews {
  const RecruiterInterviews({required this.from, required this.to, required this.items, required this.scorecardsDue});

  factory RecruiterInterviews.fromJson(Map<String, dynamic> json) => RecruiterInterviews(
        from: _date(json['from']),
        to: _date(json['to']),
        items: _list(json['items'], RecruiterInterview.fromJson),
        scorecardsDue: _list(json['scorecardsDue'], RecruiterInterview.fromJson),
      );

  final DateTime from;
  final DateTime to;
  final List<RecruiterInterview> items;
  final List<RecruiterInterview> scorecardsDue;
}

/// `ScorecardRatingConstants`, worst to best.
enum ScorecardRating {
  strongNo('StrongNo', 'Strong no'),
  no('No', 'No'),
  yes('Yes', 'Yes'),
  strongYes('StrongYes', 'Strong yes');

  const ScorecardRating(this.wire, this.label);
  final String wire;
  final String label;

  static ScorecardRating? parse(Object? value) {
    for (final r in ScorecardRating.values) {
      if (r.wire == value) return r;
    }
    return null;
  }
}

/// `ScorecardFormAttributeModel`.
class FormAttribute {
  const FormAttribute({required this.id, required this.name, required this.isFocus});

  factory FormAttribute.fromJson(Map<String, dynamic> json) =>
      FormAttribute(id: json['id'] as String, name: json['name'] as String, isFocus: json['isFocus'] as bool? ?? false);

  final String id;
  final String name;
  final bool isFocus;
}

/// `ScorecardFormCategoryModel`.
class FormCategory {
  const FormCategory({required this.id, required this.name, required this.attributes});

  factory FormCategory.fromJson(Map<String, dynamic> json) =>
      FormCategory(id: json['id'] as String, name: json['name'] as String, attributes: _list(json['attributes'], FormAttribute.fromJson));

  final String id;
  final String name;
  final List<FormAttribute> attributes;
}

/// `ScorecardFormQuestionModel`.
class FormQuestion {
  const FormQuestion({required this.id, required this.text, this.attributeId});

  factory FormQuestion.fromJson(Map<String, dynamic> json) =>
      FormQuestion(id: json['id'] as String, text: json['text'] as String, attributeId: json['scorecardAttributeId'] as String?);

  final String id;
  final String text;
  final String? attributeId;
}

/// `ScorecardSubmissionModel`: my draft or submitted scorecard.
class ScorecardSubmission {
  const ScorecardSubmission({
    required this.submitted,
    required this.ratings,
    required this.answers,
    this.overall,
    this.generalNotes,
    this.submittedAt,
  });

  factory ScorecardSubmission.fromJson(Map<String, dynamic> json) => ScorecardSubmission(
        submitted: json['status'] == 'Submitted',
        overall: ScorecardRating.parse(json['overallRecommendation']),
        generalNotes: json['generalNotes'] as String?,
        submittedAt: _dateOrNull(json['submittedAt']),
        ratings: {
          for (final r in (json['ratings'] as List<dynamic>? ?? const []))
            if (ScorecardRating.parse((r as Map<String, dynamic>)['rating']) != null)
              r['scorecardAttributeId'] as String: ScorecardRating.parse(r['rating'])!,
        },
        answers: {
          for (final a in (json['answers'] as List<dynamic>? ?? const [])) (a as Map<String, dynamic>)['customQuestionId'] as String: a['answerText'] as String,
        },
      );

  final bool submitted;
  final ScorecardRating? overall;
  final String? generalNotes;
  final DateTime? submittedAt;
  final Map<String, ScorecardRating> ratings;
  final Map<String, String> answers;
}

/// `RecruiterScorecardFormModel`: the scorecard form of one interview plus my submission.
class ScorecardForm {
  const ScorecardForm({
    required this.interviewPanelId,
    required this.ticketId,
    required this.candidateId,
    required this.candidateName,
    required this.jobTitle,
    required this.scheduledStart,
    required this.categories,
    required this.questions,
    this.kitName,
    this.submission,
  });

  factory ScorecardForm.fromJson(Map<String, dynamic> json) => ScorecardForm(
        interviewPanelId: json['interviewPanelId'] as String,
        ticketId: json['ticketId'] as String,
        candidateId: json['candidateId'] as String,
        candidateName: json['candidateName'] as String,
        jobTitle: json['jobTitle'] as String,
        kitName: json['kitName'] as String?,
        scheduledStart: _date(json['scheduledStart']),
        categories: _list(json['categories'], FormCategory.fromJson),
        questions: _list(json['questions'], FormQuestion.fromJson),
        submission: json['submission'] == null ? null : ScorecardSubmission.fromJson(json['submission'] as Map<String, dynamic>),
      );

  final String interviewPanelId;
  final String ticketId;
  final String candidateId;
  final String candidateName;
  final String jobTitle;
  final String? kitName;
  final DateTime scheduledStart;
  final List<FormCategory> categories;
  final List<FormQuestion> questions;
  final ScorecardSubmission? submission;
}

/// `ConversationParticipantModel`.
class ConversationParty {
  const ConversationParty({required this.partyId, required this.isStaff, required this.displayName, required this.isSelf, this.candidateId});

  factory ConversationParty.fromJson(Map<String, dynamic> json) => ConversationParty(
        partyId: json['partyId'] as String,
        isStaff: json['partyType'] == 'Staff',
        displayName: json['displayName'] as String? ?? '',
        isSelf: json['isSelf'] as bool? ?? false,
        candidateId: json['candidateId'] as String?,
      );

  final String partyId;
  final bool isStaff;
  final String displayName;
  final bool isSelf;
  final String? candidateId;
}

/// `ConversationListModel`: one row of the conversation list.
class ConversationSummary {
  const ConversationSummary({
    required this.conversationId,
    required this.subject,
    required this.lastMessageAt,
    required this.unreadCount,
    required this.participants,
    this.ticketId,
    this.jobTitle,
    this.lastMessagePreview,
  });

  factory ConversationSummary.fromJson(Map<String, dynamic> json) => ConversationSummary(
        conversationId: json['conversationId'] as String,
        ticketId: json['ticketId'] as String?,
        jobTitle: json['jobTitle'] as String?,
        subject: json['subject'] as String? ?? '',
        lastMessageAt: _date(json['lastMessageTimestamp']),
        lastMessagePreview: json['lastMessagePreview'] as String?,
        unreadCount: json['unreadCount'] as int? ?? 0,
        participants: _list(json['participants'], ConversationParty.fromJson),
      );

  final String conversationId;
  final String? ticketId;
  final String? jobTitle;
  final String subject;
  final DateTime lastMessageAt;
  final String? lastMessagePreview;
  final int unreadCount;
  final List<ConversationParty> participants;

  ConversationSummary copyWith({int? unreadCount, String? lastMessagePreview, DateTime? lastMessageAt}) => ConversationSummary(
        conversationId: conversationId,
        ticketId: ticketId,
        jobTitle: jobTitle,
        subject: subject,
        lastMessageAt: lastMessageAt ?? this.lastMessageAt,
        lastMessagePreview: lastMessagePreview ?? this.lastMessagePreview,
        unreadCount: unreadCount ?? this.unreadCount,
        participants: participants,
      );

  /// The people I am talking with (everyone but me), for the row title.
  String get otherNames {
    final others = participants.where((p) => !p.isSelf).map((p) => p.displayName).where((n) => n.isNotEmpty).toList();
    return others.isEmpty ? subject : others.join(', ');
  }
}

/// `MessageModel`.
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

  factory ChatMessage.fromJson(Map<String, dynamic> json) => ChatMessage(
        messageId: json['messageId'] as String,
        senderName: json['senderDisplayName'] as String? ?? '',
        body: json['body'] as String? ?? '',
        sentAt: _date(json['sentTimestamp']),
        isMine: json['isMine'] as bool? ?? false,
      );

  final String messageId;
  final String senderName;
  final String body;
  final DateTime sentAt;
  final bool isMine;

  /// A reply that has not reached the server yet (optimistic).
  final bool pending;

  /// A reply the server refused or that could not be sent: shown with Retry.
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

/// `ConversationModel`: a thread with its messages (oldest first).
class ConversationThread {
  const ConversationThread({required this.summary, required this.messages});

  factory ConversationThread.fromJson(Map<String, dynamic> json) => ConversationThread(
        summary: ConversationSummary.fromJson({...json, 'unreadCount': 0}),
        messages: _list(json['messages'], ChatMessage.fromJson),
      );

  final ConversationSummary summary;
  final List<ChatMessage> messages;
}

/// `ApprovalDecisionResultModel`.
class ApprovalDecision {
  const ApprovalDecision({required this.id, required this.status});

  factory ApprovalDecision.fromJson(Map<String, dynamic> json) => ApprovalDecision(id: json['id'] as String, status: json['status'] as String? ?? '');

  final String id;
  final String status;
}
