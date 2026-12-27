import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../core/util/load_status.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/state_views.dart';
import '../models/candidate_models.dart';
import '../services/candidate_api.dart';
import '../services/load_controller.dart';
import '../widgets/candidate_widgets.dart';

/// Candidate "Applications" tab: every application in the agency with its candidate-facing stage,
/// those needing an answer first, then the most recently updated.
class CandidateApplicationsScreen extends StatefulWidget {
  const CandidateApplicationsScreen({super.key});

  @override
  State<CandidateApplicationsScreen> createState() => _CandidateApplicationsScreenState();
}

class _CandidateApplicationsScreenState extends State<CandidateApplicationsScreen> {
  late final LoadController<List<CandidateApplication>> _controller = LoadController(context.read<CandidateApi>().applications)..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  List<CandidateApplication> _ordered(List<CandidateApplication> items) {
    final sorted = [...items]..sort((a, b) {
        final byAction = (b.pendingActions.isNotEmpty ? 1 : 0) - (a.pendingActions.isNotEmpty ? 1 : 0);
        return byAction != 0 ? byAction : b.lastUpdatedAt.compareTo(a.lastUpdatedAt);
      });
    return sorted;
  }

  Future<void> _open(CandidateApplication a) async {
    await context.push<void>(Routes.application(a.id));
    if (mounted) await _controller.load();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: HireHubAppBar(
        title: 'Applications',
        actions: [
          if (context.select<VersionGate, bool>((g) => g.featureEnabled('JobMatches')))
            TextButton.icon(
              key: const Key('open-job-matches'),
              onPressed: () => context.push<void>(Routes.jobMatches),
              icon: const Icon(Icons.auto_awesome_outlined, size: 18),
              label: const Text('Job matches'),
            ),
          const SizedBox(width: AppSpacing.sm),
        ],
      ),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 5);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your applications.', onRetry: _controller.load);
            case LoadStatus.ready:
              final items = _ordered(_controller.data!);
              return RefreshIndicator(
                onRefresh: _controller.load,
                child: items.isEmpty
                    ? ListView(
                        physics: const AlwaysScrollableScrollPhysics(),
                        children: const [
                          SizedBox(
                            height: 420,
                            child: EmptyState(
                              icon: Icons.work_outline_rounded,
                              title: 'No applications yet',
                              message: 'Applications you send through your agency show their progress here.',
                            ),
                          ),
                        ],
                      )
                    : ListView.separated(
                        physics: const AlwaysScrollableScrollPhysics(),
                        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                        itemCount: items.length + (_controller.refreshError != null ? 1 : 0),
                        separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.sm),
                        itemBuilder: (context, i) {
                          if (_controller.refreshError != null) {
                            if (i == 0) return const RefreshFailedHint();
                            i -= 1;
                          }
                          final a = items[i];
                          return ApplicationCard(application: a, onTap: () => _open(a));
                        },
                      ),
              );
          }
        },
      ),
    );
  }
}
