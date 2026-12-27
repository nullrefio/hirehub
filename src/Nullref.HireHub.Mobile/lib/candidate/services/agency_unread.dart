import 'package:flutter/foundation.dart';

import '../../core/session/session_service.dart';
import 'candidate_api.dart';

/// Unread messages per agency, for the switcher badges (MOBILE-APP-PLAN.md 3.5).
///
/// Each agency is asked with its own session ([SessionService.callAsCandidate]), so an agency that
/// is not the active one is counted without switching to it. A failure for one agency (network, an
/// expired session that cannot be refreshed) only leaves that agency's number as it was: the badge
/// is a hint, and a rejected session removes that agency only (the session service does that).
class AgencyUnreadController extends ChangeNotifier {
  AgencyUnreadController({required this.session, required this.api});

  final SessionService session;
  final CandidateApi api;

  final Map<String, int> _counts = {};
  bool _busy = false;

  /// Unread messages of the agency [slug] (0 when unknown).
  int unreadFor(String slug) => _counts[slug.toLowerCase()] ?? 0;

  /// Unread messages in every agency except the active one: the dot on the switcher.
  int get otherUnread {
    final active = session.candidate?.tenantSlug;
    var sum = 0;
    for (final e in _counts.entries) {
      if (e.key != active) sum += e.value;
    }
    return sum;
  }

  Future<void> refresh() async {
    if (_busy) return;
    final sessions = session.candidateSessions;
    if (sessions.length < 2) {
      reset();
      return;
    }
    _busy = true;
    try {
      await Future.wait([
        for (final s in sessions)
          () async {
            try {
              final count = await session.callAsCandidate(s.tenantSlug, (token) => api.unreadCount(bearer: token));
              _counts[s.tenantSlug] = count < 0 ? 0 : count;
            } catch (_) {
              // Keep the last known number for this agency.
            }
          }(),
      ]);
      _counts.removeWhere((slug, _) => !session.hasCandidateFor(slug));
      notifyListeners();
    } finally {
      _busy = false;
    }
  }

  /// Signing out forgets the counts of the previous person.
  void reset() {
    if (_counts.isEmpty) return;
    _counts.clear();
    notifyListeners();
  }
}
