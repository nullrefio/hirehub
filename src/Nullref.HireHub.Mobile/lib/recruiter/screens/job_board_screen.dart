import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/session/session_service.dart';
import '../../core/widgets/state_views.dart';
import '../models/recruiter_models.dart';
import '../services/board_controller.dart';
import '../services/load_status.dart';
import '../services/permissions.dart';
import '../services/recruiter_api.dart';
import '../widgets/board_card_tile.dart';
import '../widgets/feedback.dart';
import '../widgets/sheets.dart';
import 'pipeline_screen.dart' show stageColorFor;

/// The job board: stages as horizontal tabs and a vertical list of candidates for the selected
/// stage. Swipe right advances, swipe left rejects with an outcome reason, long-press (or the
/// actions button) opens "Move to...". Moves are optimistic and roll back with a Retry snackbar.
class JobBoardScreen extends StatefulWidget {
  const JobBoardScreen({super.key, required this.jobId});

  final String jobId;

  @override
  State<JobBoardScreen> createState() => _JobBoardScreenState();
}

class _JobBoardScreenState extends State<JobBoardScreen> {
  late final RecruiterApi _api = context.read<RecruiterApi>();
  late final BoardController _controller = BoardController(api: _api, jobId: widget.jobId)..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  /// Runs an optimistic action and reports the outcome; a failure offers Retry.
  Future<void> _run(Future<String?> Function() action, {required String success}) async {
    final error = await action();
    if (!mounted) return;
    if (error == null) {
      showInfo(context, success);
    } else {
      showRetry(context, error, () => _run(action, success: success));
    }
  }

  void _advance(TicketCard card) {
    final next = _controller.nextStageOf(card.stageId);
    _run(() => _controller.advance(card), success: 'Moved ${card.candidateName} to ${next?.name ?? 'the next stage'}');
  }

  Future<RejectChoice?> _askReject(TicketCard card) =>
      showRejectSheet(context, candidateName: card.candidateName, reasons: _controller.rejectReasons);

  void _reject(TicketCard card, RejectChoice choice) =>
      _run(() => _controller.reject(card, choice.reason, note: choice.note), success: 'Rejected ${card.candidateName}');

  Future<void> _moveTo(TicketCard card) async {
    final stageId = await showMoveToSheet(context, api: _api, card: card);
    if (stageId == null || !mounted) return;
    final name = _controller.stageById(stageId)?.name ?? 'the new stage';
    await _run(() => _controller.moveTo(card, stageId), success: 'Moved ${card.candidateName} to $name');
  }

  @override
  Widget build(BuildContext context) {
    final profile = context.watch<SessionService>().staff?.profile;
    final mayMove = canMoveStages(profile);
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final title = _controller.jobTitle.isEmpty ? 'Job board' : _controller.jobTitle;
        return Scaffold(
          appBar: AppBar(
            title: Text(title, overflow: TextOverflow.ellipsis),
            leading: context.canPop() ? null : IconButton(tooltip: 'Back to pipeline', icon: const Icon(Icons.arrow_back_rounded), onPressed: () => context.go(Routes.pipeline)),
          ),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 5),
            LoadStatus.error => ErrorState(message: _controller.error ?? 'We could not load this job.', onRetry: _controller.load),
            LoadStatus.ready => Column(
                children: [
                  _StageTabs(controller: _controller),
                  Expanded(child: _CardList(controller: _controller, mayMove: mayMove, screen: this)),
                ],
              ),
          },
        );
      },
    );
  }
}

class _StageTabs extends StatelessWidget {
  const _StageTabs({required this.controller});

