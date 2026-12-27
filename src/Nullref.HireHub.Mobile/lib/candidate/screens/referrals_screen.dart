import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../app/theme/app_tokens.dart';
import '../../core/models/referral_models.dart';
import '../../core/session/session_service.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/referral_status_chip.dart';
import '../../core/widgets/state_views.dart';
import '../services/candidate_api.dart';
import '../services/referral_sharing.dart';
import '../services/referrals_controller.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/refer_sheet.dart';

/// "Referrals": the links I made and where each one stands (link created, opened, applied, hired, expired), with "Refer a colleague"
/// for a new one and "Share again" on a live link. Names of the people referred are never shown, only the hint I typed.
class CandidateReferralsScreen extends StatefulWidget {
  const CandidateReferralsScreen({super.key});

  @override
  State<CandidateReferralsScreen> createState() => _CandidateReferralsScreenState();
}

class _CandidateReferralsScreenState extends State<CandidateReferralsScreen> {
  late final ReferralsController _controller = ReferralsController(context.read<CandidateApi>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _refer() async {
    final made = await showReferSheet(context);
    if (made != null && mounted) _controller.add(made);
  }

  Future<void> _shareAgain(Referral referral) async {
    final url = referral.url;
    if (url == null) return;
    final agency = context.read<SessionService>().candidate?.tenantName;
    try {
      await context.read<ReferralSharer>().share(
            text: ReferralText.message(url: url, agency: agency, jobTitle: referral.jobTitle),
            subject: ReferralText.subject(agency: agency, jobTitle: referral.jobTitle),
          );
    } catch (_) {
      if (mounted) showInfo(context, 'Could not open the share sheet.');
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Referrals')),
      floatingActionButton: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) => (_controller.status == LoadStatus.ready && (_controller.data?.isNotEmpty ?? false))
            ? FloatingActionButton.extended(key: const Key('refer-new'), onPressed: _refer, icon: const Icon(Icons.group_add_outlined), label: const Text('Refer a colleague'))
            : const SizedBox.shrink(),
      ),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 3);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your referrals.', onRetry: _controller.load);
            case LoadStatus.ready:
              final items = _controller.data ?? const <Referral>[];
              return RefreshIndicator(
                onRefresh: _controller.load,
                child: items.isEmpty
                    ? LayoutBuilder(
                        builder: (context, box) => ListView(
                          physics: const AlwaysScrollableScrollPhysics(),
                          children: [
                            SizedBox(
                              height: box.maxHeight,
                              child: EmptyState(
                                icon: Icons.group_add_outlined,
                                title: 'Refer someone you know',
                                message: 'Share a link to a job or to your agency. When they apply, you will see how it goes here.',
                                actionLabel: 'Refer a colleague',
                                onAction: _refer,
                              ),
                            ),
                          ],
                        ),
                      )
                    : ListView(
                        key: const Key('referral-list'),
                        physics: const AlwaysScrollableScrollPhysics(),
                        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, 96),
                        children: [
                          if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
                          for (final r in items) ...[
                            ReferralCard(referral: r, onShare: r.canShare ? () => _shareAgain(r) : null),
                            const SizedBox(height: AppSpacing.sm),
                          ],
                        ],
                      ),
              );
          }
        },
      ),
    );
  }
}

/// One referral: what it is for, who (the hint), the status chip with its meaning, and when.
class ReferralCard extends StatelessWidget {
  const ReferralCard({super.key, required this.referral, this.onShare});

  final Referral referral;
  final VoidCallback? onShare;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final r = referral;
    final updated = r.statusChangedAt.difference(r.createdAt).inMinutes.abs() > 1;
    return Card(
      key: Key('referral-${r.id}'),
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Semantics(
          container: true,
          label: '${r.forLabel}. ${r.whoLabel}. ${r.status.label}. ${r.status.explanation}',
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(child: Text(r.forLabel, style: text.titleMedium, maxLines: 2, overflow: TextOverflow.ellipsis)),
                  const SizedBox(width: AppSpacing.sm),
                  ReferralStatusChip(status: r.status),
                ],
              ),
              const SizedBox(height: 2),
              Text(r.whoLabel, style: text.bodyMedium?.copyWith(color: t.textMuted)),
              if (r.status.explanation.isNotEmpty) ...[
                const SizedBox(height: AppSpacing.sm),
                Text(r.status.explanation, style: text.bodyMedium),
              ],
              const SizedBox(height: AppSpacing.sm),
              Text(
                updated ? 'Made ${dateLabel(r.createdAt)}  ·  Updated ${dateLabel(r.statusChangedAt)}' : 'Made ${dateLabel(r.createdAt)}',
                style: text.bodySmall?.copyWith(color: t.textFaint),
              ),
              if (onShare != null) ...[
                const SizedBox(height: AppSpacing.xs),
                Align(
                  alignment: Alignment.centerLeft,
                  child: TextButton.icon(key: Key('share-${r.id}'), onPressed: onShare, icon: const Icon(Icons.ios_share_rounded, size: 18), label: const Text('Share again')),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
