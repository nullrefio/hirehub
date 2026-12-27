import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';

/// Inline error message in the danger tone (form-level errors).
class ErrorBanner extends StatelessWidget {
  const ErrorBanner({super.key, required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Semantics(
      liveRegion: true,
      child: Container(
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(color: t.dangerSoft, borderRadius: AppRadius.mdAll),
        child: Row(
          children: [
            Icon(Icons.error_outline_rounded, color: t.danger, size: 20),
            const SizedBox(width: 10),
            Expanded(child: Text(message, style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: t.danger))),
          ],
        ),
      ),
    );
  }
}
