import '../../core/api/api_exception.dart';
import '../../core/util/load_status.dart';
import '../models/candidate_models.dart';
import 'candidate_api.dart';
import 'load_controller.dart';

/// Whether an answer means "that thing is no longer open / no longer yours": the screen reloads
/// to show the real state instead of failing.
bool _isStale(Object e) => e is ApiException && (e.status == 409 || e.status == 404);

/// The slot picker: the offer, the chosen option and the booking.
class SlotOfferController extends LoadController<SlotOffer> {
  SlotOfferController({required this.api, required this.offerId}) : super(() => api.slotOffer(offerId));

  final CandidateApi api;
  final String offerId;

  String? selectedOptionId;
  bool busy = false;

  /// Why the last booking attempt did not work (the choice is kept so the person can retry).
  String? actionError;

  /// Set once the interview is booked.
  InterviewConfirmation? confirmation;

  void select(String optionId) {
    if (busy) return;
    selectedOptionId = selectedOptionId == optionId ? null : optionId;
    actionError = null;
    changed();
  }

  /// Books the chosen slot. A closed or expired offer (409) reloads the screen into that state.
  Future<bool> book() async {
    final optionId = selectedOptionId;
    if (optionId == null || busy) return false;
    busy = true;
    actionError = null;
    changed();
    try {
      confirmation = await api.selectSlot(offerId, optionId);
      busy = false;
      selectedOptionId = null;
      changed();
      await load();
      return true;
    } catch (e) {
      busy = false;
      actionError = errorText(e);
      if (_isStale(e)) {
        selectedOptionId = null;
        await load();
      }
      changed();
      return false;
    }
  }
}

/// The offer screen: the letter, accept (typed-name e-sign) and decline.
class OfferController extends LoadController<CandidateOffer> {
  OfferController({required this.api, required this.offerId}) : super(() => api.offer(offerId));

  final CandidateApi api;
  final String offerId;

  bool busy = false;
  String? actionError;

  /// Set when an action just succeeded, for the confirmation banner.
  CandidateOfferStatus? justDecided;

  Future<bool> accept(String signedByName) => _run(() => api.acceptOffer(offerId, signedByName.trim()));

  Future<bool> decline({String? reasonId}) => _run(() => api.declineOffer(offerId, reasonId: reasonId));

  Future<bool> _run(Future<CandidateOffer> Function() action) async {
    if (busy) return false;
    busy = true;
    actionError = null;
    changed();
    try {
      final offer = await action();
      busy = false;
      justDecided = offer.status;
      replace(offer);
      return true;
    } catch (e) {
      busy = false;
      actionError = errorText(e);
      if (_isStale(e)) await load();
      changed();
      return false;
    }
  }
}

/// The Profile screen's data and its two writes.
class ProfileController extends LoadController<CandidateProfile> {
  ProfileController({required this.api}) : super(api.profile);

  final CandidateApi api;

  /// Saves the phone. Throws the server's reason (a 422 explains what is wrong with the number).
  Future<void> savePhone(String phone) async {
    final updated = await api.updatePhone(phone.trim());
    replace(updated);
  }

  Future<DataDeletionRequest> requestDeletion({String? reason}) => api.requestDataDeletion(reason: reason);
}
