import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/status_chip.dart';
import '../models/credential_models.dart';
import 'candidate_widgets.dart';

/// The label of a wallet chip.
String credentialChipLabel(CredentialChipKind kind) => switch (kind) {
      CredentialChipKind.verified => 'Verified',
      CredentialChipKind.submitted => 'Submitted',
      CredentialChipKind.rejected => 'Rejected',
      CredentialChipKind.expiring => 'Expiring',
      CredentialChipKind.expired => 'Expired',
    };

StatusTone credentialTone(CredentialChipKind kind) => switch (kind) {
      CredentialChipKind.verified => StatusTone.success,
      CredentialChipKind.submitted => StatusTone.neutral,
      CredentialChipKind.rejected => StatusTone.danger,
      CredentialChipKind.expiring => StatusTone.warning,
      CredentialChipKind.expired => StatusTone.danger,
    };

/// Every state has its own icon too, so the status is never carried by colour alone.
IconData credentialChipIcon(CredentialChipKind kind) => switch (kind) {
      CredentialChipKind.verified => Icons.verified_outlined,
      CredentialChipKind.submitted => Icons.hourglass_top_rounded,
      CredentialChipKind.rejected => Icons.cancel_outlined,
      CredentialChipKind.expiring => Icons.schedule_rounded,
      CredentialChipKind.expired => Icons.event_busy_rounded,
    };

IconData categoryIcon(CredentialCategory category) => switch (category) {
      CredentialCategory.license => Icons.badge_outlined,
      CredentialCategory.certification => Icons.workspace_premium_outlined,
      CredentialCategory.health => Icons.vaccines_outlined,
      CredentialCategory.identity => Icons.perm_identity_rounded,
      CredentialCategory.other => Icons.description_outlined,
    };

class CredentialStatusChip extends StatelessWidget {
  const CredentialStatusChip({super.key, required this.kind});

  final CredentialChipKind kind;

  @override
  Widget build(BuildContext context) => StatusChip(label: credentialChipLabel(kind), tone: credentialTone(kind), icon: credentialChipIcon(kind));
}

/// "Expires Mar 4, 2027 (in 150 days)", "Expired Sep 28, 2026", or "No expiry date".
String expiryLine(Credential c) {
  final date = c.expiresOn;
  if (date == null) return 'No expiry date';
  final days = c.daysUntilExpiry;
  switch (c.expiryState) {
    case CredentialExpiryState.expired:
      return 'Expired ${dateLabel(date)}';
    case CredentialExpiryState.expiring:
      if (days == null) return 'Expires ${dateLabel(date)}';
      if (days <= 0) return 'Expires today';
      return 'Expires ${dateLabel(date)} (in $days ${days == 1 ? 'day' : 'days'})';
    case CredentialExpiryState.valid:
    case CredentialExpiryState.noExpiry:
      return 'Expires ${dateLabel(date)}';
  }
}

/// "RN-12345 - TX" from the number and the issuing state, or null when there is neither.
String? identifierLine(Credential c) {
  final parts = [if ((c.number ?? '').isNotEmpty) c.number!, if ((c.issuingState ?? '').isNotEmpty) c.issuingState!];
  return parts.isEmpty ? null : parts.join('  ·  ');
}

/// One document in the wallet list.
class CredentialCard extends StatelessWidget {
  const CredentialCard({super.key, required this.credential, required this.onTap});

  final Credential credential;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final c = credential;
    final id = identifierLine(c);
    final kind = c.chip;
    final reason = kind == CredentialChipKind.rejected ? c.rejectionReason : null;
    final semantics = [c.typeName, credentialChipLabel(kind), expiryLine(c), if (reason != null) 'Not accepted: $reason'].join('. ');
    return Card(
      margin: EdgeInsets.zero,
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Semantics(
          button: true,
          label: semantics,
          excludeSemantics: true,
          child: Container(
            constraints: const BoxConstraints(minHeight: AppSpacing.touchTarget),
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Container(
                  width: 44,
                  height: 44,
                  decoration: BoxDecoration(color: t.primarySoft, borderRadius: BorderRadius.circular(14)),
                  child: Icon(categoryIcon(c.category), color: t.accent),
                ),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(c.typeName, style: text.titleSmall, maxLines: 2, overflow: TextOverflow.ellipsis),
                      if (id != null) Text(id, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                      Text(
                        expiryLine(c),
                        style: text.bodySmall?.copyWith(
                          color: (kind == CredentialChipKind.expired) ? t.danger : (kind == CredentialChipKind.expiring ? t.warning : t.textMuted),
                          fontWeight: c.needsAttention ? FontWeight.w600 : null,
                        ),
                      ),
                      if (reason != null) ...[
                        const SizedBox(height: 4),
                        Text('Not accepted: $reason', style: text.bodySmall?.copyWith(color: t.danger), maxLines: 3, overflow: TextOverflow.ellipsis),
                      ],
                      const SizedBox(height: AppSpacing.sm),
                      CredentialStatusChip(kind: kind),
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
