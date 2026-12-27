import 'package:flutter/foundation.dart';

import '../models/recruiter_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

class _StageList {
  _StageList(this.cards, this.page, this.hasMore);

  final List<TicketCard> cards;
  int page;
  bool hasMore;
  bool loadingMore = false;
}

/// The job board: one list of cards per stage (loaded on first view, kept in memory), counts per
/// stage, and optimistic moves.
///
/// Moving or rejecting removes the card at once and adjusts the counts; when the server refuses
/// (a blocked ticket, a rule, a lost connection) the card goes back where it was and the call
/// returns the reason, so the screen can show it with a Retry action (MOBILE-APP-PLAN.md 9).
class BoardController extends ChangeNotifier {
  BoardController({required this.api, required this.jobId});

  final RecruiterApi api;
  final String jobId;

  LoadStatus status = LoadStatus.loading;
  String? error;
  String jobTitle = '';
  List<StageCount> stages = const [];
  List<RejectReason> rejectReasons = const [];
  String? selectedStageId;

  /// The selected stage's first page is loading or failed (the stage list itself is shown).
  bool stageLoading = false;
  String? stageError;

  final Map<String, _StageList> _lists = {};
  final Map<String, int> _restored = {};

  /// How often a card was put back after a failed move. A restored card is a new widget (a
  /// swiped-away tile cannot be reused), so the screen adds this to the card's key.
  int restoredCount(String ticketId) => _restored[ticketId] ?? 0;

  List<TicketCard> get cards => List.unmodifiable(_lists[selectedStageId]?.cards ?? const <TicketCard>[]);
  bool get hasMore => _lists[selectedStageId]?.hasMore ?? false;
  bool get loadingMore => _lists[selectedStageId]?.loadingMore ?? false;

  StageCount? stageById(String id) {
    for (final s in stages) {
      if (s.stageId == id) return s;
    }
    return null;
  }

  /// The stage a right swipe advances to: the next one by order that is neither a rejection nor a
  /// withdrawal. Null at the end of the pipeline.
  StageCount? nextStageOf(String stageId) {
    final current = stageById(stageId);
    if (current == null) return null;
    final later = stages.where((s) => s.ordinal > current.ordinal && s.kind != StageKind.rejected && s.kind != StageKind.withdrawn).toList()
      ..sort((a, b) => a.ordinal.compareTo(b.ordinal));
    return later.isEmpty ? null : later.first;
  }

  void _apply(JobBoardPage page, {required bool replaceStages}) {
    jobTitle = page.jobTitle;
    rejectReasons = page.rejectReasons;
    if (replaceStages) stages = [...page.stages]..sort((a, b) => a.ordinal.compareTo(b.ordinal));
    _lists[page.selectedStageId] = _StageList([...page.cards], page.page, page.hasMore);
  }

  /// First load, and pull-to-refresh (reloads the selected stage and the counts).
  Future<void> load() async {
    final keep = selectedStageId;
    try {
      final page = await api.board(jobId, stageId: keep);
      _lists.clear();
      _apply(page, replaceStages: true);
      selectedStageId = page.selectedStageId;
      status = LoadStatus.ready;
      error = null;
      stageError = null;
    } catch (e) {
      if (status != LoadStatus.ready) {
        status = LoadStatus.error;
        error = errorMessage(e);
      } else {
        stageError = errorMessage(e);
      }
    }
    notifyListeners();
  }

  Future<void> select(String stageId) async {
    if (stageId == selectedStageId) return;
    selectedStageId = stageId;
    stageError = null;
    if (_lists.containsKey(stageId)) {
      notifyListeners();
      return;
    }
    stageLoading = true;
    notifyListeners();
    try {
      final page = await api.board(jobId, stageId: stageId);
      _apply(page, replaceStages: true);
    } catch (e) {
      if (selectedStageId == stageId) stageError = errorMessage(e);
    }
    if (selectedStageId == stageId) stageLoading = false;
    notifyListeners();
  }

  /// Retries the selected stage after an error.
  Future<void> retryStage() async {
    final id = selectedStageId;
    if (id == null) return;
    _lists.remove(id);
    selectedStageId = null;
    await select(id);
  }

  Future<void> loadMore() async {
    final id = selectedStageId;
    final list = id == null ? null : _lists[id];
    if (id == null || list == null || !list.hasMore || list.loadingMore) return;
    list.loadingMore = true;
    notifyListeners();
    try {
      final page = await api.board(jobId, stageId: id, page: list.page + 1);
      list.cards.addAll(page.cards.where((c) => !list.cards.any((x) => x.ticketId == c.ticketId)));
      list.page = page.page;
      list.hasMore = page.hasMore;
    } catch (_) {
      // The next scroll to the end tries again.
    }
    list.loadingMore = false;
    notifyListeners();
  }

  /// The board message for a failed call: the server's reason, or a connection hint.
  static String errorMessage(Object e) {
    return errorText(e);
  }

  /// Moves [card] to the next stage. Returns null on success, else the reason it did not happen.
  Future<String?> advance(TicketCard card) {
    final next = nextStageOf(card.stageId);
    if (next == null) return Future.value('${card.candidateName} is already at the last stage.');
    return moveTo(card, next.stageId);
  }

  /// Moves [card] to [stageId] (optimistic). Returns null on success, else the reason.
  Future<String?> moveTo(TicketCard card, String stageId, {String? note}) async {
    if (card.isBlocked) return card.blockedReason;
    final target = stageById(stageId);
    return _optimistic(
      card,
      targetStageId: stageId,
      targetIsRejectLike: false,
      call: () => api.move(card.ticketId, stageId: stageId, note: note),
      targetName: target?.name,
    );
  }

  /// Rejects [card] with [reason] (optimistic). Returns null on success, else the reason it failed.
  Future<String?> reject(TicketCard card, RejectReason reason, {String? note}) {
    if (card.isBlocked) return Future.value(card.blockedReason);
    final rejected = stages.where((s) => s.kind == StageKind.rejected).toList();
    return _optimistic(
      card,
      targetStageId: rejected.isEmpty ? null : rejected.first.stageId,
      targetIsRejectLike: true,
      call: () => api.reject(card.ticketId, outcomeReasonId: reason.id, note: note),
      targetName: rejected.isEmpty ? null : rejected.first.name,
    );
  }

  Future<String?> _optimistic(
    TicketCard card, {
    required String? targetStageId,
    required bool targetIsRejectLike,
    required Future<TicketCard> Function() call,
    String? targetName,
  }) async {
    final fromId = card.stageId;
    final list = _lists[fromId];
    final index = list?.cards.indexWhere((c) => c.ticketId == card.ticketId) ?? -1;
    if (list != null && index >= 0) list.cards.removeAt(index);
    _bump(fromId, -1);
    if (targetStageId != null) {
      _bump(targetStageId, 1);
      // That stage's cached list is out of date now; it reloads when it is opened again.
      _lists.remove(targetStageId);
    }
    notifyListeners();
    try {
      await call();
      return null;
    } catch (e) {
      final back = _lists[fromId];
      if (back != null && !back.cards.any((c) => c.ticketId == card.ticketId)) {
        back.cards.insert(index < 0 ? 0 : (index > back.cards.length ? back.cards.length : index), card);
        _restored[card.ticketId] = restoredCount(card.ticketId) + 1;
      }
      _bump(fromId, 1);
      if (targetStageId != null) _bump(targetStageId, -1);
      notifyListeners();
      return errorMessage(e);
    }
  }

  void _bump(String stageId, int delta) {
    stages = [for (final s in stages) s.stageId == stageId ? s.withCount(s.count + delta) : s];
  }
}
