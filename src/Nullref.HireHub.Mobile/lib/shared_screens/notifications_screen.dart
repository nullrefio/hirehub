import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../app/routing/navigation_coordinator.dart';
import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/models/notification_models.dart';
import '../core/services/notification_api.dart';
import '../core/widgets/state_views.dart';

/// The icon of each notification type in the inbox.
IconData notificationIcon(NotificationType type) => switch (type) {
      NotificationType.newApplicant => Icons.person_add_alt_1_rounded,
      NotificationType.candidateMessage || NotificationType.newMessage => Icons.chat_bubble_outline_rounded,
      NotificationType.approvalNeeded => Icons.verified_outlined,
      NotificationType.scorecardDue => Icons.rate_review_outlined,
      NotificationType.stageStalled => Icons.hourglass_bottom_rounded,
      NotificationType.interviewSoon || NotificationType.interviewInvite || NotificationType.interviewReminder => Icons.event_rounded,
      NotificationType.candidateActionDone || NotificationType.statusChanged => Icons.check_circle_outline_rounded,
      NotificationType.offerReceived => Icons.workspace_premium_outlined,
      NotificationType.documentReviewed || NotificationType.documentExpiring || NotificationType.credentialsExpiring => Icons.description_outlined,
      NotificationType.jobMatches => Icons.work_outline_rounded,
      NotificationType.availabilityCheck => Icons.event_available_outlined,
      NotificationType.referralUpdate => Icons.group_add_outlined,
      NotificationType.unknown => Icons.notifications_rounded,
    };

/// The notification inbox (either side): newest first, unread marked, paged, a tap marks it read
/// and opens its target (a push tap lands on the same screens).
class NotificationsScreen extends StatefulWidget {
  const NotificationsScreen({super.key});

  @override
  State<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends State<NotificationsScreen> {
  late final NotificationApi _api = context.read<NotificationApi>();
  final List<NotificationItem> _items = [];
  bool _loading = true;
  bool _failed = false;
  bool _hasMore = false;
  bool _loadingMore = false;
  int _page = 1;
  int _unread = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final inbox = await _api.inbox();
      if (!mounted) return;
      setState(() {
        _items
          ..clear()
          ..addAll(inbox.items);
        _hasMore = inbox.hasMore;
        _page = inbox.page;
        _unread = inbox.unreadCount;
        _loading = false;
        _failed = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _loading = false;
        _failed = _items.isEmpty;
      });
    }
  }

  Future<void> _loadMore() async {
    if (_loadingMore || !_hasMore) return;
    setState(() => _loadingMore = true);
    try {
      final inbox = await _api.inbox(page: _page + 1);
      if (!mounted) return;
      setState(() {
        _items.addAll(inbox.items.where((n) => !_items.any((o) => o.id == n.id)));
        _hasMore = inbox.hasMore;
        _page = inbox.page;
      });
    } catch (_) {
      // The next scroll to the end tries again.
    }
    if (mounted) setState(() => _loadingMore = false);
  }

  Future<void> _markAll() async {
    try {
      await _api.markAllRead();
      await _load();
    } catch (_) {
      if (mounted) ScaffoldMessenger.maybeOf(context)?.showSnackBar(const SnackBar(content: Text('Could not mark them as read. Try again.')));
    }
  }

  Future<void> _open(int index) async {
    final n = _items[index];
    final coordinator = context.read<NavigationCoordinator>();
    if (!n.isRead) {
      setState(() {
        _items[index] = NotificationItem(id: n.id, type: n.type, title: n.title, body: n.body, data: n.data, createdAt: n.createdAt, readAt: DateTime.now());
        _unread = _unread > 0 ? _unread - 1 : 0;
      });
      _api.markRead(n.id).catchError((_) {});
    }
    if (n.route != null) await coordinator.openNotificationRoute(n.route!);
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(
        title: const Text('Notifications'),
        actions: [
          IconButton(
            key: const Key('open-preferences'),
            tooltip: 'Notification preferences',
            icon: const Icon(Icons.tune_rounded),
            onPressed: () => context.push(Routes.notificationPreferences),
          ),
          TextButton(key: const Key('mark-all-read'), onPressed: _unread == 0 ? null : _markAll, child: const Text('Mark all read')),
        ],
      ),
      body: _loading
          ? const SkeletonList()
          : _failed
              ? ErrorState(message: 'We could not load your notifications.', onRetry: () {
                  setState(() => _loading = true);
                  _load();
                })
              : _items.isEmpty
                  ? const EmptyState(
                      icon: Icons.notifications_none_rounded,
                      title: 'Nothing yet',
                      message: 'Updates about your hiring activity will appear here.',
                    )
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: ListView.separated(
                        physics: const AlwaysScrollableScrollPhysics(),
                        padding: const EdgeInsets.all(AppSpacing.gutter),
                        itemCount: _items.length + (_hasMore ? 1 : 0),
                        separatorBuilder: (_, _) => const SizedBox(height: 10),
                        itemBuilder: (context, i) {
                          if (i >= _items.length) {
                            WidgetsBinding.instance.addPostFrameCallback((_) => _loadMore());
                            return const Padding(padding: EdgeInsets.all(AppSpacing.lg), child: Center(child: CircularProgressIndicator()));
                          }
                          final n = _items[i];
                          return Card(
                            child: ListTile(
                              key: Key('notification-${n.id}'),
                              minTileHeight: AppSpacing.touchTarget,
                              leading: CircleAvatar(
                                backgroundColor: n.isRead ? t.bgElevated : t.primarySoft,
                                child: Icon(notificationIcon(n.type), color: n.isRead ? t.textFaint : t.accent, size: 20),
                              ),
                              title: Text(n.title, style: text.titleSmall?.copyWith(fontWeight: n.isRead ? FontWeight.w500 : FontWeight.w700)),
                              subtitle: Text('${n.body}\n${DateFormat.MMMd().add_jm().format(n.createdAt.toLocal())}'),
                              isThreeLine: true,
                              trailing: n.isRead ? null : Semantics(label: 'Unread', child: Icon(Icons.circle, size: 10, color: t.accent)),
                              onTap: () => _open(i),
                            ),
                          );
                        },
                      ),
                    ),
    );
  }
}
