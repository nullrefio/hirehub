import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/candidate_models.dart';
import '../services/action_controllers.dart';
import '../services/candidate_api.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/letter_text.dart';
import '../widgets/offer_sheets.dart';

/// The offer: the letter as sent, the pay and start date, **Accept** with a typed-name e-sign and
/// **Decline** with an optional reason. A decided or withdrawn offer shows its outcome.
class CandidateOfferScreen extends StatefulWidget {
  const CandidateOfferScreen({super.key, required this.offerId});

  final String offerId;

  @override
  State<CandidateOfferScreen> createState() => _CandidateOfferScreenState();
}

class _CandidateOfferScreenState extends State<CandidateOfferScreen> {
  late final OfferController _controller = OfferController(api: context.read<CandidateApi>(), offerId: widget.offerId)..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _accept(CandidateOffer offer) async {
    final name = await showAcceptOfferSheet(context, offer: offer);
    if (name == null || !mounted) return;
    await _controller.accept(name);
  }

  Future<void> _decline(CandidateOffer offer) async {
    final choice = await showDeclineOfferSheet(context, offer: offer);
    if (choice == null || !mounted) return;
    await _controller.decline(reasonId: choice.reasonId);
  }

  static String money(CandidateOffer o) {
    final whole = o.compensationAmount == o.compensationAmount.roundToDouble();
    try {
      return NumberFormat.simpleCurrency(name: o.compensationCurrency, decimalDigits: whole ? 0 : 2).format(o.compensationAmount);
    } catch (_) {
      return '${o.compensationAmount} ${o.compensationCurrency}';
    }
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final offer = _controller.data;
        return Scaffold(
          appBar: AppBar(title: const Text('Your offer')),
          bottomNavigationBar: offer != null && offer.isOpen ? _Actions(controller: _controller, onAccept: () => _accept(offer), onDecline: () => _decline(offer)) : null,
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 3),
            LoadStatus.error => _controller.errorStatus == 404
                ? const EmptyState(icon: Icons.mail_outline_rounded, title: 'Offer not available', message: 'This offer is no longer available. Message your recruiter if you have questions.')
                : ErrorState(message: _controller.error ?? 'We could not load this offer.', onRetry: _controller.load),
            LoadStatus.ready => RefreshIndicator(
                onRefresh: _controller.load,
                child: ListView(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                  children: [
                    if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
                    if (_controller.actionError != null) ...[
                      NoticeCard(key: const Key('offer-error'), icon: Icons.error_outline_rounded, tone: StatusTone.danger, title: 'That did not work', message: _controller.actionError!),
                      const SizedBox(height: AppSpacing.md),
                    ],
                    _Summary(offer: offer!),
                    const SizedBox(height: AppSpacing.md),
                    _Outcome(offer: offer, justDecided: _controller.justDecided != null),
                    LetterCard(subject: offer.subject, body: offer.body),
                  ],
                ),
              ),
          },
        );
      },
    );
  }
}

class _Summary extends StatelessWidget {
  const _Summary({required this.offer});

  final CandidateOffer offer;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final (label, tone) = switch (offer.status) {
      CandidateOfferStatus.extended => ('Waiting for your answer', StatusTone.warning),
      CandidateOfferStatus.accepted => ('Accepted', StatusTone.hired),
      CandidateOfferStatus.declined => ('Declined', StatusTone.neutral),
      CandidateOfferStatus.other => ('Closed', StatusTone.neutral),
    };
    Widget fact(String name, String value, IconData icon) => Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(children: [Icon(icon, size: 16, color: t.textFaint), const SizedBox(width: 4), Flexible(child: Text(name.toUpperCase(), style: text.labelSmall?.copyWith(color: t.textFaint, letterSpacing: 1)))]),
              const SizedBox(height: 4),
              Text(value, key: Key('fact-$name'), style: text.titleMedium),
            ],
          ),
        );
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Semantics(header: true, child: Text(offer.jobTitle, style: text.headlineSmall)),
            Text(offer.companyName, style: text.bodyMedium?.copyWith(color: t.textMuted)),
            const SizedBox(height: AppSpacing.sm),
            StatusChip(label: label, tone: tone),
            const SizedBox(height: AppSpacing.lg),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                fact('Compensation', _CandidateOfferScreenState.money(offer), Icons.payments_outlined),
                const SizedBox(width: AppSpacing.md),
                fact('Start date', dateLabel(offer.startDate), Icons.event_outlined),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

String _signedLine(CandidateOffer offer) {
  final signed = [if (offer.signedByName != null) 'Signed by ${offer.signedByName}', if (offer.signedAt != null) 'on ${dateLabel(offer.signedAt!)}'].join(' ');
  return signed.isEmpty ? 'Your recruiter will be in touch about next steps.' : '$signed. Your recruiter will be in touch about next steps.';
}

class _Outcome extends StatelessWidget {
  const _Outcome({required this.offer, required this.justDecided});

  final CandidateOffer offer;
  final bool justDecided;

  @override
  Widget build(BuildContext context) {
    switch (offer.status) {
      case CandidateOfferStatus.accepted:
        return Padding(
          padding: const EdgeInsets.only(bottom: AppSpacing.md),
          child: NoticeCard(
            key: const Key('offer-accepted'),
            icon: Icons.check_circle_rounded,
            tone: StatusTone.success,
            title: justDecided ? 'Offer accepted. Congratulations!' : 'You accepted this offer',
            message: _signedLine(offer),
            child: justDecided
                ? OutlinedButton(key: const Key('offer-view-application'), onPressed: () => context.pushReplacement(Routes.application(offer.ticketId)), child: const Text('View application'))
                : null,
          ),
        );
      case CandidateOfferStatus.declined:
        return Padding(
          padding: const EdgeInsets.only(bottom: AppSpacing.md),
          child: NoticeCard(
            key: const Key('offer-declined'),
            icon: Icons.do_not_disturb_on_outlined,
            title: justDecided ? 'Offer declined' : 'You declined this offer',
            message: offer.declinedAt == null ? 'Thank you for letting us know.' : 'On ${dateLabel(offer.declinedAt!)}. Thank you for letting us know.',
          ),
        );
      case CandidateOfferStatus.extended:
      case CandidateOfferStatus.other:
        return const SizedBox.shrink();
    }
  }
}

class _Actions extends StatelessWidget {
  const _Actions({required this.controller, required this.onAccept, required this.onDecline});

  final OfferController controller;
  final VoidCallback onAccept;
  final VoidCallback onDecline;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return DecoratedBox(
      decoration: BoxDecoration(color: t.surface, border: Border(top: BorderSide(color: t.border))),
      child: SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.sm),
          child: Row(
            children: [
              Expanded(
                child: OutlinedButton(key: const Key('offer-decline'), onPressed: controller.busy ? null : onDecline, child: const Text('Decline')),
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                flex: 2,
                child: FilledButton(
                  key: const Key('offer-accept'),
                  onPressed: controller.busy ? null : onAccept,
                  child: controller.busy ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.5)) : const Text('Accept offer'),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
