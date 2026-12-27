import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/workflow_models.dart';
import '../services/approvals_controller.dart';
import '../services/load_status.dart';
import '../services/recruiter_api.dart';
import '../widgets/feedback.dart';
import '../widgets/format.dart';
import '../widgets/sheets.dart';

/// What is waiting for my decision: offers, openings and job kickoff sign-offs. Approve opens a
/// confirmation (with an optional note), Reject needs a note. The decided card leaves the list at
/// once; a refused decision brings it back with the reason and a Retry.
class RecruiterApprovalsScreen extends StatefulWidget {
  const RecruiterApprovalsScreen({super.key});

  @override
  State<RecruiterApprovalsScreen> createState() => _RecruiterApprovalsScreenState();
}

class _RecruiterApprovalsScreenState extends State<RecruiterApprovalsScreen> {
  late final ApprovalsController _controller = ApprovalsController(api: context.read<RecruiterApi>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _run(Future<String?> Function() action, String done, Future<void> Function() retry) async {
    final problem = await action();
    if (!mounted) return;
    if (problem == null) {
      showInfo(context, done);
    } else {
      showRetry(context, problem, retry);
    }
  }

  Future<void> _offer(ApprovalOffer o, {required bool approve}) async {
    final note = await showDecisionSheet(
      context,
      approve: approve,
      title: approve ? 'Approve the offer?' : 'Reject the offer?',
      summary: '${o.candidateName}  ·  ${o.jobTitle}${o.compensationLabel == null ? '' : '  ·  ${o.compensationLabel}'}',
    );
    if (note == null || !mounted) return;
    await _runOffer(o, approve, note);
  }

  Future<void> _runOffer(ApprovalOffer o, bool approve, String note) => _run(
        () => approve ? _controller.approveOffer(o, note: note.isEmpty ? null : note) : _controller.rejectOffer(o, note: note),
        approve ? 'Offer approved for ${o.candidateName}' : 'Offer rejected for ${o.candidateName}',
        () => _runOffer(o, approve, note),
      );

  Future<void> _opening(ApprovalOpening o, {required bool approve}) async {
    final note = await showDecisionSheet(
      context,
      approve: approve,
      title: approve ? 'Approve the opening?' : 'Reject the opening?',
      summary: '${o.jobTitle}  ·  ${o.openingCode}',
    );
    if (note == null || !mounted) return;
    await _runOpening(o, approve, note);
  }

  Future<void> _runOpening(ApprovalOpening o, bool approve, String note) => _run(
        () => approve ? _controller.approveOpening(o, note: note.isEmpty ? null : note) : _controller.rejectOpening(o, note: note),
        approve ? 'Opening ${o.openingCode} approved' : 'Opening ${o.openingCode} rejected',
        () => _runOpening(o, approve, note),
      );

  Future<void> _sign(ApprovalKickoff k, String role) async {
    final note = await showDecisionSheet(
      context,
      approve: true,
      title: 'Sign off the kickoff?',
      summary: '${k.jobTitle}, as ${roleLabel(role).toLowerCase()}',
      confirmLabel: 'Sign off',
    );
    if (note == null || !mounted) return;
    await _runSign(k, role);
  }

  Future<void> _runSign(ApprovalKickoff k, String role) =>
      _run(() => _controller.signKickoff(k, role), 'Signed off ${k.jobTitle}', () => _runSign(k, role));

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Approvals')),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 4);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your approvals.', onRetry: _controller.load);
            case LoadStatus.ready:
              return _body();
          }
        },
      ),
    );
  }

  Widget _body() {
    final c = _controller;
    return RefreshIndicator(
      onRefresh: c.load,
      child: c.total == 0
          ? ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              children: const [
                SizedBox(
                  height: 420,
                  child: EmptyState(
                    icon: Icons.verified_outlined,
                    title: 'Nothing to approve',
                    message: 'Offers, openings and kickoffs that need your decision will show up here.',
                  ),
                ),
              ],
            )
          : ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
              children: [
                if (c.refreshError != null)
                  const Padding(
                    padding: EdgeInsets.only(bottom: AppSpacing.md),
                    child: StatusChip(label: 'Could not refresh. Showing the last update.', tone: StatusTone.warning, icon: Icons.cloud_off_rounded),
                  ),
                if (c.offers.isNotEmpty) ...[
                  _Heading(key: const Key('heading-offers'), icon: Icons.verified_outlined, title: 'Offers', count: c.offers.length),
                  for (final o in c.offers) _OfferCard(offer: o, onDecide: (approve) => _offer(o, approve: approve), onCandidate: () => context.push(Routes.candidateCard(o.candidateId))),
                ],
                if (c.openings.isNotEmpty) ...[
                  _Heading(key: const Key('heading-openings'), icon: Icons.work_outline_rounded, title: 'Openings', count: c.openings.length),
                  for (final o in c.openings) _OpeningCard(opening: o, onDecide: (approve) => _opening(o, approve: approve)),
                ],
                if (c.kickoffs.isNotEmpty) ...[
                  _Heading(key: const Key('heading-kickoffs'), icon: Icons.flag_outlined, title: 'Job kickoffs', count: c.kickoffs.length),
                  for (final k in c.kickoffs) _KickoffCard(kickoff: k, onSign: (role) => _sign(k, role)),
                ],
              ],
            ),
    );
  }
}

