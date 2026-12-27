import 'package:flutter/foundation.dart';

import '../models/workflow_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// The unread count behind the Messages tab badge. Refreshed when the shell opens, when the app
/// returns to the foreground and after a conversation is read; a failure keeps the last count.
class RecruiterBadges extends ChangeNotifier {
  RecruiterBadges(this._api);

  final RecruiterApi _api;
  int unreadMessages = 0;
  bool _busy = false;

  Future<void> refresh() async {
    if (_busy) return;
    _busy = true;
    try {
      final count = await _api.unreadMessageCount();
      if (count != unreadMessages) {
        unreadMessages = count;
        notifyListeners();
      }
    } catch (_) {
      // The badge is a hint; the screens show real errors.
    } finally {
      _busy = false;
    }
  }

  void setUnread(int count) {
    final value = count < 0 ? 0 : count;
    if (value == unreadMessages) return;
    unreadMessages = value;
    notifyListeners();
  }

  /// Signing out forgets the count of the previous person.
  void reset() => setUnread(0);
}

/// The conversation list: most recent first, with the unread count of each.
class ConversationsController extends ChangeNotifier {
  ConversationsController({required this.api, required this.badges});

  final RecruiterApi api;
  final RecruiterBadges badges;

  LoadStatus status = LoadStatus.loading;
  String? error;
  String? refreshError;
  List<ConversationSummary> items = [];

  Future<void> load() async {
    try {
      final list = await api.conversations();
      items = [...list]..sort((a, b) => b.lastMessageAt.compareTo(a.lastMessageAt));
      status = LoadStatus.ready;
      error = null;
      refreshError = null;
      badges.setUnread(items.fold<int>(0, (sum, c) => sum + c.unreadCount));
    } catch (e) {
      if (status == LoadStatus.ready) {
        refreshError = errorText(e);
      } else {
        status = LoadStatus.error;
        error = errorText(e);
      }
    }
    notifyListeners();
  }
}

/// One conversation: the thread, marked read on open, with optimistic replies. A reply shows at
/// once as pending; when the server refuses it stays in the thread marked failed, with Retry and
/// Discard (nothing a person typed is dropped silently).
class ThreadController extends ChangeNotifier {
  ThreadController({required this.api, required this.conversationId, required this.badges});

  final RecruiterApi api;
  final String conversationId;
  final RecruiterBadges badges;

  LoadStatus status = LoadStatus.loading;
  String? error;
  ConversationSummary? summary;
  List<ChatMessage> messages = [];
  int _localSeq = 0;
  bool _disposed = false;

  Future<void> load() async {
    try {
      final thread = await api.conversation(conversationId);
      summary = thread.summary;
      final local = messages.where((m) => m.pending || m.failed).toList();
      messages = [...thread.messages]..sort((a, b) => a.sentAt.compareTo(b.sentAt));
      messages.addAll(local);
      status = LoadStatus.ready;
      error = null;
      _notify();
      await _markRead();
    } catch (e) {
      if (status != LoadStatus.ready) {
        status = LoadStatus.error;
        error = errorText(e);
        _notify();
      }
    }
  }

  Future<void> _markRead() async {
    try {
      await api.markConversationRead(conversationId);
    } catch (_) {
      return;
    }
    await badges.refresh();
  }

  /// Sends [body] as a reply. Returns when the server answered (success or failure is in the thread).
  Future<void> send(String body) async {
    final text = body.trim();
    if (text.isEmpty) return;
    final temp = ChatMessage(messageId: 'local-${++_localSeq}', senderName: 'You', body: text, sentAt: DateTime.now(), isMine: true, pending: true);
    messages = [...messages, temp];
    _notify();
    await _deliver(temp);
  }

  Future<void> retry(String localId) async {
    final index = messages.indexWhere((m) => m.messageId == localId);
    if (index < 0) return;
    final again = messages[index].copyWith(pending: true, failed: false);
    messages = [...messages]..[index] = again;
    _notify();
    await _deliver(again);
  }

  void discard(String localId) {
    messages = messages.where((m) => m.messageId != localId).toList();
    _notify();
  }

  Future<void> _deliver(ChatMessage temp) async {
    try {
      final saved = await api.reply(conversationId, temp.body);
      final index = messages.indexWhere((m) => m.messageId == temp.messageId);
      if (index >= 0) messages = [...messages]..[index] = saved;
    } catch (_) {
      final index = messages.indexWhere((m) => m.messageId == temp.messageId);
      if (index >= 0) messages = [...messages]..[index] = temp.copyWith(pending: false, failed: true);
    }
    _notify();
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
