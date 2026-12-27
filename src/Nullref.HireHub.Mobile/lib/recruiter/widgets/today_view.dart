import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/recruiter_models.dart';
import '../services/load_status.dart';
import '../services/today_controller.dart';
import 'format.dart';
import 'greeting_header.dart';
import 'sheets.dart';

/// What the Today feed can do for a card (the screen wires these to routes and sheets).
class TodayActions {
  const TodayActions({
    required this.openCandidate,
    required this.openMessages,
    required this.quickNote,
    required this.moveOn,
    required this.openApprovals,
    required this.openScorecard,
    required this.openInterviews,
    required this.openConversation,
    this.review,
  });

  final void Function(String candidateId) openCandidate;
  final VoidCallback openMessages;

  /// The approvals screen (offers, openings, kickoffs).
  final VoidCallback openApprovals;

  /// The scorecard of an interview panel.
  final void Function(String interviewPanelId) openScorecard;

  /// My interviews this week.
  final VoidCallback openInterviews;

  /// One conversation (a thread).
  final void Function(String conversationId) openConversation;

  /// The hiring manager's thumbs on a ticket (true is thumbs up); null hides the buttons.
  final void Function(TicketCard card, bool up)? review;
  final void Function(String candidateId, String candidateName) quickNote;

  /// Opens the "Move to..." sheet of a ticket; null when the person cannot move candidates.
  final void Function(TicketCard card)? moveOn;
}

/// The Today feed: a greeting with the count of things that need you, then cards in priority order
/// (approvals, scorecards, interviews, new applicants, stalled, messages). In hiring-manager mode
/// only "Candidates to review", "Scorecards owed" and "Approvals" are shown
/// (MOBILE-APP-PLAN.md 5.3).
class TodayView extends StatelessWidget {
  const TodayView({super.key, required this.controller, required this.hiringManager, required this.actions});

  final TodayController controller;
  final bool hiringManager;
  final TodayActions actions;

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: controller,
      builder: (context, _) {
        switch (controller.status) {
          case LoadStatus.loading:
            return const SkeletonList(count: 5);
          case LoadStatus.error:
            return ErrorState(message: controller.error ?? 'We could not load Today.', onRetry: controller.load);
          case LoadStatus.ready:
            return _Feed(today: controller.today!, hiringManager: hiringManager, actions: actions, controller: controller);
        }
      },
    );
  }
}

class _Feed extends StatelessWidget {
  const _Feed({required this.today, required this.hiringManager, required this.actions, required this.controller});

  final RecruiterToday today;
  final bool hiringManager;
  final TodayActions actions;
  final TodayController controller;

