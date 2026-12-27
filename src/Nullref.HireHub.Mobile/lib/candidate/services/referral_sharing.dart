import 'package:share_plus/share_plus.dart';

/// Opens the system share sheet with a prefilled message (tests pass a fake [sharer]).
class ReferralSharer {
  ReferralSharer({Future<void> Function(String text, String subject)? sharer}) : _share = sharer ?? _platformShare;

  final Future<void> Function(String text, String subject) _share;

  Future<void> share({required String text, required String subject}) => _share(text, subject);

  static Future<void> _platformShare(String text, String subject) async {
    await SharePlus.instance.share(ShareParams(text: text, subject: subject));
  }
}

/// The words that go with a referral link. Plain, friendly, no clinical or personal detail: the person sharing is the one
/// speaking, and the link is the only thing that identifies the referral.
abstract final class ReferralText {
  static String _agency(String? agency) => (agency == null || agency.trim().isEmpty) ? 'this agency' : agency.trim();

  /// "I thought of you for the ICU RN assignment at Acme Staffing. Have a look and apply here: https://..."
  static String message({required String url, String? agency, String? jobTitle}) {
    final who = _agency(agency);
    if (jobTitle != null && jobTitle.trim().isNotEmpty) {
      return 'I thought of you for the ${jobTitle.trim()} assignment at $who. Have a look and apply here: $url';
    }
    return '$who has assignments open that might suit you. Have a look and apply here: $url';
  }

  /// The subject some apps (mail) use.
  static String subject({String? agency, String? jobTitle}) =>
      (jobTitle != null && jobTitle.trim().isNotEmpty) ? '${jobTitle.trim()} at ${_agency(agency)}' : 'Assignments at ${_agency(agency)}';
}
