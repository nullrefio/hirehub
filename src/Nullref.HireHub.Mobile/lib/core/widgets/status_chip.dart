import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';

/// A pill with a status label (the website's `.badge`, `.badge--warning`, ...).
class StatusChip extends StatelessWidget {
  const StatusChip({super.key, required this.label, this.tone = StatusTone.neutral, this.icon});

  final String label;
  final StatusTone tone;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final c = tone.colors(context.tokens);
    return _Pill(label: label, foreground: c.foreground, background: c.background, icon: icon);
  }
}

/// A pill in one of the board colours (a pipeline stage or job colour).
class StageChip extends StatelessWidget {
  const StageChip({super.key, required this.label, this.color = BoardColor.violet});

  final String label;
  final BoardColor color;

  @override
  Widget build(BuildContext context) {
    final c = stageColors(context.tokens, color);
    return _Pill(label: label, foreground: c.foreground, background: c.background);
  }
}

class _Pill extends StatelessWidget {
  const _Pill({required this.label, required this.foreground, required this.background, this.icon});

  final String label;
  final Color foreground;
  final Color background;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final style = Theme.of(context).textTheme.labelSmall?.copyWith(color: foreground, fontSize: 12);
    return DecoratedBox(
      decoration: BoxDecoration(color: background, borderRadius: BorderRadius.circular(AppRadius.pill)),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (icon != null) ...[Icon(icon, size: 14, color: foreground), const SizedBox(width: 4)],
            Flexible(child: Text(label, style: style, overflow: TextOverflow.ellipsis)),
          ],
        ),
      ),
    );
  }
}
