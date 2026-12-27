import 'package:flutter/foundation.dart';

import '../../core/api/api_exception.dart';
import '../models/workflow_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// Loads `GET recruiter/approvals` and applies decisions optimistically: the card leaves the list
/// at once, and comes back (with the reason) when the server refuses. A 404 or 409 means someone
/// else already decided, so the list is reloaded instead of restored.
class ApprovalsController extends ChangeNotifier {
  ApprovalsController({required this.api});

  final RecruiterApi api;

  LoadStatus status = LoadStatus.loading;
  String? error;
  String? refreshError;
  List<ApprovalOffer> offers = [];
  List<ApprovalOpening> openings = [];
  List<ApprovalKickoff> kickoffs = [];

  int get total => offers.length + openings.length + kickoffs.length;

  Future<void> load() async {
    try {
      final data = await api.approvals();
      offers = [...data.offers];
      openings = [...data.openings];
      kickoffs = [...data.kickoffs];
      status = LoadStatus.ready;
      error = null;
      refreshError = null;
    } catch (e) {
      if (status == LoadStatus.ready) {
        refreshError = errorText(e);
      } else {
        status = LoadStatus.error;
        error = errorText(e);
      }
    }
    notifyListeners();
  }

  /// Returns null on success, or the message to show (with the card restored when it can still be
  /// decided).
  Future<String?> approveOffer(ApprovalOffer offer, {String? note}) =>
      _decide(offers, offer, () => api.approveOffer(offer.offerId, note: note));

  Future<String?> rejectOffer(ApprovalOffer offer, {required String note}) =>
      _decide(offers, offer, () => api.rejectOffer(offer.offerId, note: note));

  Future<String?> approveOpening(ApprovalOpening opening, {String? note}) =>
      _decide(openings, opening, () => api.approveOpening(opening.openingId, note: note));

  Future<String?> rejectOpening(ApprovalOpening opening, {required String note}) =>
      _decide(openings, opening, () => api.rejectOpening(opening.openingId, note: note));

  Future<String?> signKickoff(ApprovalKickoff kickoff, String role) =>
      _decide(kickoffs, kickoff, () => api.signKickoff(kickoff.jobId, role: role));

  Future<String?> _decide<T>(List<T> list, T item, Future<Object?> Function() call) async {
    final index = list.indexOf(item);
    if (index < 0) return null;
    list.removeAt(index);
    notifyListeners();
    try {
      await call();
      return null;
    } catch (e) {
      final message = errorText(e);
      if (e is ApiException && (e.status == 404 || e.status == 409)) {
        await load();
        return message;
      }
      list.insert(index.clamp(0, list.length), item);
      notifyListeners();
      return message;
    }
  }
}
