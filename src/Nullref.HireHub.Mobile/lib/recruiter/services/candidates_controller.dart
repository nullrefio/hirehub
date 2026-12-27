import 'dart:async';

import 'package:flutter/foundation.dart';

import '../models/recruiter_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// The Candidates tab: the search box (`q`, debounced) over `GET recruiter/candidates`, 25 a page.
class CandidatesController extends ChangeNotifier {
  CandidatesController({required this.api, this.debounce = const Duration(milliseconds: 350)});

  final RecruiterApi api;
  final Duration debounce;

  String query = '';
  LoadStatus status = LoadStatus.loading;
  String? error;
  List<CandidateListItem> items = const [];
  bool hasMore = false;
  bool loadingMore = false;
  int _page = 1;
  int _generation = 0;
  Timer? _timer;

  bool get isSearching => query.trim().isNotEmpty;

  /// Called on every keystroke; the search runs once typing pauses.
  void onQueryChanged(String value) {
    final trimmed = value.trim();
    if (trimmed == query) return;
    query = trimmed;
    _timer?.cancel();
    _timer = Timer(debounce, load);
  }

  /// Runs the search now (first load, pull-to-refresh, Try again).
  Future<void> load() async {
    _timer?.cancel();
    final generation = ++_generation;
    final q = query;
    if (items.isEmpty) {
      status = LoadStatus.loading;
      notifyListeners();
    }
    try {
      final page = await api.candidates(q: q, page: 1);
      if (generation != _generation) return;
      items = page.items;
      hasMore = page.hasMore;
      _page = 1;
      status = LoadStatus.ready;
      error = null;
    } catch (e) {
      if (generation != _generation) return;
      status = LoadStatus.error;
      error = errorText(e);
    }
    notifyListeners();
  }

  Future<void> loadMore() async {
    if (!hasMore || loadingMore || status != LoadStatus.ready) return;
    final generation = _generation;
    loadingMore = true;
    notifyListeners();
    try {
      final page = await api.candidates(q: query, page: _page + 1);
      if (generation == _generation) {
        items = [...items, ...page.items.where((n) => !items.any((o) => o.id == n.id))];
        hasMore = page.hasMore;
        _page = page.page;
      }
    } catch (_) {
      // The next scroll to the end tries again.
    }
    loadingMore = false;
    notifyListeners();
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }
}
