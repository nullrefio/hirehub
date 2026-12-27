import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/credential_checklist.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/state_views.dart';
import '../models/candidate_models.dart';
import '../services/candidate_api.dart';
import '../services/device_actions.dart';
import '../services/load_controller.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/letter_text.dart';
import '../widgets/refer_sheet.dart';

/// One application: where it stands (candidate-facing stages only), what needs an answer, the
/// interviews coming up, the job, and "Message recruiter".
class CandidateApplicationDetailScreen extends StatefulWidget {
  const CandidateApplicationDetailScreen({super.key, required this.applicationId});

  final String applicationId;

  @override
  State<CandidateApplicationDetailScreen> createState() => _CandidateApplicationDetailScreenState();
}

class _CandidateApplicationDetailScreenState extends State<CandidateApplicationDetailScreen> {
  late final CandidateApi _api = context.read<CandidateApi>();
  late final LoadController<ApplicationDetail> _controller = LoadController(() => _api.application(widget.applicationId))..load();
  bool _opening = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _open(String location) async {
    await context.push<void>(location);
    if (mounted) await _controller.load();
  }

  /// Opens the existing conversation about this application, or the compose screen for a new one.
  Future<void> _messageRecruiter(CandidateApplication app) async {
    if (_opening) return;
    setState(() => _opening = true);
    try {
      final existing = (await _api.conversations(ticketId: app.id)).where((c) => c.ticketId == app.id).firstOrNull;
      if (!mounted) return;
      await context.push<void>(existing != null ? Routes.candidateConversationOf(existing.conversationId) : Routes.compose(ticketId: app.id, jobTitle: app.jobTitle));
    } catch (e) {
      if (mounted) showRetry(context, errorText(e), () => _messageRecruiter(app));
    } finally {
      if (mounted) setState(() => _opening = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final detail = _controller.data;
        return Scaffold(
          appBar: AppBar(title: const Text('Application')),
          bottomNavigationBar: detail == null
              ? null
              : DecoratedBox(
                  decoration: BoxDecoration(color: context.tokens.surface, border: Border(top: BorderSide(color: context.tokens.border))),
                  child: SafeArea(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.sm),
                      child: FilledButton.icon(
                        key: const Key('message-recruiter'),
                        onPressed: _opening ? null : () => _messageRecruiter(detail.application),
                        icon: const Icon(Icons.chat_bubble_outline_rounded),
                        label: const Text('Message recruiter'),
                      ),
                    ),
                  ),
                ),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 4),
            LoadStatus.error => _controller.errorStatus == 404
                ? const EmptyState(icon: Icons.search_off_rounded, title: 'Application not found', message: 'This application is no longer available.')
                : ErrorState(message: _controller.error ?? 'We could not load this application.', onRetry: _controller.load),
            LoadStatus.ready => RefreshIndicator(onRefresh: _controller.load, child: _Body(detail: detail!, hint: _controller.refreshError != null, onOpen: _open)),
          },
        );
      },
    );
  }
}

class _Body extends StatelessWidget {
  const _Body({required this.detail, required this.hint, required this.onOpen});

