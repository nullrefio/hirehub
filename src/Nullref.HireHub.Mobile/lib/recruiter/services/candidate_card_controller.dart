import 'package:flutter/foundation.dart';

import '../models/recruiter_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// One candidate card: the aggregate, the merged timeline (paged) and the write actions, which are
/// optimistic: the note or log entry shows at once, and on failure it is taken back and the call
/// returns the reason so the screen can offer Retry.
class CandidateCardController extends ChangeNotifier {
  CandidateCardController({required this.api, required this.candidateId, this.authorName = 'You'});

  final RecruiterApi api;
  final String candidateId;
  final String authorName;

  LoadStatus status = LoadStatus.loading;
  String? error;
  CandidateCard? card;

  List<TimelineItem> timeline = const [];
  bool timelineHasMore = false;
  bool timelineLoading = false;
  String? timelineError;
  int _timelinePage = 0;
  int _pending = 0;

  Future<void> load() async {
    final timelineFuture = _loadTimelinePage(1, quiet: true);
    try {
      card = await api.candidate(candidateId);
      status = LoadStatus.ready;
      error = null;
    } catch (e) {
      if (card == null) {
        status = LoadStatus.error;
        error = errorText(e);
      }
    }
    notifyListeners();
    await timelineFuture;
  }

  Future<void> loadMoreTimeline() async {
    if (!timelineHasMore || timelineLoading) return;
    await _loadTimelinePage(_timelinePage + 1);
  }

  Future<void> _loadTimelinePage(int page, {bool quiet = false}) async {
    timelineLoading = true;
    timelineError = null;
    if (!quiet) notifyListeners();
    try {
      final result = await api.timeline(candidateId, page: page);
      timeline = page == 1 ? result.items : [...timeline, ...result.items];
      timelineHasMore = result.hasMore;
      _timelinePage = result.page;
    } catch (e) {
      timelineError = errorText(e);
    }
    timelineLoading = false;
    notifyListeners();
  }

  /// Adds a note. Returns null on success, else the reason it failed (the note is taken back).
  Future<String?> addNote(String body, {bool voice = false}) {
    return _write(
      pendingNote: RecruiterNote(id: _tempId(), kind: voice ? NoteKind.voiceNote : NoteKind.note, body: body, authorUserId: '', authorName: authorName, createdAt: DateTime.now()),
      pendingTimeline: TimelineItem(
        kind: voice ? TimelineKind.voiceNote : TimelineKind.note,
        occurredAt: DateTime.now(),
        title: voice ? 'Voice note' : 'Note',
        detail: body,
        actorName: authorName,
      ),
      call: () => api.addNote(candidateId, body, voice: voice),
    );
  }

  /// Logs a call or text with its outcome. Returns null on success, else the reason it failed.
  Future<String?> logContact({required NoteKind kind, required ContactOutcome outcome, String? note}) {
    final label = kind == NoteKind.text ? 'Text' : 'Call';
    return _write(
      pendingNote: RecruiterNote(
        id: _tempId(),
        kind: kind,
        body: note ?? '',
        outcome: outcome,
        authorUserId: '',
        authorName: authorName,
        createdAt: DateTime.now(),
      ),
      pendingTimeline: TimelineItem(
        kind: kind == NoteKind.text ? TimelineKind.text : TimelineKind.call,
        occurredAt: DateTime.now(),
        title: '$label logged',
        detail: note,
        actorName: authorName,
        outcome: outcome,
      ),
      call: () => api.logContact(candidateId, kind: kind, outcome: outcome, note: note),
    );
  }

  String _tempId() => 'pending-${_pending++}';

  Future<String?> _write({
    required RecruiterNote pendingNote,
    required TimelineItem pendingTimeline,
    required Future<RecruiterNote> Function() call,
  }) async {
    final before = card;
    if (before != null) {
      card = before.copyWith(
        notes: [pendingNote, ...before.notes],
        notesTotal: before.notesTotal + 1,
        lastContactAt: pendingNote.kind == NoteKind.note ? null : pendingNote.createdAt,
      );
    }
    timeline = [pendingTimeline, ...timeline];
    notifyListeners();
    try {
      final saved = await call();
      final current = card;
      if (current != null) {
        card = current.copyWith(notes: [for (final n in current.notes) n.id == pendingNote.id ? saved : n]);
      }
      notifyListeners();
      return null;
    } catch (e) {
      final current = card;
      if (current != null) {
        card = current.copyWith(notes: current.notes.where((n) => n.id != pendingNote.id).toList(), notesTotal: current.notesTotal - 1);
      }
      timeline = timeline.where((t) => !identical(t, pendingTimeline)).toList();
      notifyListeners();
      return errorText(e);
    }
  }
}
