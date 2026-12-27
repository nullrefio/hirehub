import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/format.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/candidate_models.dart';
import '../services/candidate_api.dart';
import '../services/messages_controller.dart';
import '../widgets/candidate_widgets.dart';

/// Candidate "Messages" tab: conversations with the agency's recruiters, newest first, with the
/// unread count of each, and "New message" about one of your applications.
class CandidateMessagesScreen extends StatefulWidget {
  const CandidateMessagesScreen({super.key});

  @override
  State<CandidateMessagesScreen> createState() => _CandidateMessagesScreenState();
}

class _CandidateMessagesScreenState extends State<CandidateMessagesScreen> with WidgetsBindingObserver {
  late final ConversationsController _controller =
      ConversationsController(api: context.read<CandidateApi>(), badges: context.read<CandidateBadges>())..load();

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) _controller.load();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _controller.dispose();
    super.dispose();
  }

  Future<void> _open(String location) async {
    await context.push<void>(location);
    if (mounted) await _controller.load();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: HireHubAppBar(
        title: 'Messages',
        actions: [
          IconButton(
            key: const Key('new-message'),
            tooltip: 'New message',
            constraints: const BoxConstraints(minWidth: AppSpacing.touchTarget, minHeight: AppSpacing.touchTarget),
            icon: const Icon(Icons.edit_square),
            onPressed: () => _open(Routes.compose()),
          ),
        ],
      ),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 5);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your messages.', onRetry: _controller.load);
            case LoadStatus.ready:
              return RefreshIndicator(
                onRefresh: _controller.load,
                child: _controller.items.isEmpty
                    ? ListView(
                        physics: const AlwaysScrollableScrollPhysics(),
                        children: [
                          SizedBox(
                            height: 420,
                            child: EmptyState(
                              icon: Icons.chat_bubble_outline_rounded,
                              title: 'No messages yet',
                              message: 'Your recruiter can message you here, and you can message them about an application.',
                              actionLabel: 'New message',
                              onAction: () => _open(Routes.compose()),
                            ),
                          ),
                        ],
                      )
                    : ListView.separated(
                        physics: const AlwaysScrollableScrollPhysics(),
                        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                        itemCount: _controller.items.length + (_controller.refreshError != null ? 1 : 0),
                        separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.sm),
                        itemBuilder: (context, i) {
                          if (_controller.refreshError != null) {
                            if (i == 0) return const RefreshFailedHint();
                            i -= 1;
                          }
                          final c = _controller.items[i];
                          return _ConversationTile(item: c, onTap: () => _open(Routes.candidateConversationOf(c.conversationId)));
                        },
                      ),
              );
          }
        },
      ),
    );
  }
}

class _ConversationTile extends StatelessWidget {
  const _ConversationTile({required this.item, required this.onTap});

  final ConversationSummary item;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final unread = item.unreadCount > 0;
    return Card(
      key: Key('conversation-${item.conversationId}'),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Semantics(
          button: true,
          label: '${item.title}, with ${item.otherNames}${unread ? ', ${item.unreadCount} unread' : ''}. ${item.lastMessagePreview ?? ''}. ${relativeTime(item.lastMessageAt)}',
          excludeSemantics: true,
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              children: [
                Avatar(name: item.otherNames, size: 44),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(item.title, style: unread ? text.titleSmall : text.bodyLarge, maxLines: 1, overflow: TextOverflow.ellipsis),
                      Text(item.otherNames, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                      if (item.lastMessagePreview != null)
                        Text(
                          item.lastMessagePreview!,
                          style: text.bodyMedium?.copyWith(color: unread ? t.text : t.textMuted, fontWeight: unread ? FontWeight.w600 : null),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                        ),
                    ],
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    Text(relativeTime(item.lastMessageAt), style: text.bodySmall?.copyWith(color: t.textFaint)),
                    if (unread) ...[const SizedBox(height: 6), StatusChip(label: '${item.unreadCount}', tone: StatusTone.brand)],
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