  final ApplicationDetail detail;
  final bool hint;
  final void Function(String location) onOpen;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final app = detail.application;
    final job = detail.job;
    final checklist = detail.credentialChecklist;
    final wallet = context.select<VersionGate, bool>((g) => g.featureEnabled('CredentialWallet'));
    final facts = <(String, String)>[
      if (job.specialty != null && job.specialty!.isNotEmpty) ('Specialty', job.specialty!),
      if (job.employmentType != null && job.employmentType!.isNotEmpty) ('Type', job.employmentType!),
      if (job.shift != null && job.shift!.isNotEmpty) ('Shift', job.shift!),
      if (job.startDate != null) ('Start date', dateLabel(job.startDate!)),
      if (job.durationWeeks != null) ('Duration', '${job.durationWeeks} weeks'),
    ];
    final about = [job.summary, job.description].where((s) => s != null && s.trim().isNotEmpty).map((s) => plainFromHtml(s!)).where((s) => s.isNotEmpty).toList();
    return ListView(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        if (hint) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
        Card(
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Semantics(header: true, child: Text(app.jobTitle, style: text.headlineSmall)),
                if (app.place.isNotEmpty) Text(app.place, style: text.bodyMedium?.copyWith(color: t.textMuted)),
                const SizedBox(height: AppSpacing.md),
                Wrap(
                  spacing: 10,
                  runSpacing: 6,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    StageBadge(label: app.stageLabel, kind: app.stageKind),
                    Text('Applied ${dateLabel(app.appliedAt)}', style: text.bodySmall?.copyWith(color: t.textFaint)),
                  ],
                ),
                if (app.contactName != null && app.contactName!.isNotEmpty) ...[
                  const SizedBox(height: AppSpacing.md),
                  Row(
                    children: [
                      Icon(Icons.person_outline_rounded, size: 18, color: t.textMuted),
                      const SizedBox(width: 6),
                      Expanded(child: Text('Your contact: ${app.contactName}', style: text.bodyMedium)),
                    ],
                  ),
                ],
              ],
            ),
          ),
        ),
        if (app.stageKind.isClosed && app.outcomeReasonName != null && app.outcomeReasonName!.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.md),
          NoticeCard(
            icon: Icons.info_outline_rounded,
            title: app.stageLabel,
            message: app.outcomeReasonName!,
            tone: app.stageKind == CandidateStageKind.hired ? StatusTone.success : StatusTone.neutral,
          ),
        ],
        if (app.pendingActions.isNotEmpty) ...[
          const SectionTitle('Needs your attention'),
          for (final a in app.pendingActions) ...[
            AttentionCard(
              key: Key('attention-${a.referenceId}'),
              kind: a.kind,
              jobTitle: app.jobTitle,
              expiresAt: a.expiresAt,
              onTap: () => onOpen(a.kind == PendingActionKind.scheduleInterview ? Routes.slotOffer(a.referenceId) : Routes.offer(a.referenceId)),
            ),
            const SizedBox(height: AppSpacing.sm),
          ],
        ],
        if (checklist != null && !checklist.isEmpty) ...[
          const SectionTitle('Documents for this job'),
          CredentialChecklistCard(
            key: const Key('credential-checklist'),
            checklist: checklist,
            // A document that still needs doing opens the add flow on its type; one on file opens it.
            onTapItem: wallet
                ? (item) => onOpen(item.credentialId != null && item.isDone ? Routes.document(item.credentialId!) : Routes.documentNewOfType(item.credentialTypeId))
                : null,
          ),
        ],
        if (detail.upcomingInterviews.isNotEmpty) ...[
          const SectionTitle('Upcoming interviews'),
          for (final i in detail.upcomingInterviews) _InterviewTile(interview: i),
        ],
        if (detail.timeline.isNotEmpty) ...[
          const SectionTitle('Progress'),
          Card(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(AppSpacing.lg, AppSpacing.lg, AppSpacing.lg, AppSpacing.xs),
              child: StageTimeline(entries: detail.timeline),
            ),
          ),
        ],
        if (context.select<VersionGate, bool>((g) => g.featureEnabled('Referrals')) && job.jobId != null) ...[
          const SectionTitle('Know someone who would fit?'),
          Card(
            child: ListTile(
              key: const Key('refer-colleague'),
              leading: const Icon(Icons.group_add_outlined),
              title: const Text('Refer a colleague'),
              subtitle: Text('Share ${app.jobTitle} and see how it goes.'),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => showReferSheet(context, jobId: job.jobId, jobTitle: app.jobTitle),
            ),
          ),
        ],
        const SectionTitle('The job'),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                for (final f in facts)
                  Padding(
                    padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                    child: Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        SizedBox(width: 104, child: Text(f.$1, style: text.bodyMedium?.copyWith(color: t.textMuted))),
                        Expanded(child: Text(f.$2, style: text.bodyMedium)),
                      ],
                    ),
                  ),
                for (final p in about) ...[
                  if (facts.isNotEmpty || p != about.first) const SizedBox(height: AppSpacing.sm),
                  Text(p, style: text.bodyMedium),
                ],
                if (facts.isEmpty && about.isEmpty) Text('No more details were shared for this job.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
              ],
            ),
          ),
        ),
      ],
    );
  }
}

class _InterviewTile extends StatelessWidget {
  const _InterviewTile({required this.interview});

  final UpcomingInterview interview;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final link = LinkLauncher.webLink(interview.location);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Row(
          children: [
            const BrandIconTile(icon: Icons.event_rounded, size: 44),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(dayLabel(interview.start), style: text.titleSmall),
                  Text(timeRangeLabel(interview.start, interview.end), style: text.bodyMedium),
                  if (interview.location != null && interview.location!.isNotEmpty && link == null)
                    Text(interview.location!, style: text.bodySmall?.copyWith(color: t.textMuted)),
                ],
              ),
            ),
            if (link != null)
              FilledButton(
                key: const Key('join-upcoming'),
                onPressed: () => context.read<LinkLauncher>().open(link.toString()),
                child: const Text('Join'),
              ),
          ],
        ),
      ),
    );
  }
}
