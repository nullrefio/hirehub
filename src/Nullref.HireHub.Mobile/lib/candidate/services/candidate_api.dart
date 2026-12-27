import '../../core/api/api_client.dart';
import '../../core/models/availability_models.dart';
import '../../core/models/referral_models.dart';
import '../models/candidate_models.dart';
import '../models/job_match_models.dart';

Map<String, dynamic> _map(dynamic json) => json as Map<String, dynamic>;

List<T> _items<T>(dynamic json, T Function(Map<String, dynamic>) map) =>
    [for (final i in (_map(json)['items'] as List<dynamic>? ?? const [])) map(i as Map<String, dynamic>)];

/// The `candidate/*` endpoints of the MobileApi (openapi-v1.json). Hand-written like the rest.
class CandidateApi {
  CandidateApi(this._api);

  final ApiClient _api;

  Future<CandidateHome> home() async => CandidateHome.fromJson(_map(await _api.get('candidate/home')));

  Future<List<CandidateApplication>> applications() async =>
      _items(await _api.get('candidate/applications'), CandidateApplication.fromJson);

  Future<ApplicationDetail> application(String id) async =>
      ApplicationDetail.fromJson(_map(await _api.get('candidate/applications/${Uri.encodeComponent(id)}')));

  Future<SlotOffer> slotOffer(String id) async =>
      SlotOffer.fromJson(_map(await _api.get('candidate/interviews/slot-offers/${Uri.encodeComponent(id)}')));

  Future<InterviewConfirmation> selectSlot(String offerId, String optionId) async => InterviewConfirmation.fromJson(
        _map(await _api.post('candidate/interviews/slot-offers/${Uri.encodeComponent(offerId)}/select',
            body: {'interviewSlotOptionId': optionId})),
      );

  Future<CandidateOffer> offer(String id) async =>
      CandidateOffer.fromJson(_map(await _api.get('candidate/offers/${Uri.encodeComponent(id)}')));

  Future<CandidateOffer> acceptOffer(String id, String signedByName) async => CandidateOffer.fromJson(
        _map(await _api.post('candidate/offers/${Uri.encodeComponent(id)}/accept', body: {'signedByName': signedByName})),
      );

  Future<CandidateOffer> declineOffer(String id, {String? reasonId}) async => CandidateOffer.fromJson(
        _map(await _api.post('candidate/offers/${Uri.encodeComponent(id)}/decline', body: {'offerDeclineReasonId': reasonId})),
      );

  Future<CandidateAvailability> availability() async => CandidateAvailability.fromJson(_map(await _api.get('candidate/availability')));

  Future<CandidateAvailability> saveAvailability(CandidateAvailability value) async =>
      CandidateAvailability.fromJson(_map(await _api.put('candidate/availability', body: value.toSaveJson())));

  /// "Still accurate": restarts the 30-day clock without changing any answer.
  Future<CandidateAvailability> confirmAvailability() async =>
      CandidateAvailability.fromJson(_map(await _api.post('candidate/availability/confirm')));

  Future<CandidateProfile> profile() async => CandidateProfile.fromJson(_map(await _api.get('candidate/profile')));

  Future<CandidateProfile> updatePhone(String phone) async =>
      CandidateProfile.fromJson(_map(await _api.put('candidate/profile/phone', body: {'phone': phone})));

  Future<DataDeletionRequest> requestDataDeletion({String? reason}) async =>
      DataDeletionRequest.fromJson(_map(await _api.post('candidate/data-deletion-request', body: {'reason': reason})));

  Future<List<ConversationSummary>> conversations({String? ticketId}) async =>
      _items(await _api.get('candidate/messages/conversations', query: {'ticketId': ticketId}), ConversationSummary.fromJson);

  Future<ConversationThread> conversation(String id) async =>
      ConversationThread.fromJson(_map(await _api.get('candidate/messages/conversations/${Uri.encodeComponent(id)}')));

  Future<ConversationThread> startConversation({required String ticketId, required String body, String? subject}) async =>
      ConversationThread.fromJson(
        _map(await _api.post('candidate/messages/conversations', body: {'ticketId': ticketId, 'subject': subject, 'body': body})),
      );

  Future<ChatMessage> reply(String conversationId, String body) async => ChatMessage.fromJson(
        _map(await _api.post('candidate/messages/conversations/${Uri.encodeComponent(conversationId)}/messages', body: {'body': body})),
      );

  Future<void> markRead(String conversationId) async {
    await _api.put('candidate/messages/conversations/${Uri.encodeComponent(conversationId)}/read');
  }

  /// [bearer]: the count of an agency that is not the active one.
  Future<int> unreadCount({String? bearer}) async =>
      (_map(await _api.get('candidate/messages/unread-count', bearer: bearer))['count'] as int?) ?? 0;

  /// Jobs that match my availability and preferences, best first, 25 a page.
  Future<JobMatchPage> jobMatches({int page = 1}) async => JobMatchPage.fromJson(_map(await _api.get('candidate/job-matches', query: {'page': page})));

  /// "I'm interested": applies with the profile and resume on file. Repeating it is harmless
  /// (`alreadyInterested`); 422 `resume_required` / `questions_required`, 404 when the job closed.
  Future<JobInterestResult> expressInterest(String jobId) async =>
      JobInterestResult.fromJson(_map(await _api.post('candidate/jobs/${Uri.encodeComponent(jobId)}/interest')));

  /// My QR: the current opaque badge code (the same one while it is fresh, a new one valid 24 hours when it is nearly expired).
  Future<CandidateQr> myQr() async => CandidateQr.fromJson(_map(await _api.post('candidate/qr')));

  /// My referral links, newest first, each with its share URL and status.
  Future<List<Referral>> referrals() async => _items(await _api.get('candidate/referrals'), Referral.fromJson);

  /// Makes (or returns the unused) referral link for one job, or for the whole career site without a job. [referredEmail] is a
  /// hint for my own list. 422 `self_referral` (my own address), 422 `referral_limit` (20 a day), 422 `career_site_unavailable`, 404 when the job is not open.
  Future<Referral> createReferral({String? jobId, String? referredEmail}) async =>
      Referral.fromJson(_map(await _api.post('candidate/referrals', body: {'jobId': jobId, 'referredEmail': referredEmail})));
}
