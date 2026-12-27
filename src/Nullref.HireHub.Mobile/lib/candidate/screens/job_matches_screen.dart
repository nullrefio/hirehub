import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/api/api_exception.dart';
import '../../core/util/load_status.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/status_chip.dart';
import '../../core/widgets/state_views.dart';
import '../models/job_match_models.dart';
import '../services/candidate_api.dart';
import '../services/job_matches_controller.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/job_match_widgets.dart';
import '../widgets/refer_sheet.dart';

/// "Assignments that match you": the open jobs of the agency that fit the candidate's availability
/// and preferences, best first. A card opens the job's details with "I'm interested".
class CandidateJobMatchesScreen extends StatefulWidget {
  const CandidateJobMatchesScreen({super.key});

  @override
  State<CandidateJobMatchesScreen> createState() => _CandidateJobMatchesScreenState();
}

class _CandidateJobMatchesScreenState extends State<CandidateJobMatchesScreen> {
  late final JobMatchesController _controller = JobMatchesController(context.read<CandidateApi>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _editAvailability() async {
    await context.push<void>(Routes.availability);
    if (mounted) await _controller.load();
  }

  Future<void> _open(JobMatch match) async {
    final application = await showJobMatchSheet(context, match: match, controller: _controller);
    if (application != null && mounted) await context.push<void>(Routes.application(application));
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Job matches')),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 4);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your matches.', onRetry: _controller.load);
            case LoadStatus.ready:
              return RefreshIndicator(onRefresh: _controller.load, child: _body());
          }
        },
      ),
    );
  }

  Widget _body() {
    if (!_controller.hasAvailability) {
      return _centered(EmptyState(
        icon: Icons.event_available_outlined,
        title: 'Tell us when you can work',
        message: 'Add your dates, states, specialty and pay in Availability & preferences and we will show the assignments that fit.',
        actionLabel: 'Set availability',
        onAction: _editAvailability,
      ));
    }
    if (_controller.items.isEmpty) {
      return _centered(EmptyState(
        icon: Icons.search_off_rounded,
        title: 'No matches right now',
        message: 'Nothing open fits your answers today. We will tell you when something does. You can widen your dates, states or pay in Availability & preferences.',
        actionLabel: 'Review preferences',
        onAction: _editAvailability,
      ));
    }
    final items = _controller.items;
    return ListView(
      key: const Key('job-match-list'),
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
        for (final m in items) ...[
          JobMatchCard(match: m, onTap: () => _open(m)),
          const SizedBox(height: AppSpacing.sm),
        ],
        if (_controller.hasMore)
          Builder(builder: (context) {
            WidgetsBinding.instance.addPostFrameCallback((_) => _controller.loadMore());
            return const Padding(padding: EdgeInsets.all(AppSpacing.lg), child: Center(child: CircularProgressIndicator()));
          }),
        TextButton(key: const Key('edit-preferences'), onPressed: _editAvailability, child: const Text('Change my preferences')),
      ],
    );
  }

  /// The empty states scroll too, so pull to refresh works on them.
  Widget _centered(Widget child) => LayoutBuilder(
        builder: (context, box) => ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          children: [SizedBox(height: box.maxHeight, child: child)],
        ),
      );
}

/// Opens the job's details. Completes with the application id when the person asks to see their
/// application after "I'm interested", otherwise null.
Future<String?> showJobMatchSheet(BuildContext context, {required JobMatch match, required JobMatchesController controller}) =>
    showModalBottomSheet<String>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      useSafeArea: true,
      builder: (ctx) => JobMatchSheet(match: match, controller: controller),
    );

enum _Outcome { none, sending, interested, already, resumeRequired, questionsRequired, closed, failed }

class JobMatchSheet extends StatefulWidget {
  const JobMatchSheet({super.key, required this.match, required this.controller});

  final JobMatch match;
  final JobMatchesController controller;

  @override
  State<JobMatchSheet> createState() => _JobMatchSheetState();
}

class _JobMatchSheetState extends State<JobMatchSheet> {
  _Outcome _outcome = _Outcome.none;
  String? _message;
  String? _applicationId;

  JobMatch get _m => widget.match;

