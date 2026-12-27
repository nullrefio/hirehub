import 'package:flutter/material.dart';

import '../app/theme/app_tokens.dart';
import '../app/theme/app_typography.dart';
import '../core/widgets/state_views.dart';

/// A tappable row of the demo login lists: avatar, name and one or two calm lines. At least 68
/// logical pixels tall, grows with the text scale; [busy] shows a spinner instead of the chevron.
class DemoTile extends StatelessWidget {
  const DemoTile({
    super.key,
    required this.name,
    required this.onTap,
    this.subtitle,
    this.detail,
    this.imageUrl,
    this.busy = false,
    this.icon,
  });

  final String name;
  final String? subtitle;
  final String? detail;
  final String? imageUrl;
  final VoidCallback? onTap;
  final bool busy;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Semantics(
      button: true,
      label: [name, ?subtitle, ?detail].join(', '),
      excludeSemantics: true,
      child: Material(
        color: t.surface,
        borderRadius: AppRadius.lgAll,
        child: InkWell(
          borderRadius: AppRadius.lgAll,
          onTap: busy ? null : onTap,
          child: Container(
            constraints: const BoxConstraints(minHeight: 68),
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
            decoration: BoxDecoration(borderRadius: AppRadius.lgAll, border: Border.all(color: t.border)),
            child: Row(
              children: [
                Avatar(name: name, imageUrl: imageUrl),
                const SizedBox(width: 14),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Text(name, style: text.titleMedium),
                      if (subtitle != null) Text(subtitle!, style: text.bodyMedium?.copyWith(color: t.textMuted)),
                      if (detail != null) Text(detail!, style: text.bodySmall?.copyWith(color: t.textFaint)),
                    ],
                  ),
                ),
                const SizedBox(width: 8),
                if (busy)
                  const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.4))
                else
                  Icon(icon ?? Icons.chevron_right_rounded, color: t.textFaint),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// The small mono label above a group of tiles (the agency name).
class DemoGroupHeader extends StatelessWidget {
  const DemoGroupHeader(this.label, {super.key});

  final String label;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Padding(
      padding: const EdgeInsets.only(top: 12, bottom: 10),
      child: Semantics(header: true, child: Text(label.toUpperCase(), style: AppFonts().eyebrow(t.accent))),
    );
  }
}
