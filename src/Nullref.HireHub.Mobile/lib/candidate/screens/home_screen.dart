import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/state_views.dart';
import '../../core/models/availability_models.dart';
import '../models/candidate_models.dart';
import '../models/job_match_models.dart';
import '../services/candidate_api.dart';
import '../services/job_matches_controller.dart';
import '../services/load_controller.dart';
import '../widgets/job_match_widgets.dart';
import 'job_matches_screen.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/agency_switcher.dart';
import '../widgets/greeting_header.dart';

/// Candidate "Home" tab: the agency greeting, "Needs your attention" (pick an interview time,
/// respond to an offer) and the active applications with their candidate-facing stage.
class CandidateHomeScreen extends StatefulWidget {
  const CandidateHomeScreen({super.key});

  @override
  State<CandidateHomeScreen> createState() => _CandidateHomeScreenState();
}

class _CandidateHomeScreenState extends State<CandidateHomeScreen> with WidgetsBindingObserver {
  late final LoadController<CandidateHome> _controller = LoadController(context.read<CandidateApi>().home)..load();

  /// "Assignments that match you": a failure here never gets in the way of the rest of Home.
  late final JobMatchesController _matches = JobMatchesController(context.read<CandidateApi>());

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _matches.load();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) _reload();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _controller.dispose();
    _matches.dispose();
    super.dispose();
  }

  Future<void> _reload() async {
    await Future.wait([_controller.load(), _matches.load()]);
  }

  Future<void> _open(String location) async {
    await context.push<void>(location);
    if (mounted) await _reload();
  }

  Future<void> _openMatch(JobMatch match) async {
    final application = await showJobMatchSheet(context, match: match, controller: _matches);
    if (application != null && mounted) await _open(Routes.application(application));
  }

  bool _confirming = false;

  /// "Still accurate" on the availability card: restarts the 30-day clock and drops the card.
  Future<void> _confirmAvailability() async {
    if (_confirming) return;
    setState(() => _confirming = true);
    try {
      await context.read<CandidateApi>().confirmAvailability();
      if (!mounted) return;
      showInfo(context, 'Thanks, your availability is confirmed.');
      await _controller.load();
    } catch (e) {
      if (mounted) showRetry(context, errorText(e), _confirmAvailability);
    } finally {
      if (mounted) setState(() => _confirming = false);
    }
  }

  Widget _matchesSection() {
    if (_matches.status != LoadStatus.ready) return const SizedBox.shrink();
    if (!_matches.hasAvailability) {
      return Padding(
        padding: const EdgeInsets.only(top: AppSpacing.xl),
        child: NoticeCard(
          key: const Key('matches-setup-card'),
          icon: Icons.auto_awesome_outlined,
          tone: StatusTone.brand,
          title: 'Get matched to assignments',
          message: 'Tell us your dates, states and pay and we will show the jobs that fit.',
          child: OutlinedButton(key: const Key('matches-set-availability'), onPressed: () => _open(Routes.availability), child: const Text('Set availability')),
        ),
      );
    }
    if (_matches.items.isEmpty) return const SizedBox.shrink();
    final top = _matches.items.take(3).toList();
    return Column(
      key: const Key('matches-section'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        SectionTitle(
          'Assignments that match you',
          trailing: TextButton(key: const Key('see-all-matches'), onPressed: () => _open(Routes.jobMatches), child: const Text('See all')),
        ),
        for (final m in top) ...[
          JobMatchCard(match: m, compact: true, onTap: () => _openMatch(m)),
          const SizedBox(height: AppSpacing.sm),
        ],
      ],
    );
  }

  String _locationOf(AttentionItem item) =>
      item.kind == PendingActionKind.scheduleInterview ? Routes.slotOffer(item.referenceId) : Routes.offer(item.referenceId);

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: const HireHubAppBar(title: 'Home'),
      // The agency switcher stays above every state (loading, error, content): a candidate whose
      // current agency fails to load can still switch to another.
      body: Column(
        children: [
          const AgencySwitcherChip(),
          Expanded(child: _content()),
        ],
      ),
    );
  }

  Widget _content() {
    return ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const _HomeSkeleton();
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your home screen.', onRetry: _controller.load);
            case LoadStatus.ready:
              final home = _controller.data!;
              return RefreshIndicator(
                onRefresh: _reload,
                child: ListView(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                  children: [
                    if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
                    CandidateGreeting(firstName: home.firstName, agencyName: home.companyName, logoUrl: home.companyLogoUrl),
                    if (home.needsAttention.isNotEmpty) ...[
                      const SectionTitle('Needs your attention'),
                      for (final item in home.needsAttention) ...[
                        AttentionCard(
                          key: Key('attention-${item.referenceId}'),
                          kind: item.kind,
                          jobTitle: item.jobTitle,
                          expiresAt: item.expiresAt,
                          onTap: () => _open(_locationOf(item)),
                        ),
                        const SizedBox(height: AppSpacing.sm),
                      ],
                    ],
                    if (home.availability?.isStale == true && context.select<VersionGate, bool>((g) => g.featureEnabled('Availability'))) ...[
                      const SizedBox(height: AppSpacing.sm),
                      _AvailabilityCard(prompt: home.availability!, busy: _confirming, onConfirm: _confirmAvailability, onUpdate: () => _open(Routes.availability)),
                    ],
                    if (context.select<VersionGate, bool>((g) => g.featureEnabled('JobMatches')))
                      ListenableBuilder(listenable: _matches, builder: (context, _) => _matchesSection()),
                    SectionTitle(
                      'Your applications',
                      trailing: home.activeApplications.isEmpty
                          ? null
                          : TextButton(
                              key: const Key('see-all-applications'),
                              onPressed: () => context.go(Routes.applications),
                              child: const Text('See all'),
                            ),
                    ),
                    if (home.activeApplications.isEmpty)
                      const _NothingActive()
                    else
                      for (final a in home.activeApplications) ...[
                        ApplicationCard(application: a, compact: true, onTap: () => _open(Routes.application(a.id))),
                        const SizedBox(height: AppSpacing.sm),
                      ],
                  ],
                ),
              );
          }
        },
      );
  }
}

