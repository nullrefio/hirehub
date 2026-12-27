import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/app_typography.dart';

/// A rounded brand tile holding an icon: the illustration of every empty or error state.
class BrandIconTile extends StatelessWidget {
  const BrandIconTile({super.key, required this.icon, this.size = 72, this.tone});

  final IconData icon;
  final double size;
  final Color? tone;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: t.primarySoft,
        borderRadius: BorderRadius.circular(size * 0.3),
        border: Border.all(color: t.primary.withValues(alpha: 0.18)),
      ),
      child: Icon(icon, size: size * 0.46, color: tone ?? t.accent),
    );
  }
}

/// Branded empty state: tile, eyebrow-free title and one calm sentence, optional action.
class EmptyState extends StatelessWidget {
  const EmptyState({
    super.key,
    required this.icon,
    required this.title,
    required this.message,
    this.actionLabel,
    this.onAction,
    this.eyebrow,
  });

  final IconData icon;
  final String title;
  final String message;
  final String? actionLabel;
  final VoidCallback? onAction;

  /// Small mono label above the title, e.g. the milestone that fills this screen.
  final String? eyebrow;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.symmetric(horizontal: AppSpacing.xl, vertical: AppSpacing.xl),
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 360),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              BrandIconTile(icon: icon),
              const SizedBox(height: AppSpacing.xl),
              if (eyebrow != null) ...[
                Text(eyebrow!.toUpperCase(), style: const AppFonts().eyebrow(t.accent)),
                const SizedBox(height: AppSpacing.sm),
              ],
              Text(title, style: text.headlineSmall, textAlign: TextAlign.center),
              const SizedBox(height: AppSpacing.sm),
              Text(message, style: text.bodyMedium?.copyWith(color: t.textMuted), textAlign: TextAlign.center),
              if (actionLabel != null) ...[
                const SizedBox(height: AppSpacing.xl),
                FilledButton(onPressed: onAction, child: Text(actionLabel!)),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

/// Branded error state with a retry action.
class ErrorState extends StatelessWidget {
  const ErrorState({super.key, required this.message, this.onRetry, this.title = 'Something went wrong'});

  final String title;
  final String message;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.xl),
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 360),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              BrandIconTile(icon: Icons.cloud_off_rounded, tone: t.danger),
              const SizedBox(height: AppSpacing.xl),
              Text(title, style: text.headlineSmall, textAlign: TextAlign.center),
              const SizedBox(height: AppSpacing.sm),
              Text(message, style: text.bodyMedium?.copyWith(color: t.textMuted), textAlign: TextAlign.center),
              if (onRetry != null) ...[
                const SizedBox(height: AppSpacing.xl),
                OutlinedButton.icon(onPressed: onRetry, icon: const Icon(Icons.refresh_rounded), label: const Text('Try again')),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

/// Circular avatar with initials (or a network logo when [imageUrl] loads).
class Avatar extends StatelessWidget {
  const Avatar({super.key, required this.name, this.imageUrl, this.size = 44});

  final String name;
  final String? imageUrl;
  final double size;

  String get _initials {
    final parts = name.trim().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
    if (parts.isEmpty) return '?';
    if (parts.length == 1) return parts.first.characters.first.toUpperCase();
    return (parts.first.characters.first + parts.last.characters.first).toUpperCase();
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final fallback = Center(
      child: Text(
        _initials,
        style: Theme.of(context).textTheme.labelLarge?.copyWith(color: t.accent, fontSize: size * 0.34),
      ),
    );
    return Container(
      width: size,
      height: size,
      clipBehavior: Clip.antiAlias,
      decoration: BoxDecoration(
        color: t.primarySoft,
        borderRadius: BorderRadius.circular(size * 0.32),
      ),
      child: imageUrl == null
          ? fallback
          : Image.network(imageUrl!, fit: BoxFit.cover, errorBuilder: (_, _, _) => fallback),
    );
  }
}

/// Shimmer-free skeleton rows shown while a list loads.
class SkeletonList extends StatelessWidget {
  const SkeletonList({super.key, this.count = 6});

  final int count;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    Widget bar(double width, double height) => Container(
          width: width,
          height: height,
          decoration: BoxDecoration(color: t.bgElevated, borderRadius: BorderRadius.circular(6)),
        );
    return ExcludeSemantics(
      child: ListView.separated(
        physics: const NeverScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.gutter),
        itemCount: count,
        separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.md),
        itemBuilder: (_, _) => Container(
          padding: const EdgeInsets.all(AppSpacing.lg),
          decoration: BoxDecoration(
            color: t.surface,
            borderRadius: AppRadius.lgAll,
            border: Border.all(color: t.border),
          ),
          child: Row(
            children: [
              Container(
                width: 44,
                height: 44,
                decoration: BoxDecoration(color: t.bgElevated, borderRadius: BorderRadius.circular(14)),
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [bar(160, 14), const SizedBox(height: 8), bar(double.infinity, 12)],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
