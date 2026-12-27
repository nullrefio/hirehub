import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../core/version/version_gate.dart';
import '../services/agency_unread.dart';
import '../services/messages_controller.dart';

/// The candidate shell: five tabs (Home, Applications, Documents, Messages, Profile), each with its own
/// navigation stack, and the unread count on Messages. The Documents tab is hidden only when the
/// server switches the `CredentialWallet` feature off.
class CandidateShell extends StatefulWidget {
  const CandidateShell({super.key, required this.navigationShell});

  final StatefulNavigationShell navigationShell;

  @override
  State<CandidateShell> createState() => _CandidateShellState();
}

class _CandidateShellState extends State<CandidateShell> with WidgetsBindingObserver {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _refreshBadges();
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && mounted) _refreshBadges();
  }

  void _refreshBadges() {
    context.read<CandidateBadges>().refresh();
    context.read<AgencyUnreadController>().refresh();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  Widget _messagesIcon(IconData icon, int unread) {
    if (unread <= 0) return Icon(icon);
    return Semantics(
      label: '$unread unread',
      child: Badge(key: const Key('messages-badge'), label: ExcludeSemantics(child: Text(unread > 99 ? '99+' : '$unread')), child: Icon(icon)),
    );
  }

  @override
  Widget build(BuildContext context) {
    final shell = widget.navigationShell;
    final unread = context.watch<CandidateBadges>().unreadMessages;
    final wallet = context.select<VersionGate, bool>((g) => g.featureEnabled('CredentialWallet'));
    // (branch index, destination): the branches are fixed, the bar only lists the visible ones.
    final tabs = <(int, NavigationDestination)>[
      (0, const NavigationDestination(icon: Icon(Icons.home_outlined), selectedIcon: Icon(Icons.home_rounded), label: 'Home')),
      (1, const NavigationDestination(icon: Icon(Icons.work_outline_rounded), selectedIcon: Icon(Icons.work_rounded), label: 'Applications')),
      if (wallet) (2, const NavigationDestination(icon: Icon(Icons.folder_open_rounded), selectedIcon: Icon(Icons.folder_rounded), label: 'Documents')),
      (
        3,
        NavigationDestination(
          icon: _messagesIcon(Icons.chat_bubble_outline_rounded, unread),
          selectedIcon: _messagesIcon(Icons.chat_bubble_rounded, unread),
          label: 'Messages',
        ),
      ),
      (4, const NavigationDestination(icon: Icon(Icons.person_outline_rounded), selectedIcon: Icon(Icons.person_rounded), label: 'Profile')),
    ];
    final selected = tabs.indexWhere((t) => t.$1 == shell.currentIndex);
    return Scaffold(
      body: shell,
      bottomNavigationBar: NavigationBar(
        selectedIndex: selected < 0 ? 0 : selected,
        onDestinationSelected: (i) => shell.goBranch(tabs[i].$1, initialLocation: tabs[i].$1 == shell.currentIndex),
        destinations: [for (final t in tabs) t.$2],
      ),
    );
  }
}
