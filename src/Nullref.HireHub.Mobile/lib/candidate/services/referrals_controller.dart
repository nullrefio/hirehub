import '../../core/models/referral_models.dart';
import 'candidate_api.dart';
import 'load_controller.dart';

/// My referrals: loads the list, keeps the last good one when a refresh fails.
class ReferralsController extends LoadController<List<Referral>> {
  ReferralsController(CandidateApi api) : super(api.referrals);

  /// A link that was just made appears at the top without waiting for a refresh (the same link, when it already existed).
  void add(Referral referral) {
    final current = data ?? const <Referral>[];
    replace([referral, ...current.where((r) => r.id != referral.id)]);
  }
}
