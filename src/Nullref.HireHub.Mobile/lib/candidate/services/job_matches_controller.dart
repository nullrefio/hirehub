import 'package:flutter/foundation.dart';

import '../../core/util/load_status.dart';
import '../models/job_match_models.dart';
import 'candidate_api.dart';

/// The candidate's job matches: the first page loads with [load], further pages with [loadMore]. A
/// failed refresh keeps what is on screen (the screen shows a hint instead of an error page).
class JobMatchesController extends ChangeNotifier {
  JobMatchesController(this._api);

  final CandidateApi _api;

  LoadStatus status = LoadStatus.loading;
  String? error;
  String? refreshError;
  List<JobMatch> items = const [];
  bool hasMore = false;
  bool hasAvailability = true;
  bool loadingMore = false;
  int _page = 1;
  bool _disposed = false;

  Future<void> load() async {
    try {
      final page = await _api.jobMatches();
      items = page.items;
      hasMore = page.hasMore;
      hasAvailability = page.hasAvailability;
      _page = page.page;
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
    _changed();
  }

  Future<void> loadMore() async {
    if (loadingMore || !hasMore || status != LoadStatus.ready) return;
    loadingMore = true;
    _changed();
    try {
      final page = await _api.jobMatches(page: _page + 1);
      final known = items.map((i) => i.jobId).toSet();
      items = [...items, ...page.items.where((i) => !known.contains(i.jobId))];
      hasMore = page.hasMore;
      _page = page.page;
    } catch (e) {
      refreshError = errorText(e);
    }
    loadingMore = false;
    _changed();
  }

  /// "I'm interested" went through: the card shows it without waiting for a refresh.
  void markInterested(String jobId, String applicationId) {
    items = [for (final i in items) i.jobId == jobId ? i.asInterested(applicationId) : i];
    _changed();
  }

  /// The job is no longer open (404 on "I'm interested"): drop it from the list.
  void remove(String jobId) {
    items = items.where((i) => i.jobId != jobId).toList();
    _changed();
  }

  void _changed() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
