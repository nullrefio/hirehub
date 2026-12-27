import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../core/session/session_models.dart';
import '../../core/session/session_service.dart';
import '../../core/widgets/state_views.dart';
import '../services/agency_unread.dart';

/// The agency pill at the top of Candidate Home: the active agency with an unread dot when another
/// agency has something new. Tapping it opens [showAgencySwitcherSheet].
class AgencySwitcherChip extends StatelessWidget {
  const AgencySwitcherChip({super.key});

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final active = context.select<SessionService, CandidateSession?>((s) => s.candidate);
    if (active == null) return const SizedBox.shrink();
    final others = context.select<AgencyUnreadController, int>((c) => c.otherUnread);
    final label = others > 0 ? '${active.tenantName}. Switch agency. $others unread in your other agencies.' : '${active.tenantName}. Switch agency.';
    return Padding(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, 0),
      child: Align(
        alignment: Alignment.centerLeft,
        child: Semantics(
          button: true,
          label: label,
          excludeSemantics: true,
          child: Material(
            color: t.surface,
            shape: StadiumBorder(side: BorderSide(color: t.border)),
            child: InkWell(
              key: const Key('agency-switcher'),
              customBorder: const StadiumBorder(),
              onTap: () => showAgencySwitcherSheet(context),
              child: ConstrainedBox(
                constraints: const BoxConstraints(minHeight: 48),
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(10, 6, 10, 6),
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Avatar(name: active.tenantName, size: 28),
                      const SizedBox(width: 8),
                      Flexible(child: Text(active.tenantName, style: text.labelLarge, maxLines: 1, overflow: TextOverflow.ellipsis)),
                      const SizedBox(width: 4),
                      if (others > 0)
                        Container(
                          key: const Key('agency-switcher-dot'),
                          width: 10,
                          height: 10,
                          margin: const EdgeInsets.only(right: 4),
                          decoration: BoxDecoration(color: t.danger, shape: BoxShape.circle),
                        ),
                      Icon(Icons.unfold_more_rounded, size: 20, color: t.textMuted),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// One signed-in agency: avatar, name, email, and either the active check or its unread count.
class AgencyTile extends StatelessWidget {
  const AgencyTile({super.key, required this.agency, required this.active, this.unread = 0, this.onTap, this.trailing});

  final CandidateSession agency;
  final bool active;
  final int unread;
  final VoidCallback? onTap;

  /// Replaces the check/badge (the Profile list puts a per-agency menu here).
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final Widget end = trailing ??
        (active
            ? Icon(Icons.check_circle_rounded, color: t.success, semanticLabel: 'Active agency')
            : unread > 0
                ? Semantics(
                    label: '$unread unread',
                    child: Badge(key: Key('agency-unread-${agency.tenantSlug}'), label: ExcludeSemantics(child: Text(unread > 99 ? '99+' : '$unread'))),
                  )
                : const SizedBox.shrink());
    return ListTile(
      key: Key('agency-${agency.tenantSlug}'),
      leading: Avatar(name: agency.tenantName, size: 40),
      title: Text(agency.tenantName, maxLines: 1, overflow: TextOverflow.ellipsis),
      subtitle: Text(agency.email, maxLines: 1, overflow: TextOverflow.ellipsis),
      trailing: end,
      selected: active,
      onTap: onTap,
    );
  }
}

/// The switch sheet: every agency this phone is signed in to (tap to switch), and "Add another
/// agency", which runs the agency search and email link or code without signing anything out.
Future<void> showAgencySwitcherSheet(BuildContext context) {
  context.read<AgencyUnreadController>().refresh();
  return showModalBottomSheet<void>(
    context: context,
    showDragHandle: true,
    isScrollControlled: true,
    builder: (ctx) => const _AgencySwitcherSheet(),
  );
}

class _AgencySwitcherSheet extends StatelessWidget {
  const _AgencySwitcherSheet();

  @override
  Widget build(BuildContext context) {
    final session = context.watch<SessionService>();
    final unread = context.watch<AgencyUnreadController>();
    final text = Theme.of(context).textTheme;
    final active = session.candidate?.tenantSlug;
    return SafeArea(
      child: ConstrainedBox(
        constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(context).height * 0.8),
        child: ListView(
          shrinkWrap: true,
          padding: const EdgeInsets.fromLTRB(8, 0, 8, 16),
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
              child: Text('Your agencies', style: text.titleLarge),
            ),
            for (final a in session.candidateSessions)
              AgencyTile(
                agency: a,
                active: a.tenantSlug == active,
                unread: unread.unreadFor(a.tenantSlug),
                onTap: () async {
                  Navigator.pop(context);
                  if (a.tenantSlug != active) await session.switchCandidateAgency(a.tenantSlug);
                },
              ),
            const Divider(height: 24),
            ListTile(
              key: const Key('add-agency'),
              leading: const Icon(Icons.add_circle_outline_rounded),
              title: const Text('Add another agency'),
              subtitle: const Text('You stay signed in to the others.'),
              onTap: () {
                final router = GoRouter.of(context);
                Navigator.pop(context);
                router.push(Routes.candidateAgencyAdd);
              },
            ),
          ],
        ),
      ),
    );
  }
}
