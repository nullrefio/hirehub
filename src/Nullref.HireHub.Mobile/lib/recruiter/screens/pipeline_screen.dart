import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/recruiter_models.dart';
import '../services/jobs_controller.dart';
import '../services/load_status.dart';
import '../services/recruiter_api.dart';

/// The board colour of a stage by its position, so the same stage keeps its colour everywhere.
BoardColor stageColorFor(int index) => BoardColor.values[index % BoardColor.values.length];

/// Recruiter "Pipeline" tab: my open jobs with the number of candidates in each stage.
class RecruiterPipelineScreen extends StatefulWidget {
  const RecruiterPipelineScreen({super.key});

  @override
  State<RecruiterPipelineScreen> createState() => _RecruiterPipelineScreenState();
}

class _RecruiterPipelineScreenState extends State<RecruiterPipelineScreen> {
  late final JobsController _controller = JobsController(api: context.read<RecruiterApi>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: const HireHubAppBar(title: 'Pipeline'),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 4);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your jobs.', onRetry: _controller.load);
            case LoadStatus.ready:
              if (_controller.jobs.isEmpty) {
                return RefreshIndicator(
                  onRefresh: _controller.load,
                  child: LayoutBuilder(
                    builder: (context, c) => SingleChildScrollView(
                      physics: const AlwaysScrollableScrollPhysics(),
                      child: SizedBox(
                        height: c.maxHeight,
                        child: const EmptyState(
                          icon: Icons.view_kanban_rounded,
                          title: 'No open jobs yet',
                          message: 'Jobs you own or work on will show up here with their candidates, stage by stage.',
                        ),
                      ),
                    ),
                  ),
                );
              }
              return RefreshIndicator(
                onRefresh: _controller.load,
                child: ListView.separated(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                  itemCount: _controller.jobs.length,
                  separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.md),
                  itemBuilder: (context, i) => _JobTile(job: _controller.jobs[i]),
                ),
              );
          }
        },
      ),
    );
  }
}

class _JobTile extends StatelessWidget {
  const _JobTile({required this.job});

  final RecruiterJob job;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final stages = [...job.stages]..sort((a, b) => a.ordinal.compareTo(b.ordinal));
    final active = [for (var i = 0; i < stages.length; i++) if (stages[i].kind == StageKind.active) (stages[i], i)];
    final summary = '${job.title}, ${job.activeCount} active candidates';
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        key: Key('job-${job.jobId}'),
        onTap: () => context.push(Routes.jobBoard(job.jobId)),
        child: Semantics(
          button: true,
          label: summary,
          excludeSemantics: true,
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(job.title, style: text.titleMedium),
                          if (job.place.isNotEmpty) Text(job.place, style: text.bodySmall?.copyWith(color: t.textMuted)),
                        ],
                      ),
                    ),
                    const SizedBox(width: AppSpacing.md),
                    Column(
                      crossAxisAlignment: CrossAxisAlignment.end,
                      children: [
                        Text('${job.activeCount}', style: text.headlineSmall?.copyWith(color: t.accent)),
                        Text('active', style: text.bodySmall?.copyWith(color: t.textMuted)),
                      ],
                    ),
                  ],
                ),
                if (job.isConfidential || job.specialty != null || job.myRoles.isNotEmpty) ...[
                  const SizedBox(height: AppSpacing.sm),
                  Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: [
                      if (job.isConfidential) const StatusChip(label: 'Confidential', tone: StatusTone.warning, icon: Icons.visibility_off_outlined),
                      if (job.specialty != null) StatusChip(label: job.specialty!, tone: StatusTone.neutral),
                      for (final r in job.myRoles) StatusChip(label: _roleLabel(r), tone: StatusTone.brand),
                    ],
                  ),
                ],
                if (active.isNotEmpty) ...[
                  const SizedBox(height: AppSpacing.md),
                  Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: [for (final (s, i) in active) StageChip(label: '${s.name}  ${s.count}', color: stageColorFor(i))],
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }

  static String _roleLabel(String role) => switch (role) {
        'HiringManager' => 'Hiring manager',
        _ => role,
      };
}