  @override
  Widget build(BuildContext context) {
    final sections = <Widget>[
      if (hiringManager) ...[
        _CardSection(
          key: const Key('section-review'),
          icon: Icons.thumbs_up_down_rounded,
          title: 'Candidates to review',
          total: today.toReviewTotal,
          shown: today.toReview.length,
          children: [for (final c in today.toReview) _TicketTile(card: c, actions: actions, subtitle: '${c.jobTitle}  ·  ${c.stageName}', thumbs: true)],
        ),
        _scorecards(),
        _approvals(),
      ] else ...[
        _approvals(),
        _scorecards(),
        _CardSection(
          key: const Key('section-interviews'),
          icon: Icons.event_rounded,
          title: 'Interviews today',
          total: today.interviewsTodayTotal,
          shown: today.interviewsToday.length,
          children: [for (final i in today.interviewsToday) _InterviewTile(item: i, actions: actions)],
        ),
        _CardSection(
          key: const Key('section-new'),
          icon: Icons.person_add_alt_1_rounded,
          title: 'New applicants',
          total: today.newApplicantsTotal,
          shown: today.newApplicants.length,
          children: [for (final c in today.newApplicants) _TicketTile(card: c, actions: actions, subtitle: '${c.jobTitle}  ·  applied ${relativeTime(c.appliedAt)}')],
        ),
        _CardSection(
          key: const Key('section-stalled'),
          icon: Icons.hourglass_bottom_rounded,
          title: 'Stalled past target',
          total: today.stalledTotal,
          shown: today.stalled.length,
          children: [
            for (final c in today.stalled)
              _TicketTile(card: c, actions: actions, subtitle: '${c.jobTitle}  ·  ${c.stageName}', stalled: true, allowMove: true),
          ],
        ),
        _CardSection(
          key: const Key('section-messages'),
          icon: Icons.chat_bubble_outline_rounded,
          title: 'Unread messages',
          total: today.unreadMessagesConversations,
          shown: today.unreadMessages.length,
          children: [for (final m in today.unreadMessages) _MessageTile(item: m, actions: actions)],
        ),
        _CardSection(
          key: const Key('section-credentials'),
          icon: Icons.badge_outlined,
          title: 'Documents expiring',
          total: today.credentialsExpiringTotal,
          shown: today.credentialsExpiring.length,
          children: [for (final c in today.credentialsExpiring) _CredentialTile(item: c, actions: actions)],
        ),
      ],
    ];
    final visible = sections.where((s) => !(s is _CardSection && s.shown == 0)).toList();
    final empty = visible.isEmpty;
    return RefreshIndicator(
      onRefresh: controller.load,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
        children: [
          RecruiterGreeting(actionCount: hiringManager ? _hmCount : today.actionCount),
          if (controller.refreshError != null)
            Padding(
              padding: const EdgeInsets.only(top: AppSpacing.md),
              child: StatusChip(label: 'Could not refresh. Showing the last update.', tone: StatusTone.warning, icon: Icons.cloud_off_rounded),
            ),
          if (empty)
            const Padding(
              padding: EdgeInsets.only(top: AppSpacing.xl),
              child: _AllClear(),
            )
          else
            for (final s in visible) ...[const SizedBox(height: AppSpacing.xl), s],
        ],
      ),
    );
  }

  int get _hmCount => today.toReviewTotal + today.scorecardsOwedTotal + today.offerApprovalsTotal;

  Widget _approvals() => _CardSection(
        key: const Key('section-approvals'),
        icon: Icons.verified_outlined,
        title: 'Offers awaiting your approval',
        total: today.offerApprovalsTotal,
        shown: today.offerApprovals.length,
        children: [for (final o in today.offerApprovals) _OfferTile(item: o, actions: actions)],
      );

  Widget _scorecards() => _CardSection(
        key: const Key('section-scorecards'),
        icon: Icons.rate_review_outlined,
        title: 'Scorecards you owe',
        total: today.scorecardsOwedTotal,
        shown: today.scorecardsOwed.length,
        children: [for (final s in today.scorecardsOwed) _ScorecardTile(item: s, actions: actions)],
      );
}

class _AllClear extends StatelessWidget {
  const _AllClear();

  @override
  Widget build(BuildContext context) {
    return const SizedBox(
      height: 320,
      child: EmptyState(
        icon: Icons.check_circle_outline_rounded,
        title: 'You are all caught up',
        message: 'New applicants, interviews and approvals that need you will show up here.',
      ),
    );
  }
}

class _CardSection extends StatelessWidget {
  const _CardSection({super.key, required this.icon, required this.title, required this.total, required this.shown, required this.children});

  final IconData icon;
  final String title;
  final int total;
  final int shown;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final more = total - shown;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Row(
            children: [
              Icon(icon, size: 20, color: t.accent),
              const SizedBox(width: AppSpacing.sm),
              Expanded(child: Text(title, style: text.titleMedium)),
              StatusChip(label: '$total', tone: StatusTone.brand),
            ],
          ),
        ),
        const SizedBox(height: AppSpacing.md),
        for (var i = 0; i < children.length; i++) ...[
          if (i > 0) const SizedBox(height: AppSpacing.sm),
          children[i],
        ],
        if (more > 0)
          Padding(
            padding: const EdgeInsets.only(top: AppSpacing.sm, left: 4),
            child: Text('+ $more more', style: text.bodySmall?.copyWith(color: t.textMuted)),
          ),
      ],
    );
  }
}

/// A feed card: title, detail lines, chips and a row of one-tap actions (48 dp each).
class _FeedCard extends StatelessWidget {
  const _FeedCard({required this.title, required this.lines, required this.onOpen, required this.actions, this.chips = const []});

  final String title;
  final List<String> lines;
  final VoidCallback onOpen;
  final List<Widget> actions;
  final List<Widget> chips;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Card(
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          InkWell(
            onTap: onOpen,
            child: Semantics(
              button: true,
              label: '$title. ${lines.join('. ')}',
              excludeSemantics: true,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(AppSpacing.lg, AppSpacing.md, AppSpacing.lg, AppSpacing.sm),
                child: Row(
                  children: [
                    Avatar(name: title, size: 44),
                    const SizedBox(width: AppSpacing.md),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(title, style: text.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis),
                          for (final l in lines) Text(l, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 2, overflow: TextOverflow.ellipsis),
                          if (chips.isNotEmpty) ...[
                            const SizedBox(height: 6),
                            Wrap(spacing: 6, runSpacing: 4, children: chips),
                          ],
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
          if (actions.isNotEmpty)
            Padding(
              padding: const EdgeInsets.fromLTRB(AppSpacing.sm, 0, AppSpacing.sm, AppSpacing.xs),
              child: Wrap(spacing: AppSpacing.xs, children: actions),
            ),
        ],
      ),
    );
  }
}

class _CardAction extends StatelessWidget {
  const _CardAction({super.key, required this.icon, required this.label, required this.onPressed, this.semanticLabel});

