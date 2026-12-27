import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/status_chip.dart';
import '../models/recruiter_models.dart';
import 'format.dart';

/// The icon and tone of a timeline entry.
(IconData, StatusTone) timelineLook(TimelineKind kind) => switch (kind) {
      TimelineKind.created || TimelineKind.applied => (Icons.person_add_alt_1_rounded, StatusTone.brand),
      TimelineKind.stageChanged => (Icons.swap_horiz_rounded, StatusTone.brand),
      TimelineKind.note => (Icons.edit_note_rounded, StatusTone.neutral),
      TimelineKind.call => (Icons.call_rounded, StatusTone.success),
      TimelineKind.text => (Icons.sms_rounded, StatusTone.success),
      TimelineKind.emailLogged || TimelineKind.emailSent => (Icons.mail_outline_rounded, StatusTone.neutral),
      TimelineKind.voiceNote => (Icons.mic_none_rounded, StatusTone.neutral),
      TimelineKind.messageFromCandidate => (Icons.chat_bubble_rounded, StatusTone.warning),
      TimelineKind.messageToCandidate => (Icons.chat_bubble_outline_rounded, StatusTone.neutral),
    };

/// One row of the merged candidate timeline.
class TimelineTile extends StatelessWidget {
  const TimelineTile({super.key, required this.item});

  final TimelineItem item;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final (icon, tone) = timelineLook(item.kind);
    final colors = tone.colors(t);
    final meta = [
      if (item.actorName != null) item.actorName!,
      if (item.jobTitle != null) item.jobTitle!,
      relativeTime(item.occurredAt),
    ].join('  ·  ');
    return Semantics(
      container: true,
      label: '${item.title}. ${item.detail ?? ''} $meta',
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Container(
              width: 36,
              height: 36,
              decoration: BoxDecoration(color: colors.background, shape: BoxShape.circle),
              child: Icon(icon, size: 18, color: colors.foreground),
            ),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Wrap(
                    spacing: 8,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      Text(item.title, style: text.titleSmall),
                      if (item.outcome != null) StatusChip(label: item.outcome!.label, tone: StatusTone.neutral),
                      if (item.durationSeconds != null) Text(durationLabel(item.durationSeconds!), style: text.bodySmall?.copyWith(color: t.textMuted)),
                    ],
                  ),
                  if (item.detail != null && item.detail!.isNotEmpty) Padding(padding: const EdgeInsets.only(top: 2), child: Text(item.detail!, style: text.bodyMedium)),
                  const SizedBox(height: 2),
                  Text(meta, style: text.bodySmall?.copyWith(color: t.textFaint)),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
