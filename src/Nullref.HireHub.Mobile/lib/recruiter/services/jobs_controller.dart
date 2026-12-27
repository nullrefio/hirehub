import 'package:flutter/foundation.dart';

import '../models/recruiter_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// The Pipeline tab: my open jobs with their stage counts.
class JobsController extends ChangeNotifier {
  JobsController({required this.api});

  final RecruiterApi api;

  LoadStatus status = LoadStatus.loading;
  List<RecruiterJob> jobs = const [];
  String? error;

  Future<void> load() async {
    try {
      jobs = await api.jobs();
      status = LoadStatus.ready;
      error = null;
    } catch (e) {
      if (jobs.isEmpty) {
        status = LoadStatus.error;
        error = errorText(e);
      }
    }
    notifyListeners();
  }
}