  final IconData icon;
  final String label;
  final VoidCallback onPressed;
  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      label: semanticLabel ?? label,
      button: true,
      excludeSemantics: true,
      onTap: onPressed,
      child: TextButton.icon(onPressed: onPressed, icon: Icon(icon, size: 18), label: Text(label)),
    );
  }
}

class _TicketTile extends StatelessWidget {
  const _TicketTile({required this.card, required this.actions, required this.subtitle, this.stalled = false, this.allowMove = false, this.thumbs = false});

  final TicketCard card;
  final TodayActions actions;
  final String subtitle;
  final bool stalled;
  final bool allowMove;
  final bool thumbs;

  @override
  Widget build(BuildContext context) {
    final moveOn = actions.moveOn;
    final review = actions.review;
    return _FeedCard(
      title: card.candidateName,
      lines: [subtitle],
      chips: [
        if (stalled) StalledChip(card: card),
        if (stalled) StatusChip(label: '${card.daysInStage} days here', tone: StatusTone.neutral),
        if (card.source != null && !stalled) StatusChip(label: card.source!, tone: StatusTone.neutral),
      ],
      onOpen: () => actions.openCandidate(card.candidateId),
      actions: [
        _CardAction(
          key: Key('open-${card.ticketId}'),
          icon: Icons.person_outline_rounded,
          label: 'Review',
          semanticLabel: 'Review ${card.candidateName}',
          onPressed: () => actions.openCandidate(card.candidateId),
        ),
        if (thumbs && review != null) ...[
          _CardAction(
            key: Key('thumb-up-${card.ticketId}'),
            icon: Icons.thumb_up_alt_outlined,
            label: 'Thumbs up',
            semanticLabel: 'Thumbs up for ${card.candidateName}',
            onPressed: () => review(card, true),
          ),
          _CardAction(
            key: Key('thumb-down-${card.ticketId}'),
            icon: Icons.thumb_down_alt_outlined,
            label: 'Thumbs down',
            semanticLabel: 'Thumbs down for ${card.candidateName}',
            onPressed: () => review(card, false),
          ),
        ],
        if (allowMove && moveOn != null)
          _CardAction(
            key: Key('moveon-${card.ticketId}'),
            icon: Icons.swap_horiz_rounded,
            label: 'Move on',
            semanticLabel: 'Move ${card.candidateName} to another stage',
            onPressed: () => moveOn(card),
          ),
        _CardAction(
          key: Key('note-${card.ticketId}'),
          icon: Icons.edit_note_rounded,
          label: 'Note',
          semanticLabel: 'Add a note on ${card.candidateName}',
          onPressed: () => actions.quickNote(card.candidateId, card.candidateName),
        ),
      ],
    );
  }
}

class _InterviewTile extends StatelessWidget {
  const _InterviewTile({required this.item, required this.actions});

  final TodayInterview item;
  final TodayActions actions;

  @override
  Widget build(BuildContext context) {
    return _FeedCard(
      title: item.candidateName,
      lines: ['${clockTime(item.scheduledStart)} to ${clockTime(item.scheduledEnd)}  ·  ${item.jobTitle}', if (item.location != null) item.location!],
      onOpen: actions.openInterviews,
      actions: [
        _CardAction(
          key: Key('open-${item.interviewPanelId}'),
          icon: Icons.person_outline_rounded,
          label: 'Candidate',
          semanticLabel: 'Open ${item.candidateName}',
          onPressed: () => actions.openCandidate(item.candidateId),
        ),
      ],
    );
  }
}

class _ScorecardTile extends StatelessWidget {
  const _ScorecardTile({required this.item, required this.actions});

  final ScorecardDue item;
  final TodayActions actions;

