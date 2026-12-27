import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../core/api/api_exception.dart';
import '../models/workflow_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// Where the draft stands against the server.
enum SaveState { idle, dirty, saving, saved, failed }

/// The scorecard form of one interview: ratings per attribute, answers, an overall recommendation
/// and notes. Every edit schedules an autosave of the draft ([autosaveDelay] after the last edit);
/// leaving the screen or submitting flushes it first. Submitting needs an overall recommendation.
class ScorecardController extends ChangeNotifier {
  ScorecardController({required this.api, required this.panelId, this.autosaveDelay = const Duration(seconds: 2)});

  final RecruiterApi api;
  final String panelId;
  final Duration autosaveDelay;

  LoadStatus status = LoadStatus.loading;
  String? error;
  ScorecardForm? form;

  final Map<String, ScorecardRating> ratings = {};
  final Map<String, String> answers = {};
  ScorecardRating? overall;
  String notes = '';

  bool submitted = false;
  bool submitting = false;
  SaveState saveState = SaveState.idle;
  String? saveError;
  Timer? _timer;
  Future<void>? _saving;
  bool _disposed = false;

  Future<void> load() async {
    status = LoadStatus.loading;
    notifyListeners();
    try {
      final f = await api.scorecard(panelId);
      form = f;
      _apply(f.submission);
      status = LoadStatus.ready;
      error = null;
    } catch (e) {
      status = LoadStatus.error;
      error = errorText(e);
    }
    notifyListeners();
  }

  void _apply(ScorecardSubmission? s) {
    ratings
      ..clear()
      ..addAll(s?.ratings ?? const {});
    answers
      ..clear()
      ..addAll(s?.answers ?? const {});
    overall = s?.overall;
    notes = s?.generalNotes ?? '';
    submitted = s?.submitted ?? false;
    saveState = s == null ? SaveState.idle : SaveState.saved;
  }

  /// Tapping the chosen rating again clears it.
  void setRating(String attributeId, ScorecardRating rating) {
    if (submitted) return;
    if (ratings[attributeId] == rating) {
      ratings.remove(attributeId);
    } else {
      ratings[attributeId] = rating;
    }
    _edited();
  }

  void setOverall(ScorecardRating rating) {
    if (submitted) return;
    overall = overall == rating ? null : rating;
    _edited();
  }

  void setNotes(String value) {
    if (submitted || value == notes) return;
    notes = value;
    _edited(rebuild: false);
  }

  void setAnswer(String questionId, String value) {
    if (submitted) return;
    if ((answers[questionId] ?? '') == value) return;
    if (value.trim().isEmpty) {
      answers.remove(questionId);
    } else {
      answers[questionId] = value;
    }
    _edited(rebuild: false);
  }

  void _edited({bool rebuild = true}) {
    saveState = SaveState.dirty;
    saveError = null;
    _timer?.cancel();
    _timer = Timer(autosaveDelay, () => unawaited(flush()));
    if (rebuild) notifyListeners();
  }

  bool get hasUnsavedChanges => saveState == SaveState.dirty || saveState == SaveState.failed || saveState == SaveState.saving;

  /// Saves the draft now when there is something unsaved. Returns false when the save failed.
  Future<bool> flush() async {
    _timer?.cancel();
    while (_saving != null) {
      await _saving;
    }
    if (submitted || (saveState != SaveState.dirty && saveState != SaveState.failed)) return saveState != SaveState.failed;
    final run = _save();
    _saving = run;
    await run;
    _saving = null;
    return saveState != SaveState.failed;
  }

  Future<void> _save() async {
    saveState = SaveState.saving;
    saveError = null;
    _notify();
    // Edits made while the request is in flight mark the draft dirty again; remember the count.
    final sentRatings = Map<String, ScorecardRating>.of(ratings);
    final sentAnswers = Map<String, String>.of(answers);
    final sentOverall = overall;
    final sentNotes = notes;
    try {
      await api.saveScorecard(panelId, overall: sentOverall, notes: sentNotes.trim().isEmpty ? null : sentNotes, ratings: sentRatings, answers: sentAnswers);
      final changed = !mapEquals(sentRatings, ratings) || !mapEquals(sentAnswers, answers) || sentOverall != overall || sentNotes != notes;
      saveState = changed ? SaveState.dirty : SaveState.saved;
      if (changed) _timer = Timer(autosaveDelay, () => unawaited(flush()));
    } catch (e) {
      if (e is ApiException && e.status == 409) {
        submitted = true;
        saveState = SaveState.saved;
        saveError = errorText(e);
      } else {
        saveState = SaveState.failed;
        saveError = errorText(e);
      }
    }
    _notify();
  }

  /// Submits the scorecard (saving the draft first). Returns null on success or the message to show.
  Future<String?> submit() async {
    if (submitted || submitting) return null;
    if (overall == null) return 'Choose an overall recommendation before submitting.';
    submitting = true;
    notifyListeners();
    try {
      if (!await flush()) {
        return saveError ?? 'The draft could not be saved.';
      }
      if (submitted) return null;
      await api.submitScorecard(panelId);
      submitted = true;
      saveState = SaveState.saved;
      return null;
    } catch (e) {
      if (e is ApiException && e.status == 409) {
        submitted = true;
        return null;
      }
      return errorText(e);
    } finally {
      submitting = false;
      _notify();
    }
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _timer?.cancel();
    super.dispose();
  }
}
