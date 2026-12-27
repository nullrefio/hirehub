import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../core/session/session_service.dart';
import '../services/messages_controller.dart';
import '../services/permissions.dart';

/// The recruiter shell: five tabs (Today, Pipeline, Candidates, Messages, More), each with its own
/// navigation stack (`StatefulShellRoute.indexedStack`).
class RecruiterShell extends StatefulWidget {
  const RecruiterShell({super.key, required this.navigationShell});

  final StatefulNavigationShell navigationShell;

  @override
  State<RecruiterShell> createState() => _RecruiterShellState();
}

class _RecruiterShellState extends State<RecruiterShell> with WidgetsBindingObserver {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _offerBiometrics();
      if (mounted) context.read<RecruiterBadges>().refresh();
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && mounted) context.read<RecruiterBadges>().refresh();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  /// After the first sign-in the app offers Face ID or fingerprint (MOBILE-APP-PLAN.md 3.2).
  Future<void> _offerBiometrics() async {
    if (!mounted) return;
    final session = context.read<SessionService>();
    if (session.biometricAsked || session.locked) return;
    if (!await session.biometricsAvailable() || !mounted) return;
    final enable = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (ctx) => AlertDialog(
        title: const Text('Lock HireHub?'),
        content: const Text(
          'HireHub shows candidate details. Ask for Face ID or your fingerprint when you open the app, and after 5 minutes away.',
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Not now')),
          FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('Turn on')),
        ],
      ),
    );
    await session.markBiometricAsked();
    await session.setBiometricEnabled(enable == true);
  }

  @override
  Widget build(BuildContext context) {
    final shell = widget.navigationShell;
    // Hiring-manager mode (no ViewKanbanBoard and no MoveTicketStage) hides Pipeline
    // (MOBILE-APP-PLAN.md 5.3). The branches keep their indexes; only the bar changes.
    final hiringManager = isHiringManagerMode(context.watch<SessionService>().staff?.profile);
    final tabs = <_Tab>[
      const _Tab(0, 'Today', Icons.today_outlined, Icons.today_rounded),
      if (!hiringManager) const _Tab(1, 'Pipeline', Icons.view_kanban_outlined, Icons.view_kanban_rounded),
      const _Tab(2, 'Candidates', Icons.groups_outlined, Icons.groups_rounded),
      const _Tab(3, 'Messages', Icons.chat_bubble_outline_rounded, Icons.chat_bubble_rounded),
      const _Tab(4, 'More', Icons.menu_rounded, Icons.menu_open_rounded),
    ];
    final unread = context.watch<RecruiterBadges>().unreadMessages;
    final selected = tabs.indexWhere((t) => t.branch == shell.currentIndex);
    return Scaffold(
      body: shell,
      bottomNavigationBar: NavigationBar(
        selectedIndex: selected < 0 ? 0 : selected,
        onDestinationSelected: (i) => shell.goBranch(tabs[i].branch, initialLocation: tabs[i].branch == shell.currentIndex),
        destinations: [
          for (final t in tabs)
            NavigationDestination(
              icon: _withBadge(t, Icon(t.icon), unread),
              selectedIcon: _withBadge(t, Icon(t.selectedIcon), unread),
              label: t.label,
            ),
        ],
      ),
    );
  }
}

const _messagesBranch = 3;

/// The unread count on the Messages tab icon (read out as part of the tab's tooltip).
Widget _withBadge(_Tab tab, Widget icon, int unread) {
  if (tab.branch != _messagesBranch || unread <= 0) return icon;
  return Semantics(
    label: '$unread unread',
    child: Badge(key: const Key('messages-badge'), label: ExcludeSemantics(child: Text(unread > 99 ? '99+' : '$unread')), child: icon),
  );
}

class _Tab {
  const _Tab(this.branch, this.label, this.icon, this.selectedIcon);

  final int branch;
  final String label;
  final IconData icon;
  final IconData selectedIcon;
}