/// "Is this still right?": the availability the candidate gave is more than 30 days old. One tap
/// confirms it; "Update" opens the screen.
class _AvailabilityCard extends StatelessWidget {
  const _AvailabilityCard({required this.prompt, required this.busy, required this.onConfirm, required this.onUpdate});

  final AvailabilityPrompt prompt;
  final bool busy;
  final VoidCallback onConfirm;
  final VoidCallback onUpdate;

  @override
  Widget build(BuildContext context) {
    final at = prompt.confirmedAt;
    return NoticeCard(
      key: const Key('availability-card'),
      icon: Icons.event_available_outlined,
      tone: StatusTone.brand,
      title: 'Is this still right?',
      message: at == null ? 'Check your availability and preferences are up to date.' : 'You last confirmed your availability on ${dateLabel(at)}.',
      child: Wrap(
        spacing: AppSpacing.sm,
        runSpacing: AppSpacing.sm,
        children: [
          FilledButton(key: const Key('availability-still-accurate'), onPressed: busy ? null : onConfirm, child: const Text('Still accurate')),
          OutlinedButton(key: const Key('availability-update'), onPressed: onUpdate, child: const Text('Update')),
        ],
      ),
    );
  }
}

class _NothingActive extends StatelessWidget {
  const _NothingActive();

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.xl),
        child: Row(
          children: [
            const BrandIconTile(icon: Icons.work_outline_rounded, size: 48),
            const SizedBox(width: AppSpacing.lg),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text('Nothing in progress', style: text.titleSmall),
                  Text('When you apply to a job, its progress shows up here.', style: text.bodySmall?.copyWith(color: t.textMuted)),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _HomeSkeleton extends StatelessWidget {
  const _HomeSkeleton();

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    Widget block(double height) => Container(
          height: height,
          decoration: BoxDecoration(color: t.bgElevated, borderRadius: AppRadius.lgAll),
        );
    return ExcludeSemantics(
      child: ListView(
        key: const Key('home-skeleton'),
        physics: const NeverScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.gutter),
        children: [
          block(88),
          const SizedBox(height: AppSpacing.xl),
          block(14),
          const SizedBox(height: AppSpacing.md),
          block(84),
          const SizedBox(height: AppSpacing.xl),
          block(14),
          const SizedBox(height: AppSpacing.md),
          block(92),
          const SizedBox(height: AppSpacing.sm),
          block(92),
        ],
      ),
    );
  }
}
