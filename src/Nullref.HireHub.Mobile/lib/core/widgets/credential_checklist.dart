import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../models/availability_models.dart';
import 'status_chip.dart';

/// The credentials a job asks for with "N of M done", shared by the candidate's application and the
/// recruiter's candidate card. N counts the required items whose best document is Submitted or
/// Verified and not expired; nice-to-have items are listed but not counted. [onTapItem] makes the rows
/// tappable (the candidate opens the wallet add flow or the document); null leaves them read-only.
class CredentialChecklistCard extends StatelessWidget {
  const CredentialChecklistCard({super.key, required this.checklist, this.onTapItem, this.title});

  final CredentialChecklist checklist;
  final void Function(ChecklistItem item)? onTapItem;

  /// A heading line above the progress (the recruiter card names the job).
  final String? title;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final required = checklist.requiredCount;
    final progress = required == 0 ? 0.0 : (checklist.doneCount / required).clamp(0.0, 1.0);
    final heading = required == 0 ? 'Nice to have' : '${checklist.doneCount} of $required done';
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (title != null) ...[
              Text(title!, style: text.titleSmall, maxLines: 2, overflow: TextOverflow.ellipsis),
              const SizedBox(height: AppSpacing.xs),
            ],
            Row(
              children: [
                Expanded(
                  child: Semantics(
                    header: true,
                    child: Text(heading, key: const Key('checklist-progress-label'), style: text.titleMedium),
                  ),
                ),
                if (checklist.isComplete) const StatusChip(label: 'Complete', tone: StatusTone.success),
              ],
            ),
            if (required > 0) ...[
              const SizedBox(height: AppSpacing.sm),
              Semantics(
                label: '${checklist.doneCount} of $required required documents done',
                excludeSemantics: true,
                child: ClipRRect(
                  borderRadius: BorderRadius.circular(4),
                  child: LinearProgressIndicator(
                    key: const Key('checklist-progress'),
                    value: progress,
                    minHeight: 8,
                    backgroundColor: t.bgElevated,
                    color: checklist.isComplete ? t.success : t.primary,
                  ),
                ),
              ),
            ],
            const SizedBox(height: AppSpacing.sm),
            for (final item in checklist.items) _ChecklistRow(item: item, onTap: onTapItem == null ? null : () => onTapItem!(item)),
          ],
        ),
      ),
    );
  }
}

class _ChecklistRow extends StatelessWidget {
  const _ChecklistRow({required this.item, this.onTap});

  final ChecklistItem item;
  final VoidCallback? onTap;

  (String, StatusTone) get _chip => switch (item.state) {
        ChecklistState.verified => ('Verified', StatusTone.success),
        ChecklistState.submitted => ('Submitted', StatusTone.brand),
        ChecklistState.rejected => ('Rejected', StatusTone.danger),
        ChecklistState.expired => ('Expired', StatusTone.warning),
        ChecklistState.missing => ('Missing', StatusTone.neutral),
      };

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final (label, tone) = _chip;
    final icon = item.isDone ? Icons.check_circle_rounded : Icons.radio_button_unchecked_rounded;
    final problem = item.state == ChecklistState.rejected && (item.rejectionReason ?? '').isNotEmpty ? item.rejectionReason : null;
    final sub = [
      if (!item.isRequired) 'Nice to have',
      if (problem == null && item.expiresOn != null && item.isDone && item.daysUntilExpiry != null && item.daysUntilExpiry! <= 30)
        'Expires in ${item.daysUntilExpiry} days',
    ].join('  ·  ');
    return Semantics(
      container: true,
      button: onTap != null,
      label: '${item.typeName}, $label${item.isRequired ? '' : ', nice to have'}',
      excludeSemantics: true,
      onTap: onTap,
      child: InkWell(
        key: Key('checklist-${item.credentialTypeId}'),
        onTap: onTap,
        borderRadius: AppRadius.mdAll,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: AppSpacing.touchTarget),
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(icon, size: 22, color: item.isDone ? t.success : t.textFaint),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(item.typeName, style: text.bodyLarge),
                      if (sub.isNotEmpty) Text(sub, style: text.bodySmall?.copyWith(color: t.textMuted)),
                      if (problem != null) Text(problem, style: text.bodySmall?.copyWith(color: t.danger)),
                    ],
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                StatusChip(label: label, tone: tone),
                if (onTap != null) Icon(Icons.chevron_right_rounded, color: t.textFaint),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