  @override
  Widget build(BuildContext context) {
    return _FeedCard(
      title: item.candidateName,
      lines: ['${item.jobTitle}  ·  interviewed ${relativeTime(item.interviewEndedAt)}'],
      chips: const [StatusChip(label: 'Scorecard due', tone: StatusTone.warning, icon: Icons.rate_review_outlined)],
      onOpen: () => actions.openScorecard(item.interviewPanelId),
      actions: [
        _CardAction(
          key: Key('score-${item.interviewPanelId}'),
          icon: Icons.rate_review_outlined,
          label: 'Score',
          semanticLabel: 'Fill in the scorecard for ${item.candidateName}',
          onPressed: () => actions.openScorecard(item.interviewPanelId),
        ),
        _CardAction(
          key: Key('open-${item.interviewPanelId}'),
          icon: Icons.person_outline_rounded,
          label: 'Candidate',
          semanticLabel: 'Open ${item.candidateName}',
          onPressed: () => actions.openCandidate(item.candidateId),
        ),
        _CardAction(
          key: Key('note-${item.interviewPanelId}'),
          icon: Icons.edit_note_rounded,
          label: 'Note',
          semanticLabel: 'Add a note on ${item.candidateName}',
          onPressed: () => actions.quickNote(item.candidateId, item.candidateName),
        ),
      ],
    );
  }
}

class _OfferTile extends StatelessWidget {
  const _OfferTile({required this.item, required this.actions});

  final OfferApprovalDue item;
  final TodayActions actions;

  @override
  Widget build(BuildContext context) {
    final amount = item.compensationAmount;
    final pay = amount == null ? null : '${item.compensationCurrency ?? ''} ${amount.toStringAsFixed(amount.truncateToDouble() == amount ? 0 : 2)}'.trim();
    return _FeedCard(
      title: item.candidateName,
      lines: [item.jobTitle, if (pay != null) 'Offer $pay  ·  submitted ${relativeTime(item.submittedAt)}'],
      chips: const [StatusChip(label: 'Approval needed', tone: StatusTone.brand, icon: Icons.verified_outlined)],
      onOpen: actions.openApprovals,
      actions: [
        _CardAction(
          key: Key('open-${item.offerId}'),
          icon: Icons.person_outline_rounded,
          label: 'Review',
          semanticLabel: 'Review the offer for ${item.candidateName}',
          onPressed: actions.openApprovals,
        ),
      ],
    );
  }
}

class _CredentialTile extends StatelessWidget {
  const _CredentialTile({required this.item, required this.actions});

  final CredentialExpiring item;
  final TodayActions actions;

  String get _when {
    final days = item.daysLeft;
    if (days < 0) return 'expired ${-days} ${-days == 1 ? 'day' : 'days'} ago';
    if (days == 0) return 'expires today';
    return 'expires in $days ${days == 1 ? 'day' : 'days'}';
  }

  @override
  Widget build(BuildContext context) {
    final expired = item.isExpired;
    return _FeedCard(
      title: item.candidateName,
      lines: ['${item.typeName}  ·  $_when'],
      chips: [
        StatusChip(label: expired ? 'Expired' : 'Expiring', tone: expired ? StatusTone.danger : StatusTone.warning, icon: Icons.badge_outlined),
        if (item.status == 'Verified') const StatusChip(label: 'Verified', tone: StatusTone.neutral),
      ],
      onOpen: () => actions.openCandidate(item.candidateId),
      actions: [
        _CardAction(
          key: Key('open-${item.credentialId}'),
          icon: Icons.person_outline_rounded,
          label: 'Candidate',
          semanticLabel: 'Open ${item.candidateName}, ${item.typeName} ${expired ? 'expired' : 'expiring'}',
          onPressed: () => actions.openCandidate(item.candidateId),
        ),
        _CardAction(
          key: Key('note-${item.credentialId}'),
          icon: Icons.edit_note_rounded,
          label: 'Note',
          semanticLabel: 'Add a note on ${item.candidateName}',
          onPressed: () => actions.quickNote(item.candidateId, item.candidateName),
        ),
      ],
    );
  }
}

class _MessageTile extends StatelessWidget {
  const _MessageTile({required this.item, required this.actions});

  final UnreadConversation item;
  final TodayActions actions;

  @override
  Widget build(BuildContext context) {
    return _FeedCard(
      title: item.subject,
      lines: [if (item.lastMessagePreview != null) item.lastMessagePreview!, relativeTime(item.lastMessageAt)],
      chips: [StatusChip(label: '${item.unreadCount} unread', tone: StatusTone.brand)],
      onOpen: () => actions.openConversation(item.conversationId),
      actions: [
        _CardAction(
          key: Key('open-${item.conversationId}'),
          icon: Icons.chat_bubble_outline_rounded,
          label: 'Open',
          semanticLabel: 'Open the conversation ${item.subject}',
          onPressed: () => actions.openConversation(item.conversationId),
        ),
      ],
    );
  }
}
