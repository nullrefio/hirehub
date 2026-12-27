import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../app/theme/app_tokens.dart';
import '../../core/session/session_service.dart';
import '../../core/widgets/state_views.dart';

/// Top card of the recruiter Today tab: who is signed in, for which agency and how many things
/// need them.
class RecruiterGreeting extends StatelessWidget {
  const RecruiterGreeting({super.key, this.actionCount});

  /// The number of cards that need an action; null while it is not known.
  final int? actionCount;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final profile = context.watch<SessionService>().staff?.profile;
    final hour = DateTime.now().hour;
    final greeting = hour < 12 ? 'Good morning' : (hour < 18 ? 'Good afternoon' : 'Good evening');
    final name = profile?.firstName ?? '';
    final count = actionCount;
    final summary = count == null
        ? null
        : (count == 0 ? 'Nothing needs you right now.' : (count == 1 ? '1 thing needs you today.' : '$count things need you today.'));
    return Container(
      padding: const EdgeInsets.all(18),
      decoration: BoxDecoration(color: t.band, borderRadius: AppRadius.lgAll, boxShadow: t.shadowMd),
      child: Row(
        children: [
          Avatar(name: profile?.fullName ?? 'HireHub', size: 48),
          const SizedBox(width: 14),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(name.isEmpty ? greeting : '$greeting, $name', style: text.titleLarge?.copyWith(color: t.onBand)),
                const SizedBox(height: 2),
                Text(profile?.tenantName ?? '', style: text.bodyMedium?.copyWith(color: t.onBandMuted)),
                if (summary != null) ...[
                  const SizedBox(height: 8),
                  Text(summary, key: const Key('action-summary'), style: text.labelLarge?.copyWith(color: t.mint)),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}
