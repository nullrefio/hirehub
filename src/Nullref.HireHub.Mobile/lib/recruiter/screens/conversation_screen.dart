import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../core/widgets/state_views.dart';
import '../models/workflow_models.dart';
import '../services/load_status.dart';
import '../services/messages_controller.dart';
import '../services/recruiter_api.dart';
import '../widgets/format.dart';

/// One conversation with a candidate: the thread (oldest at the top, the newest at the bottom), a
/// reply box, and the candidate card one tap away. Opening marks the thread read.
class RecruiterConversationScreen extends StatefulWidget {
  const RecruiterConversationScreen({super.key, required this.conversationId});

  final String conversationId;

  @override
  State<RecruiterConversationScreen> createState() => _RecruiterConversationScreenState();
}

class _RecruiterConversationScreenState extends State<RecruiterConversationScreen> {
  late final ThreadController _controller =
      ThreadController(api: context.read<RecruiterApi>(), conversationId: widget.conversationId, badges: context.read<RecruiterBadges>())..load();
  final _reply = TextEditingController();
  final _scroll = ScrollController();

  @override
  void dispose() {
    _controller.dispose();
    _reply.dispose();
    _scroll.dispose();
    super.dispose();
  }

  void _send() {
    final body = _reply.text.trim();
    if (body.isEmpty) return;
    _reply.clear();
    _controller.send(body);
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final summary = _controller.summary;
        final candidateId = summary?.participants.where((p) => p.candidateId != null).map((p) => p.candidateId).firstOrNull;
        return Scaffold(
          appBar: AppBar(
            title: Text(summary?.otherNames ?? 'Conversation', overflow: TextOverflow.ellipsis),
            actions: [
              if (candidateId != null)
                IconButton(
                  key: const Key('conversation-open-candidate'),
                  tooltip: 'Open the candidate',
                  icon: const Icon(Icons.person_outline_rounded),
                  onPressed: () => context.push(Routes.candidateCard(candidateId)),
                ),
            ],
          ),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 4),
            LoadStatus.error => ErrorState(message: _controller.error ?? 'We could not load this conversation.', onRetry: _controller.load),
            LoadStatus.ready => Column(
                children: [
                  Expanded(child: _Thread(controller: _controller, scroll: _scroll)),
                  _Composer(controller: _reply, onSend: _send),
                ],
              ),
          },
        );
      },
    );
  }
}

class _Thread extends StatelessWidget {
  const _Thread({required this.controller, required this.scroll});

  final ThreadController controller;
  final ScrollController scroll;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final messages = controller.messages;
    if (messages.isEmpty) {
      return const EmptyState(icon: Icons.chat_bubble_outline_rounded, title: 'No messages yet', message: 'Write the first message below.');
    }
    // Reversed so the newest message sits at the bottom, next to the reply box.
    final reversed = messages.reversed.toList();
    return ListView.builder(
      controller: scroll,
      reverse: true,
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.md, AppSpacing.gutter, AppSpacing.md),
      itemCount: reversed.length,
      itemBuilder: (context, i) {
        final m = reversed[i];
        // `i + 1` is the message before this one in time.
        final before = i + 1 < reversed.length ? reversed[i + 1] : null;
        final showName = !m.isMine && (before == null || before.isMine || before.senderName != m.senderName);
        return Padding(
          padding: EdgeInsets.only(top: before != null && before.isMine == m.isMine ? 4 : AppSpacing.md),
          child: _Bubble(
            key: Key('message-${m.messageId}'),
            message: m,
            showName: showName,
            onRetry: () => controller.retry(m.messageId),
            onDiscard: () => controller.discard(m.messageId),
            faint: t.textFaint,
          ),
        );
      },
    );
  }
}

class _Bubble extends StatelessWidget {
  const _Bubble({super.key, required this.message, required this.showName, required this.onRetry, required this.onDiscard, required this.faint});

  final ChatMessage message;
  final bool showName;
  final VoidCallback onRetry;
  final VoidCallback onDiscard;
  final Color faint;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final mine = message.isMine;
    final background = mine ? t.primary : t.bgElevated;
    final foreground = mine ? t.onPrimary : t.text;
    return Align(
      alignment: mine ? Alignment.centerRight : Alignment.centerLeft,
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * 0.8),
        child: Column(
          crossAxisAlignment: mine ? CrossAxisAlignment.end : CrossAxisAlignment.start,
          children: [
            if (showName) Padding(padding: const EdgeInsets.only(left: 4, bottom: 2), child: Text(message.senderName, style: text.labelSmall?.copyWith(color: t.textMuted))),
            Semantics(
              label: '${mine ? 'You' : message.senderName}: ${message.body}. ${message.failed ? 'Not sent.' : message.pending ? 'Sending.' : relativeTime(message.sentAt)}',
              excludeSemantics: true,
              child: DecoratedBox(
                decoration: BoxDecoration(
                  color: background,
                  borderRadius: BorderRadius.only(
                    topLeft: const Radius.circular(AppRadius.lg),
                    topRight: const Radius.circular(AppRadius.lg),
                    bottomLeft: Radius.circular(mine ? AppRadius.lg : 4),
                    bottomRight: Radius.circular(mine ? 4 : AppRadius.lg),
                  ),
                ),
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: AppSpacing.md, vertical: 10),
                  child: Opacity(opacity: message.pending ? 0.7 : 1, child: Text(message.body, style: text.bodyMedium?.copyWith(color: foreground))),
                ),
              ),
            ),
            Padding(
              padding: const EdgeInsets.only(top: 2, left: 4, right: 4),
              child: message.failed
                  ? Wrap(
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        Icon(Icons.error_outline_rounded, size: 14, color: t.danger),
                        const SizedBox(width: 4),
                        Text('Not sent', style: text.labelSmall?.copyWith(color: t.danger)),
                        TextButton(key: Key('retry-${message.messageId}'), onPressed: onRetry, child: const Text('Retry')),
                        TextButton(key: Key('discard-${message.messageId}'), onPressed: onDiscard, child: const Text('Discard')),
                      ],
                    )
                  : Text(message.pending ? 'Sending...' : relativeTime(message.sentAt), style: text.labelSmall?.copyWith(color: faint)),
            ),
          ],
        ),
      ),
    );
  }
}

class _Composer extends StatelessWidget {
  const _Composer({required this.controller, required this.onSend});

  final TextEditingController controller;
  final VoidCallback onSend;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return DecoratedBox(
      decoration: BoxDecoration(color: t.surface, border: Border(top: BorderSide(color: t.border))),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.sm, AppSpacing.sm),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.end,
            children: [
              Expanded(
                child: TextField(
                  key: const Key('reply-field'),
                  controller: controller,
                  minLines: 1,
                  maxLines: 5,
                  textCapitalization: TextCapitalization.sentences,
                  decoration: const InputDecoration(hintText: 'Write a reply', isDense: true),
                ),
              ),
              const SizedBox(width: AppSpacing.xs),
              ValueListenableBuilder<TextEditingValue>(
                valueListenable: controller,
                builder: (context, value, _) => IconButton.filled(
                  key: const Key('reply-send'),
                  tooltip: 'Send reply',
                  constraints: const BoxConstraints(minWidth: AppSpacing.touchTarget, minHeight: AppSpacing.touchTarget),
                  onPressed: value.text.trim().isEmpty ? null : onSend,
                  icon: const Icon(Icons.send_rounded),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
