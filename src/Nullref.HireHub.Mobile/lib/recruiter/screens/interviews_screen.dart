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
import '../services/contact_actions.dart';
import '../services/interviews_controller.dart';
import '../services/load_status.dart';
import '../services/recruiter_api.dart';
import '../widgets/feedback.dart';
import '../widgets/format.dart';

/// My interviews for today and the coming week: the scorecards I still owe first, then each day.
/// Every card has the join link (when there is one), the candidate and the scorecard.
class RecruiterInterviewsScreen extends StatefulWidget {
  const RecruiterInterviewsScreen({super.key});

  @override
  State<RecruiterInterviewsScreen> createState() => _RecruiterInterviewsScreenState();
}

class _RecruiterInterviewsScreenState extends State<RecruiterInterviewsScreen> {
  late final InterviewsController _controller = InterviewsController(api: context.read<RecruiterApi>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _join(RecruiterInterview i) async {
    final ok = await context.read<ContactLauncher>().openLink(i.joinUrl!);
    if (!ok && mounted) showInfo(context, 'The join link could not be opened.');
  }

  Future<void> _scorecard(RecruiterInterview i) async {
    await context.push<void>(Routes.scorecard(i.interviewPanelId));
    if (mounted) await _controller.load();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Interviews')),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 4);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your interviews.', onRetry: _controller.load);
            case LoadStatus.ready:
              return _body(context);
          }
        },
      ),
    );
  }

  Widget _body(BuildContext context) {
    final c = _controller;
    final due = c.data!.scorecardsDue;
    final days = c.byDay;
    final t = context.tokens;
    return RefreshIndicator(
      onRefresh: c.load,
      child: (due.isEmpty && days.isEmpty)
          ? ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              children: const [
                SizedBox(
                  height: 420,
                  child: EmptyState(
                    icon: Icons.event_available_outlined,
                    title: 'No interviews this week',
                    message: 'Interviews you are on will show up here with the join link and your scorecard.',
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
                if (due.isNotEmpty) ...[
                  _DayHeading(key: const Key('heading-due'), title: 'Scorecards due', icon: Icons.rate_review_outlined, count: due.length),
                  for (final i in due) _InterviewCard(key: Key('due-${i.interviewPanelId}'), item: i, onJoin: null, onScorecard: () => _scorecard(i), onCandidate: () => context.push(Routes.candidateCard(i.candidateId))),
                ],
                for (final day in days) ...[
                  _DayHeading(key: Key('day-${day.key.toIso8601String()}'), title: _dayLabel(day.key), icon: Icons.event_rounded, count: day.value.length),
                  for (final i in day.value)
                    _InterviewCard(
                      key: Key('interview-${i.interviewPanelId}'),
                      item: i,
                      onJoin: i.hasJoinUrl ? () => _join(i) : null,
                      onScorecard: () => _scorecard(i),
                      onCandidate: () => context.push(Routes.candidateCard(i.candidateId)),
                    ),
                ],
                if (days.isEmpty)
                  Padding(
                    padding: const EdgeInsets.only(top: AppSpacing.lg),
                    child: Text('No interviews coming up this week.', style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: t.textMuted)),
                  ),
              ],
            ),
    );
  }

  String _dayLabel(DateTime day) {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final diff = day.difference(today).inDays;
    if (diff == 0) return 'Today';
    if (diff == 1) return 'Tomorrow';
    return DateFormat('EEEE, MMM d').format(day);
  }
}

class _DayHeading extends StatelessWidget {
  const _DayHeading({super.key, required this.title, required this.icon, required this.count});

  final String title;
  final IconData icon;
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

class _InterviewCard extends StatelessWidget {
  const _InterviewCard({super.key, required this.item, required this.onJoin, required this.onScorecard, required this.onCandidate});

  final RecruiterInterview item;
  final VoidCallback? onJoin;
  final VoidCallback onScorecard;
  final VoidCallback onCandidate;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final scorecard = switch (item.scorecardState) {
      ScorecardState.notAvailable => null,
      ScorecardState.notStarted => item.scorecardDue
          ? const StatusChip(label: 'Scorecard due', tone: StatusTone.warning, icon: Icons.rate_review_outlined)
          : const StatusChip(label: 'Scorecard not started', tone: StatusTone.neutral),
      ScorecardState.draft => const StatusChip(label: 'Scorecard draft', tone: StatusTone.warning, icon: Icons.edit_outlined),
      ScorecardState.submitted => const StatusChip(label: 'Scorecard submitted', tone: StatusTone.success, icon: Icons.check_circle_outline_rounded),
    };
    final scoreLabel = switch (item.scorecardState) {
      ScorecardState.submitted => 'View scorecard',
      ScorecardState.draft => 'Continue scorecard',
      _ => 'Scorecard',
    };
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
      child: Card(
        clipBehavior: Clip.antiAlias,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            InkWell(
              onTap: onCandidate,
              child: Semantics(
                button: true,
                label: '${item.candidateName}, ${clockTime(item.scheduledStart)} to ${clockTime(item.scheduledEnd)}, ${item.jobTitle}',
                excludeSemantics: true,
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(AppSpacing.lg, AppSpacing.md, AppSpacing.lg, AppSpacing.sm),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Avatar(name: item.candidateName, size: 44),
                      const SizedBox(width: AppSpacing.md),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(item.candidateName, style: text.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis),
                            Text('${clockTime(item.scheduledStart)} to ${clockTime(item.scheduledEnd)}${item.scorecardDue ? '  ·  ${dateTimeLabel(item.scheduledStart)}' : ''}', style: text.bodyMedium),
                            Text([item.jobTitle, if (item.stageName.isNotEmpty) item.stageName].join('  ·  '), style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 2, overflow: TextOverflow.ellipsis),
                            if (item.location != null) Text(item.location!, style: text.bodySmall?.copyWith(color: t.textMuted)),
                            if (item.otherInterviewers.isNotEmpty) Text('With ${item.otherInterviewers.join(', ')}', style: text.bodySmall?.copyWith(color: t.textFaint), maxLines: 2, overflow: TextOverflow.ellipsis),
                            if (scorecard != null) ...[const SizedBox(height: 6), scorecard],
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(AppSpacing.sm, 0, AppSpacing.sm, AppSpacing.xs),
              child: Wrap(
                spacing: AppSpacing.xs,
                children: [
                  if (onJoin != null)
                    Semantics(
                      label: 'Join the interview with ${item.candidateName}',
                      button: true,
                      excludeSemantics: true,
                      onTap: onJoin,
                      child: FilledButton.icon(key: Key('join-${item.interviewPanelId}'), onPressed: onJoin, icon: const Icon(Icons.videocam_rounded, size: 18), label: const Text('Join')),
                    ),
                  if (item.scorecardState != ScorecardState.notAvailable)
                    Semantics(
                      label: '$scoreLabel for ${item.candidateName}',
                      button: true,
                      excludeSemantics: true,
                      onTap: onScorecard,
                      child: TextButton.icon(key: Key('scorecard-${item.interviewPanelId}'), onPressed: onScorecard, icon: const Icon(Icons.rate_review_outlined, size: 18), label: Text(scoreLabel)),
                    ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
