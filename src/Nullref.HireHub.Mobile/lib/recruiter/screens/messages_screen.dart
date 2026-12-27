import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/workflow_models.dart';
import '../services/load_status.dart';
import '../services/messages_controller.dart';
import '../services/recruiter_api.dart';
import '../widgets/format.dart';

/// Recruiter "Messages" tab: my conversations with candidates, newest first, with the unread count
/// of each. Opening one marks it read; the tab badge follows.
class RecruiterMessagesScreen extends StatefulWidget {
  const RecruiterMessagesScreen({super.key});

  @override
  State<RecruiterMessagesScreen> createState() => _RecruiterMessagesScreenState();
}

class _RecruiterMessagesScreenState extends State<RecruiterMessagesScreen> with WidgetsBindingObserver {
  late final ConversationsController _controller =
      ConversationsController(api: context.read<RecruiterApi>(), badges: context.read<RecruiterBadges>())..load();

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

  Future<void> _open(ConversationSummary c) async {
    await context.push<void>(Routes.conversation(c.conversationId));
    if (mounted) await _controller.load();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: const HireHubAppBar(title: 'Messages'),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 6);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your messages.', onRetry: _controller.load);
            case LoadStatus.ready:
              return RefreshIndicator(
                onRefresh: _controller.load,
                child: _controller.items.isEmpty
                    ? ListView(
                        physics: const AlwaysScrollableScrollPhysics(),
                        children: const [
                          SizedBox(
                            height: 420,
                            child: EmptyState(
                              icon: Icons.chat_bubble_outline_rounded,
                              title: 'No conversations yet',
                              message: 'Message a candidate from their card and the conversation will show up here.',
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
                            if (i == 0) return const Align(alignment: Alignment.centerLeft, child: StatusChip(label: 'Could not refresh. Showing the last update.', tone: StatusTone.warning, icon: Icons.cloud_off_rounded));
                            i -= 1;
                          }
                          final c = _controller.items[i];
                          return _ConversationTile(item: c, onTap: () => _open(c));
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
    final subtitle = [if (item.jobTitle != null) item.jobTitle!, item.subject].where((s) => s.isNotEmpty).toSet().join('  ·  ');
    return Card(
      key: Key('conversation-${item.conversationId}'),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Semantics(
          button: true,
          label: '${item.otherNames}${unread ? ', ${item.unreadCount} unread' : ''}. ${item.lastMessagePreview ?? subtitle}. ${relativeTime(item.lastMessageAt)}',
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
                      Text(item.otherNames, style: unread ? text.titleSmall : text.bodyLarge, maxLines: 1, overflow: TextOverflow.ellipsis),
                      if (subtitle.isNotEmpty) Text(subtitle, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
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