/// "HiringManager" to "Hiring manager".
String roleLabel(String role) => switch (role) {
      'HiringManager' => 'Hiring manager',
      'Recruiter' => 'Recruiter',
      'Coordinator' => 'Coordinator',
      _ => role,
    };

class _Heading extends StatelessWidget {
  const _Heading({super.key, required this.icon, required this.title, required this.count});

  final IconData icon;
  final String title;
  final int count;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Padding(
      padding: const EdgeInsets.only(top: AppSpacing.lg, bottom: AppSpacing.md),
      child: Semantics(
        header: true,
        child: Row(
          children: [
            Icon(icon, size: 20, color: t.accent),
            const SizedBox(width: AppSpacing.sm),
            Expanded(child: Text(title, style: Theme.of(context).textTheme.titleMedium)),
            StatusChip(label: '$count', tone: StatusTone.brand),
          ],
        ),
      ),
    );
  }
}

class _CardShell extends StatelessWidget {
  const _CardShell({required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: AppSpacing.sm),
        child: Card(child: Padding(padding: const EdgeInsets.all(AppSpacing.lg), child: child)),
      );
}

class _DecisionButtons extends StatelessWidget {
  const _DecisionButtons({required this.subject, required this.onApprove, required this.onReject});

  final String subject;
  final VoidCallback onApprove;
  final VoidCallback onReject;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Row(
      children: [
        Expanded(
          child: Semantics(
            label: 'Reject $subject',
            button: true,
            excludeSemantics: true,
            onTap: onReject,
            child: OutlinedButton.icon(
              key: const Key('decision-reject'),
              style: OutlinedButton.styleFrom(foregroundColor: t.danger, side: BorderSide(color: t.danger), minimumSize: const Size(0, AppSpacing.touchTarget)),
              onPressed: onReject,
              icon: const Icon(Icons.close_rounded, size: 20),
              label: const Text('Reject'),
            ),
          ),
        ),
        const SizedBox(width: AppSpacing.md),
        Expanded(
          child: Semantics(
            label: 'Approve $subject',
            button: true,
            excludeSemantics: true,
            onTap: onApprove,
            child: FilledButton.icon(
              key: const Key('decision-approve'),
              style: FilledButton.styleFrom(minimumSize: const Size(0, AppSpacing.touchTarget)),
              onPressed: onApprove,
              icon: const Icon(Icons.check_rounded, size: 20),
              label: const Text('Approve'),
            ),
          ),
        ),
      ],
    );
  }
}

class _OfferCard extends StatelessWidget {
  const _OfferCard({required this.offer, required this.onDecide, required this.onCandidate});

