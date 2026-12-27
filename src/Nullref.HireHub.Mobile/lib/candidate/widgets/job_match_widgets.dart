import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/status_chip.dart';
import '../models/job_match_models.dart';
import 'candidate_widgets.dart';

/// One matching job in a list: title, place, pay, the "why it matches" tags and whether the
/// candidate already said they are interested. [compact] (Home) shows fewer tags.
class JobMatchCard extends StatelessWidget {
  const JobMatchCard({super.key, required this.match, required this.onTap, this.compact = false});

  final JobMatch match;
  final VoidCallback onTap;
  final bool compact;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final m = match;
    final facts = [
      ?m.payLabel,
      if (m.startDate != null) 'Starts ${dayLabel(m.startDate!)}',
      ?m.durationLabel,
    ].join('  ·  ');
    final reasons = compact ? m.matchReasons.take(2) : m.matchReasons;
    return Card(
      key: Key('job-match-${m.jobId}'),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Semantics(
          button: true,
          excludeSemantics: true,
          label: '${m.title}. ${m.whereLine}. $facts. ${m.matchReasons.join(', ')}.${m.alreadyInterested ? ' You are interested.' : ''}',
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              children: [
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(m.title, style: text.titleSmall, maxLines: 2, overflow: TextOverflow.ellipsis),
                      if (m.whereLine.isNotEmpty) ...[
                        const SizedBox(height: 2),
                        Text(m.whereLine, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                      ],
                      if (facts.isNotEmpty) ...[
                        const SizedBox(height: 4),
                        Text(facts, style: text.bodySmall?.copyWith(color: t.text, fontWeight: FontWeight.w600), maxLines: 2, overflow: TextOverflow.ellipsis),
                      ],
                      if (reasons.isNotEmpty || m.alreadyInterested) ...[
                        const SizedBox(height: AppSpacing.sm),
                        Wrap(
                          spacing: 6,
                          runSpacing: 6,
                          children: [
                            if (m.alreadyInterested) const StatusChip(label: 'Interested', tone: StatusTone.success, icon: Icons.check_rounded),
                            for (final r in reasons) StatusChip(label: r, tone: StatusTone.brand),
                          ],
                        ),
                      ],
                    ],
                  ),
                ),
                Icon(Icons.chevron_right_rounded, color: t.textFaint),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
