import 'package:flutter/foundation.dart';

/// A candidate the recruiter opened lately.
class RecentCandidate {
  const RecentCandidate({required this.id, required this.name, this.subtitle});

  final String id;
  final String name;
  final String? subtitle;
}

/// "Recently viewed" candidates, newest first. In memory only: nothing about candidates is
/// written to the device (MOBILE-APP-PLAN.md section 8), so it starts empty on every launch.
class RecentlyViewedCandidates extends ChangeNotifier {
  RecentlyViewedCandidates({this.capacity = 10});

  final int capacity;
  final List<RecentCandidate> _items = [];

  List<RecentCandidate> get items => List.unmodifiable(_items);

  void add(RecentCandidate candidate) {
    _items.removeWhere((c) => c.id == candidate.id);
    _items.insert(0, candidate);
    if (_items.length > capacity) _items.removeRange(capacity, _items.length);
    notifyListeners();
  }

  void clear() {
    if (_items.isEmpty) return;
    _items.clear();
    notifyListeners();
  }
}