  Future<bool> _confirm() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        key: const Key('interest-confirm'),
        title: const Text("I'm interested"),
        content: Text('Your agency will get your profile and the resume you have on file for ${_m.title}. You can follow it under Applications.'),
        actions: [
          TextButton(key: const Key('interest-cancel'), onPressed: () => Navigator.pop(ctx, false), child: const Text('Not now')),
          FilledButton(key: const Key('interest-send'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Send')),
        ],
      ),
    );
    return ok == true;
  }

  Future<void> _interested() async {
    if (_outcome == _Outcome.sending || !await _confirm() || !mounted) return;
    setState(() {
      _outcome = _Outcome.sending;
      _message = null;
    });
    try {
      final result = await context.read<CandidateApi>().expressInterest(_m.jobId);
      widget.controller.markInterested(_m.jobId, result.applicationId);
      if (!mounted) return;
      setState(() {
        _applicationId = result.applicationId;
        _outcome = result.alreadyInterested ? _Outcome.already : _Outcome.interested;
      });
    } on ApiException catch (e) {
      if (e.status == 409) {
        // The server says a live application exists: the same as an idempotent repeat.
        await widget.controller.load();
        if (mounted) setState(() => _outcome = _Outcome.already);
        return;
      }
      if (!mounted) return;
      setState(() {
        _message = e.message;
        _outcome = switch ((e.status, e.code)) {
          (422, 'resume_required') => _Outcome.resumeRequired,
          (422, 'questions_required') => _Outcome.questionsRequired,
          (404, _) => _Outcome.closed,
          _ => _Outcome.failed,
        };
      });
      if (e.status == 404) widget.controller.remove(_m.jobId);
    } catch (_) {
      if (mounted) {
        setState(() {
          _message = 'Something went wrong. Try again.';
          _outcome = _Outcome.failed;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final m = _m;
    final interested = m.alreadyInterested || _outcome == _Outcome.interested || _outcome == _Outcome.already;
    final applicationId = _applicationId ?? m.applicationId;
    final rows = <(String, String)>[
      if (m.specialty != null) ('Specialty', m.specialty!),
      if (m.shift != null) ('Shift', m.shift!),
      if (m.employmentType != null) ('Type', m.employmentType!),
      if (m.startDate != null) ('Starts', dayLabel(m.startDate!)),
      if (m.durationLabel != null) ('Length', m.durationLabel!),
      if (m.payLabel != null) ('Pay', m.payLabel!),
      if (m.postedAt != null) ('Posted', dateLabel(m.postedAt!)),
    ];
    return SingleChildScrollView(
      key: const Key('job-match-sheet'),
      padding: const EdgeInsets.fromLTRB(AppSpacing.xl, 0, AppSpacing.xl, AppSpacing.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(m.title, style: text.headlineSmall),
          if (m.whereLine.isNotEmpty) Padding(padding: const EdgeInsets.only(top: 2), child: Text(m.whereLine, style: text.bodyMedium?.copyWith(color: t.textMuted))),
          if (m.matchReasons.isNotEmpty) ...[
            const SizedBox(height: AppSpacing.md),
            Wrap(spacing: 6, runSpacing: 6, children: [for (final r in m.matchReasons) StatusChip(label: r, tone: StatusTone.brand)]),
          ],
          if (rows.isNotEmpty) ...[
            const SizedBox(height: AppSpacing.lg),
            for (final r in rows)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 4),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    SizedBox(width: 92, child: Text(r.$1, style: text.bodyMedium?.copyWith(color: t.textMuted))),
                    Expanded(child: Text(r.$2, style: text.bodyMedium)),
                  ],
                ),
              ),
          ],
          if (m.summary != null && m.summary!.trim().isNotEmpty) ...[
            const SizedBox(height: AppSpacing.lg),
            Text(m.summary!.trim(), key: const Key('job-summary'), style: text.bodyMedium),
          ],
          const SizedBox(height: AppSpacing.xl),
          _result(context, interested, applicationId),
          if (context.select<VersionGate, bool>((g) => g.featureEnabled('Referrals'))) ...[
            const SizedBox(height: AppSpacing.sm),
            TextButton.icon(
              key: const Key('refer-from-match'),
              onPressed: () => showReferSheet(context, jobId: m.jobId, jobTitle: m.title),
              icon: const Icon(Icons.group_add_outlined),
              label: const Text('Refer a colleague'),
            ),
          ],
        ],
      ),
    );
  }

  Widget _result(BuildContext context, bool interested, String? applicationId) {
    switch (_outcome) {
      case _Outcome.interested:
      case _Outcome.already:
        return _done(
          title: _outcome == _Outcome.already ? 'You already applied' : 'Your interest is sent',
          message: _outcome == _Outcome.already
              ? 'You have a live application for this job. Follow it under Applications.'
              : 'Your agency has your profile and resume and will get back to you. Follow it under Applications.',
          applicationId: applicationId,
        );
      case _Outcome.resumeRequired:
        return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          const NoticeCard(
            key: Key('interest-resume-required'),
            icon: Icons.description_outlined,
            tone: StatusTone.warning,
            title: 'A resume is needed first',
            message: 'We have no resume on file for you. Ask your recruiter to add yours, then tap I\'m interested again.',
          ),
          const SizedBox(height: AppSpacing.md),
          _interestButton(label: 'Try again'),
        ]);
      case _Outcome.questionsRequired:
        return const NoticeCard(
          key: Key('interest-questions-required'),
          icon: Icons.help_outline_rounded,
          tone: StatusTone.warning,
          title: 'This job asks a few questions',
          message: 'It cannot be sent in one tap. Ask your recruiter, or apply on your agency\'s careers page.',
        );
      case _Outcome.closed:
        return NoticeCard(
          key: const Key('interest-closed'),
          icon: Icons.lock_outline_rounded,
          tone: StatusTone.neutral,
          title: 'This job is no longer open',
          message: _message ?? 'It was filled or taken down. It is gone from your list.',
        );
      case _Outcome.failed:
        return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          NoticeCard(key: const Key('interest-failed'), icon: Icons.error_outline_rounded, tone: StatusTone.danger, title: 'Could not send it', message: _message ?? 'Try again.'),
          const SizedBox(height: AppSpacing.md),
          _interestButton(label: 'Try again'),
        ]);
      case _Outcome.none:
      case _Outcome.sending:
        if (interested) {
          return _done(title: 'You are interested', message: 'You already have an application for this job.', applicationId: applicationId);
        }
        return _interestButton(label: "I'm interested");
    }
  }

  Widget _interestButton({required String label}) => FilledButton(
        key: const Key('interest-button'),
        onPressed: _outcome == _Outcome.sending ? null : _interested,
        child: _outcome == _Outcome.sending
            ? SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.4, color: Theme.of(context).colorScheme.onPrimary))
            : Text(label),
      );

  Widget _done({required String title, required String message, String? applicationId}) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          NoticeCard(key: const Key('interest-done'), icon: Icons.check_circle_outline_rounded, tone: StatusTone.success, title: title, message: message),
          if (applicationId != null) ...[
            const SizedBox(height: AppSpacing.md),
            OutlinedButton(key: const Key('view-application'), onPressed: () => Navigator.pop(context, applicationId), child: const Text('View application')),
          ],
        ],
      );
}
