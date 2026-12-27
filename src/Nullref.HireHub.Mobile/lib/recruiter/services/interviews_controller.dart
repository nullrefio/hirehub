import 'package:flutter/foundation.dart';

import '../models/workflow_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// Loads `GET recruiter/interviews` for today and the next [days] days.
class InterviewsController extends ChangeNotifier {
  InterviewsController({required this.api, this.days = 7, DateTime Function()? clock}) : _clock = clock ?? DateTime.now;

  final RecruiterApi api;
  final int days;
  final DateTime Function() _clock;

  LoadStatus status = LoadStatus.loading;
  String? error;
  String? refreshError;
  RecruiterInterviews? data;

  Future<void> load() async {
    final now = _clock();
    final start = DateTime(now.year, now.month, now.day);
    try {
      data = await api.interviews(from: start, to: DateTime(start.year, start.month, start.day + days));
      status = LoadStatus.ready;
      error = null;
      refreshError = null;
    } catch (e) {
      if (data == null) {
        status = LoadStatus.error;
        error = errorText(e);
      } else {
        refreshError = errorText(e);
      }
    }
    notifyListeners();
  }

  /// The interviews of the window grouped by local calendar day, in time order.
  List<MapEntry<DateTime, List<RecruiterInterview>>> get byDay {
    final groups = <DateTime, List<RecruiterInterview>>{};
    for (final i in data?.items ?? const <RecruiterInterview>[]) {
      final d = i.scheduledStart.toLocal();
      groups.putIfAbsent(DateTime(d.year, d.month, d.day), () => []).add(i);
    }
    return groups.entries.toList()..sort((a, b) => a.key.compareTo(b.key));
  }
}
