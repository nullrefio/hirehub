import '../../core/api/api_client.dart';
import '../../core/api/form_payload.dart';
import '../../core/documents/upload_file.dart';
import '../models/capture_models.dart';
import '../models/recruiter_models.dart';
import '../models/workflow_models.dart';

/// The recruiter endpoints of the MobileApi (`recruiter/...` in `openapi-v1.json`).
class RecruiterApi {
  RecruiterApi(this._api);

  final ApiClient _api;

  Future<RecruiterToday> today({String? timeZone}) async {
    final json = await _api.get('recruiter/today', query: {'timeZone': timeZone});
    return RecruiterToday.fromJson(json as Map<String, dynamic>);
  }

  Future<List<RecruiterJob>> jobs() async {
    final json = await _api.get('recruiter/jobs');
    return [
      for (final i in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
        RecruiterJob.fromJson(i as Map<String, dynamic>),
    ];
  }

  /// The board of a job: the stages with counts and one page of [stageId]'s cards (the server picks
  /// the first stage when null).
  Future<JobBoardPage> board(String jobId, {String? stageId, int page = 1}) async {
    final json = await _api.get('recruiter/jobs/$jobId/board', query: {'stageId': stageId, 'page': page});
    return JobBoardPage.fromJson(json as Map<String, dynamic>);
  }

  Future<List<StageTransition>> transitions(String ticketId) async {
    final json = await _api.get('recruiter/tickets/$ticketId/transitions');
    return [
      for (final i in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
        StageTransition.fromJson(i as Map<String, dynamic>),
    ];
  }

  Future<TicketCard> move(String ticketId, {required String stageId, String? note}) async {
    final json = await _api.post('recruiter/tickets/$ticketId/move', body: {'stageId': stageId, 'note': ?note});
    return TicketCard.fromJson(json as Map<String, dynamic>);
  }

  Future<TicketCard> reject(String ticketId, {required String outcomeReasonId, String? note}) async {
    final json = await _api.post('recruiter/tickets/$ticketId/reject', body: {'outcomeReasonId': outcomeReasonId, 'note': ?note});
    return TicketCard.fromJson(json as Map<String, dynamic>);
  }

  Future<Paged<CandidateListItem>> candidates({String? q, int page = 1}) async {
    final json = await _api.get('recruiter/candidates', query: {'q': (q == null || q.isEmpty) ? null : q, 'page': page});
    return Paged.fromJson(json as Map<String, dynamic>, CandidateListItem.fromJson);
  }

  /// Resolves the code of a candidate's "My QR" to the candidate (or only the email). 404 for an unknown, expired or other agency's code,
  /// 403 without ViewCandidates, 429 when scanning too fast.
  Future<BadgeScanResult> scanBadge(String code) async {
    final json = await _api.post('recruiter/candidates/scan', body: {'code': code});
    return BadgeScanResult.fromJson(json as Map<String, dynamic>);
  }

  Future<CandidateCard> candidate(String id) async {
    final json = await _api.get('recruiter/candidates/$id');
    return CandidateCard.fromJson(json as Map<String, dynamic>);
  }

  Future<Paged<TimelineItem>> timeline(String id, {int page = 1}) async {
    final json = await _api.get('recruiter/candidates/$id/timeline', query: {'page': page});
    return Paged.fromJson(json as Map<String, dynamic>, TimelineItem.fromJson);
  }

  /// Adds a note; a dictated one (`voice`) is stored as kind VoiceNote. Only the transcript is sent.
  Future<RecruiterNote> addNote(String candidateId, String body, {bool voice = false}) async {
    final json = await _api.post('recruiter/candidates/$candidateId/notes', body: {'body': body, if (voice) 'kind': NoteKind.voiceNote.wire});
    return RecruiterNote.fromJson(json as Map<String, dynamic>);
  }

  /// Logs a call or text (`kind` Call or Text) with its outcome.
  Future<RecruiterNote> logContact(
    String candidateId, {
    required NoteKind kind,
    required ContactOutcome outcome,
    String? note,
    int? durationSeconds,
  }) async {
    final json = await _api.post('recruiter/candidates/$candidateId/contact-log', body: {
      'kind': kind.wire,
      'outcome': outcome.wire,
      'note': ?note,
      'durationSeconds': ?durationSeconds,
    });
    return RecruiterNote.fromJson(json as Map<String, dynamic>);
  }

  /// The resume file as bytes (the server answers with the stored content type).
  Future<List<int>> resumeBytes(String candidateId) => _api.getBytes('recruiter/candidates/$candidateId/resume');

  // --- Approvals (M9) ---

  Future<RecruiterApprovals> approvals() async {
    final json = await _api.get('recruiter/approvals');
    return RecruiterApprovals.fromJson(json as Map<String, dynamic>);
  }

  Future<ApprovalDecision> approveOffer(String offerId, {String? note}) async =>
      ApprovalDecision.fromJson(await _api.post('recruiter/offers/$offerId/approve', body: {'note': ?note}) as Map<String, dynamic>);

  Future<ApprovalDecision> rejectOffer(String offerId, {required String note}) async =>
      ApprovalDecision.fromJson(await _api.post('recruiter/offers/$offerId/reject', body: {'note': note}) as Map<String, dynamic>);

  Future<ApprovalDecision> approveOpening(String openingId, {String? note}) async =>
      ApprovalDecision.fromJson(await _api.post('recruiter/openings/$openingId/approve', body: {'note': ?note}) as Map<String, dynamic>);

  Future<ApprovalDecision> rejectOpening(String openingId, {required String note}) async =>
      ApprovalDecision.fromJson(await _api.post('recruiter/openings/$openingId/reject', body: {'note': note}) as Map<String, dynamic>);

  /// Signs a job kickoff off in [role] (`HiringManager`, `Recruiter` or `Coordinator`).
  Future<ApprovalDecision> signKickoff(String jobId, {required String role}) async =>
      ApprovalDecision.fromJson(await _api.post('recruiter/kickoffs/$jobId/sign', body: {'role': role}) as Map<String, dynamic>);

  // --- Interviews and scorecards (M9) ---

  Future<RecruiterInterviews> interviews({DateTime? from, DateTime? to}) async {
    final json = await _api.get('recruiter/interviews', query: {'from': from?.toUtc().toIso8601String(), 'to': to?.toUtc().toIso8601String()});
    return RecruiterInterviews.fromJson(json as Map<String, dynamic>);
  }

  Future<ScorecardForm> scorecard(String interviewPanelId) async =>
      ScorecardForm.fromJson(await _api.get('recruiter/scorecards/$interviewPanelId') as Map<String, dynamic>);

  /// Saves my draft (autosave). Ratings and answers are replaced by what is sent.
  Future<ScorecardSubmission> saveScorecard(
    String interviewPanelId, {
    ScorecardRating? overall,
    String? notes,
    required Map<String, ScorecardRating> ratings,
    required Map<String, String> answers,
  }) async {
    final json = await _api.put('recruiter/scorecards/$interviewPanelId', body: {
      'overallRecommendation': overall?.wire,
      'generalNotes': notes,
      'ratings': [for (final e in ratings.entries) {'scorecardAttributeId': e.key, 'rating': e.value.wire}],
      'answers': [for (final e in answers.entries) {'customQuestionId': e.key, 'answerText': e.value}],
    });
    return ScorecardSubmission.fromJson(json as Map<String, dynamic>);
  }

  Future<ScorecardSubmission> submitScorecard(String interviewPanelId) async =>
      ScorecardSubmission.fromJson(await _api.post('recruiter/scorecards/$interviewPanelId/submit') as Map<String, dynamic>);

  /// The hiring manager's thumbs on a ticket (`up` true is thumbs up); recorded as a note.
  Future<RecruiterNote> reviewTicket(String ticketId, {required bool up, String? comment}) async {
    final json = await _api.post('recruiter/tickets/$ticketId/review', body: {'decision': up ? 'ThumbsUp' : 'ThumbsDown', 'comment': ?comment});
    return RecruiterNote.fromJson(json as Map<String, dynamic>);
  }

  // --- Messages (M9) ---

  Future<List<ConversationSummary>> conversations({String? ticketId}) async {
    final json = await _api.get('recruiter/conversations', query: {'ticketId': ticketId});
    return [
      for (final i in ((json as Map<String, dynamic>)['items'] as List<dynamic>? ?? const []))
        ConversationSummary.fromJson(i as Map<String, dynamic>),
    ];
  }

  Future<int> unreadMessageCount() async {
    final json = await _api.get('recruiter/conversations/unread-count');
    return (json as Map<String, dynamic>)['count'] as int? ?? 0;
  }

  Future<ConversationThread> conversation(String id) async =>
      ConversationThread.fromJson(await _api.get('recruiter/conversations/$id') as Map<String, dynamic>);

  Future<ChatMessage> reply(String conversationId, String body) async =>
      ChatMessage.fromJson(await _api.post('recruiter/conversations/$conversationId/messages', body: {'body': body}) as Map<String, dynamic>);

  Future<void> markConversationRead(String id) async {
    await _api.post('recruiter/conversations/$id/read');
  }

  /// Messages a ticket's candidate: starts the conversation (or posts into the existing one).
  Future<ConversationThread> startConversation({required String ticketId, String? subject, required String body}) async =>
      ConversationThread.fromJson(await _api.post('recruiter/conversations', body: {'ticketId': ticketId, 'subject': ?subject, 'body': body}) as Map<String, dynamic>);

  /// Event CV capture, step 1: uploads the scanned CV and gets back what the parser read. Nothing is
  /// created yet.
  Future<CaptureDraft> captureCv(UploadFile file, {UploadProgress? onProgress}) async => CaptureDraft.fromJson(
        await _api.postForm('recruiter/candidates/capture', FormPayload(file: file.toForm()), onProgress: onProgress) as Map<String, dynamic>,
      );

  /// Event CV capture, step 2: creates the candidate (and the application when a job is given).
  /// 409 `duplicate_candidate` when the email is known: repeat with `existingCandidateId`.
  Future<CaptureResult> confirmCapture(CaptureConfirm confirm) async =>
      CaptureResult.fromJson(await _api.post('recruiter/candidates/capture/confirm', body: confirm.toJson()) as Map<String, dynamic>);
}
