import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../core/session/session_service.dart';
import '../../core/widgets/app_bar.dart';
import '../models/recruiter_models.dart';
import '../services/load_status.dart';
import '../services/permissions.dart';
import '../services/recruiter_api.dart';
import '../services/today_controller.dart';
import '../widgets/feedback.dart';
import '../widgets/sheets.dart';
import '../widgets/today_view.dart';

/// Recruiter "Today" tab: the prioritised action feed with one-tap actions.
class RecruiterTodayScreen extends StatefulWidget {
  const RecruiterTodayScreen({super.key});

  @override
  State<RecruiterTodayScreen> createState() => _RecruiterTodayScreenState();
}

class _RecruiterTodayScreenState extends State<RecruiterTodayScreen> {
  late final RecruiterApi _api = context.read<RecruiterApi>();
  late final TodayController _controller = TodayController(api: _api, timeZone: context.read<TimeZoneReader>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _moveOn(TicketCard card) async {
    final stageId = await showMoveToSheet(context, api: _api, card: card);
    if (stageId == null || !mounted) return;
    await _runMove(card, stageId);
  }

  Future<void> _runMove(TicketCard card, String stageId) async {
    try {
      await _api.move(card.ticketId, stageId: stageId);
      if (!mounted) return;
      showInfo(context, 'Moved ${card.candidateName}');
      await _controller.load();
    } catch (e) {
      if (mounted) showRetry(context, errorText(e), () => _runMove(card, stageId));
    }
  }

  /// Opens a screen above the tabs and refreshes the feed when the person comes back (a decision,
  /// a scorecard or a read message changes what needs them).
  Future<void> _open(String location) async {
    await context.push<void>(location);
    if (mounted) await _controller.load();
  }

  Future<void> _review(TicketCard card, bool up) async {
    final comment = await showReviewSheet(context, up: up, candidateName: card.candidateName);
    if (comment == null || !mounted) return;
    await _runReview(card, up, comment);
  }

  Future<void> _runReview(TicketCard card, bool up, String comment) async {
    final problem = await _controller.review(card, up: up, comment: comment);
    if (!mounted) return;
    if (problem == null) {
      showInfo(context, up ? 'Thumbs up recorded for ${card.candidateName}' : 'Thumbs down recorded for ${card.candidateName}');
    } else {
      showRetry(context, problem, () => _runReview(card, up, comment));
    }
  }

  @override
  Widget build(BuildContext context) {
    final profile = context.watch<SessionService>().staff?.profile;
    return Scaffold(
      appBar: HireHubAppBar(
        title: 'Today',
        actions: [
          IconButton(
            key: const Key('open-inbox'),
            tooltip: 'Notifications',
            icon: const Icon(Icons.notifications_none_rounded),
            onPressed: () => context.push(Routes.notifications),
          ),
        ],
      ),
      body: TodayView(
        controller: _controller,
        hiringManager: isHiringManagerMode(profile),
        actions: TodayActions(
          openCandidate: (id) => _open(Routes.candidateCard(id)),
          openMessages: () => context.go(Routes.recruiterMessages),
          openApprovals: () => _open(Routes.approvals),
          openScorecard: (panelId) => _open(Routes.scorecard(panelId)),
          openInterviews: () => _open(Routes.interviews),
          openConversation: (id) => _open(Routes.conversation(id)),
          review: isHiringManagerMode(profile) ? _review : null,
          quickNote: (id, name) => saveQuickNote(context, api: _api, candidateId: id, candidateName: name),
          moveOn: canMoveStages(profile) ? _moveOn : null,
        ),
      ),
    );
  }
}