  final BoardController controller;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return SizedBox(
      height: 64,
      child: ListView.separated(
        key: const Key('stage-tabs'),
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.symmetric(horizontal: AppSpacing.gutter, vertical: AppSpacing.sm),
        itemCount: controller.stages.length,
        separatorBuilder: (_, _) => const SizedBox(width: AppSpacing.sm),
        itemBuilder: (context, i) {
          final stage = controller.stages[i];
          final selected = stage.stageId == controller.selectedStageId;
          final base = stageColors(t, stageColorFor(i));
          return Semantics(
            button: true,
            selected: selected,
            label: '${stage.name}, ${stage.count} candidates',
            excludeSemantics: true,
            child: InkWell(
              key: Key('stage-${stage.stageId}'),
              borderRadius: BorderRadius.circular(AppRadius.pill),
              onTap: () => controller.select(stage.stageId),
              child: Container(
                constraints: const BoxConstraints(minHeight: AppSpacing.touchTarget),
                padding: const EdgeInsets.symmetric(horizontal: AppSpacing.lg),
                alignment: Alignment.center,
                decoration: BoxDecoration(
                  color: selected ? base.background : t.surface,
                  borderRadius: BorderRadius.circular(AppRadius.pill),
                  border: Border.all(color: selected ? base.foreground : t.border, width: selected ? 1.5 : 1),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(stage.name, style: text.labelLarge?.copyWith(color: selected ? base.foreground : t.text)),
                    const SizedBox(width: 8),
                    Text('${stage.count}', key: Key('count-${stage.stageId}'), style: text.labelMedium?.copyWith(color: selected ? base.foreground : t.textMuted)),
                  ],
                ),
              ),
            ),
          );
        },
      ),
    );
  }
}

class _CardList extends StatelessWidget {
  const _CardList({required this.controller, required this.mayMove, required this.screen});

  final BoardController controller;
  final bool mayMove;
  final _JobBoardScreenState screen;

  @override
  Widget build(BuildContext context) {
    if (controller.stageLoading) return const SkeletonList(count: 4);
    if (controller.stageError != null && controller.cards.isEmpty) {
      return ErrorState(message: controller.stageError!, onRetry: controller.retryStage);
    }
    final cards = controller.cards;
    if (cards.isEmpty) {
      return RefreshIndicator(
        onRefresh: controller.load,
        child: LayoutBuilder(
          builder: (context, c) => SingleChildScrollView(
            physics: const AlwaysScrollableScrollPhysics(),
            child: SizedBox(
              height: c.maxHeight,
              child: EmptyState(
                icon: Icons.inbox_outlined,
                title: 'Nobody in ${controller.stageById(controller.selectedStageId ?? '')?.name ?? 'this stage'}',
                message: 'Candidates you move here will show up in this list.',
              ),
            ),
          ),
        ),
      );
    }
    return RefreshIndicator(
      onRefresh: controller.load,
      child: ListView.separated(
        key: const Key('board-list'),
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.xs, AppSpacing.gutter, AppSpacing.xxl),
        itemCount: cards.length + (controller.hasMore ? 1 : 0),
        separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.sm),
        itemBuilder: (context, i) {
          if (i >= cards.length) {
            WidgetsBinding.instance.addPostFrameCallback((_) => controller.loadMore());
            return const Padding(padding: EdgeInsets.all(AppSpacing.lg), child: Center(child: CircularProgressIndicator()));
          }
          final card = cards[i];
          final next = controller.nextStageOf(card.stageId);
          return BoardCardTile(
            key: ValueKey('${card.ticketId}#${controller.restoredCount(card.ticketId)}'),
            card: card,
            nextStageName: next?.name,
            readOnly: !mayMove,
            doAdvance: () => screen._advance(card),
            askReject: () => screen._askReject(card),
            doReject: (choice) => screen._reject(card, choice),
            onMoveTo: () => screen._moveTo(card),
            onNote: () => saveQuickNote(context, api: screen._api, candidateId: card.candidateId, candidateName: card.candidateName),
            onOpen: () => context.push(Routes.candidateCard(card.candidateId)),
            onRefused: (reason) => showInfo(context, reason),
          );
        },
      ),
    );
  }
}