  final ApprovalOffer offer;
  final void Function(bool approve) onDecide;
  final VoidCallback onCandidate;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final pay = offer.compensationLabel;
    return KeyedSubtree(
      key: Key('offer-${offer.offerId}'),
      child: _CardShell(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            InkWell(
              onTap: onCandidate,
              borderRadius: AppRadius.mdAll,
              child: Semantics(
                button: true,
                label: 'Open ${offer.candidateName}',
                excludeSemantics: true,
                child: Row(
                  children: [
                    Avatar(name: offer.candidateName, size: 44),
                    const SizedBox(width: AppSpacing.md),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(offer.candidateName, style: text.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis),
                          Text([offer.jobTitle, if (offer.jobLocation != null) offer.jobLocation!].join('  ·  '), style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 2, overflow: TextOverflow.ellipsis),
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: AppSpacing.md),
            Wrap(
              spacing: 6,
              runSpacing: 6,
              children: [
                if (pay != null) StatusChip(label: pay, tone: StatusTone.brand, icon: Icons.payments_outlined),
                StatusChip(label: 'Starts ${DateFormat.MMMd().format(offer.startDate.toLocal())}', tone: StatusTone.neutral, icon: Icons.event_outlined),
                StatusChip(label: 'Submitted ${relativeTime(offer.submittedAt)}', tone: StatusTone.neutral),
              ],
            ),
            const SizedBox(height: AppSpacing.lg),
            _DecisionButtons(subject: 'the offer for ${offer.candidateName}', onApprove: () => onDecide(true), onReject: () => onDecide(false)),
          ],
        ),
      ),
    );
  }
}

class _OpeningCard extends StatelessWidget {
  const _OpeningCard({required this.opening, required this.onDecide});

  final ApprovalOpening opening;
  final void Function(bool approve) onDecide;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return KeyedSubtree(
      key: Key('opening-${opening.openingId}'),
      child: _CardShell(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(opening.jobTitle, style: text.titleSmall),
            Text([if (opening.jobLocation != null) opening.jobLocation!, 'Requested ${relativeTime(opening.requestedAt)}'].join('  ·  '), style: text.bodySmall?.copyWith(color: t.textMuted)),
            const SizedBox(height: AppSpacing.sm),
            Align(alignment: Alignment.centerLeft, child: StatusChip(label: 'Opening ${opening.openingCode}', tone: StatusTone.neutral, icon: Icons.tag_rounded)),
            const SizedBox(height: AppSpacing.lg),
            _DecisionButtons(subject: 'the opening ${opening.openingCode} for ${opening.jobTitle}', onApprove: () => onDecide(true), onReject: () => onDecide(false)),
          ],
        ),
      ),
    );
  }
}

class _KickoffCard extends StatelessWidget {
  const _KickoffCard({required this.kickoff, required this.onSign});

  final ApprovalKickoff kickoff;
  final void Function(String role) onSign;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return KeyedSubtree(
      key: Key('kickoff-${kickoff.jobId}'),
      child: _CardShell(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(kickoff.jobTitle, style: text.titleSmall),
            if (kickoff.jobLocation != null) Text(kickoff.jobLocation!, style: text.bodySmall?.copyWith(color: t.textMuted)),
            if (kickoff.objectives.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.sm),
              Text('Objectives', style: text.labelMedium?.copyWith(color: t.textMuted)),
              Text(kickoff.objectives, style: text.bodyMedium, maxLines: 4, overflow: TextOverflow.ellipsis),
            ],
            if (kickoff.qualifications.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.sm),
              Text('Qualifications', style: text.labelMedium?.copyWith(color: t.textMuted)),
              Text(kickoff.qualifications, style: text.bodyMedium, maxLines: 4, overflow: TextOverflow.ellipsis),
            ],
            const SizedBox(height: AppSpacing.sm),
            Align(alignment: Alignment.centerLeft, child: StatusChip(label: '${kickoff.signedCount} signed so far', tone: StatusTone.neutral)),
            const SizedBox(height: AppSpacing.lg),
            for (final role in kickoff.rolesToSign)
              Padding(
                padding: const EdgeInsets.only(bottom: AppSpacing.xs),
                child: Semantics(
                  label: 'Sign off ${kickoff.jobTitle} as ${roleLabel(role).toLowerCase()}',
                  button: true,
                  excludeSemantics: true,
                  onTap: () => onSign(role),
                  child: FilledButton.icon(
                    key: Key('sign-$role'),
                    style: FilledButton.styleFrom(minimumSize: const Size(double.infinity, AppSpacing.touchTarget)),
                    onPressed: () => onSign(role),
                    icon: const Icon(Icons.draw_outlined, size: 20),
                    label: Text('Sign off as ${roleLabel(role).toLowerCase()}'),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
