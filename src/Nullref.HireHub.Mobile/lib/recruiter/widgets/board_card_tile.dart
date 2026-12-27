import 'package:flutter/material.dart';
import 'package:flutter/semantics.dart';

import '../../app/theme/app_tokens.dart';
import '../../core/widgets/state_views.dart';
import '../models/recruiter_models.dart';
import 'format.dart';
import 'sheets.dart';

/// One candidate on the job board.
///
/// Swipe right advances to the next stage and swipe left rejects (the reason sheet opens first);
/// long-press opens "Move to...". Swiping is never the only way: the actions button opens the same
/// choices as a sheet, and the tile also exposes them as screen-reader custom actions.
class BoardCardTile extends StatefulWidget {
  const BoardCardTile({
    super.key,
    required this.card,
    required this.nextStageName,
    required this.doAdvance,
    required this.askReject,
    required this.doReject,
    required this.onMoveTo,
    required this.onNote,
    required this.onOpen,
    required this.onRefused,
    this.readOnly = false,
  });

  final TicketCard card;
  final String? nextStageName;

  /// Moves the card to the next stage (optimistic; the screen shows the outcome).
  final VoidCallback doAdvance;

  /// Opens the reject sheet; null when the person cancelled.
  final Future<RejectChoice?> Function() askReject;

  /// Rejects with the chosen reason (optimistic; the screen shows the outcome).
  final void Function(RejectChoice choice) doReject;
  final VoidCallback onMoveTo;
  final VoidCallback onNote;
  final VoidCallback onOpen;

  /// A swipe that cannot happen (blocked ticket, last stage): the screen says why.
  final void Function(String reason) onRefused;

  /// The person may look but not move candidates (no `MoveTicketStage`).
  final bool readOnly;

  @override
  State<BoardCardTile> createState() => _BoardCardTileState();
}

class _BoardCardTileState extends State<BoardCardTile> {
  RejectChoice? _choice;

  TicketCard get card => widget.card;
  String? get nextStageName => widget.nextStageName;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final advanceLabel = nextStageName == null ? 'Last stage' : 'Advance to $nextStageName';

    Widget swipeBackground({required Alignment alignment, required IconData icon, required String label, required Color background, required Color foreground}) => Container(
          alignment: alignment,
          padding: const EdgeInsets.symmetric(horizontal: AppSpacing.xl),
          decoration: BoxDecoration(color: background, borderRadius: AppRadius.lgAll),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (alignment == Alignment.centerRight) ...[
                Text(label, style: text.labelLarge?.copyWith(color: foreground)),
                const SizedBox(width: 8),
              ],
              Icon(icon, color: foreground),
              if (alignment == Alignment.centerLeft) ...[
                const SizedBox(width: 8),
                Flexible(child: Text(label, style: text.labelLarge?.copyWith(color: foreground), overflow: TextOverflow.ellipsis)),
              ],
            ],
          ),
        );

    final tile = Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: widget.onOpen,
        onLongPress: _longPress,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(AppSpacing.lg, AppSpacing.md, AppSpacing.xs, AppSpacing.md),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Avatar(name: card.candidateName, size: 44),
                  const SizedBox(width: AppSpacing.md),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(card.candidateName, style: text.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis),
                        const SizedBox(height: 2),
                        Text(
                          [daysInStageLabel(card), if (card.source != null) card.source!].join('  ·  '),
                          style: text.bodySmall?.copyWith(color: t.textMuted),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                      ],
                    ),
                  ),
                  IconButton(
                    key: Key('card-actions-${card.ticketId}'),
                    tooltip: 'Actions for ${card.candidateName}',
                    icon: const Icon(Icons.more_horiz_rounded),
                    onPressed: () => _openActions(context),
                  ),
                ],
              ),
              if (card.isStalled || card.isBlocked) ...[
                const SizedBox(height: AppSpacing.sm),
                Padding(
                  padding: const EdgeInsets.only(right: AppSpacing.md),
                  child: Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: [
                      if (card.isStalled) StalledChip(card: card),
                      if (card.isBlocked)
                        Row(
                          key: Key('blocked-${card.ticketId}'),
                          mainAxisSize: MainAxisSize.min,
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Icon(Icons.lock_outline_rounded, size: 16, color: t.warning),
                            const SizedBox(width: 6),
                            Flexible(child: Text('Blocked: ${card.blockedReason}', style: text.bodySmall?.copyWith(color: t.warning))),
                          ],
                        ),
                    ],
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );

    return Semantics(
      label: '${card.candidateName}, ${card.stageName}, ${daysInStageLabel(card)}${card.isBlocked ? ', blocked: ${card.blockedReason}' : ''}',
      customSemanticsActions: widget.readOnly
          ? null
          : {
              CustomSemanticsAction(label: advanceLabel): () => _openActions(context, preselect: TicketAction.advance),
              const CustomSemanticsAction(label: 'Reject'): () => _openActions(context, preselect: TicketAction.reject),
              const CustomSemanticsAction(label: 'Move to'): () => _openActions(context, preselect: TicketAction.moveTo),
            },
      child: Dismissible(
        key: ValueKey('dismiss-${card.ticketId}'),
        direction: widget.readOnly ? DismissDirection.none : DismissDirection.horizontal,
        dismissThresholds: const {DismissDirection.startToEnd: 0.4, DismissDirection.endToStart: 0.4},
        background: swipeBackground(alignment: Alignment.centerLeft, icon: Icons.arrow_forward_rounded, label: advanceLabel, background: t.successSoft, foreground: t.success),
        secondaryBackground: swipeBackground(alignment: Alignment.centerRight, icon: Icons.close_rounded, label: 'Reject', background: t.dangerSoft, foreground: t.danger),
        confirmDismiss: (direction) async {
          if (card.isBlocked) {
            widget.onRefused(card.blockedReason!);
            return false;
          }
          if (direction == DismissDirection.startToEnd) {
            if (nextStageName == null) {
              widget.onRefused('${card.candidateName} is already at the last stage.');
              return false;
            }
            return true;
          }
          _choice = await widget.askReject();
          return _choice != null;
        },
        onDismissed: (direction) {
          if (direction == DismissDirection.startToEnd) {
            widget.doAdvance();
          } else if (_choice != null) {
            widget.doReject(_choice!);
          }
        },
        child: tile,
      ),
    );
  }

  /// Long-press: "Move to..." (a blocked ticket explains why it cannot move).
  void _longPress() {
    if (widget.readOnly) return;
    if (card.isBlocked) {
      widget.onRefused(card.blockedReason!);
      return;
    }
    widget.onMoveTo();
  }

  Future<void> _openActions(BuildContext context, {TicketAction? preselect}) async {
    final action = preselect ?? await showTicketActionsSheet(context, card: card, nextStageName: nextStageName, readOnly: widget.readOnly);
    if (action == null || !mounted) return;
    switch (action) {
      case TicketAction.advance:
        if (card.isBlocked) {
          widget.onRefused(card.blockedReason!);
        } else if (nextStageName == null) {
          widget.onRefused('${card.candidateName} is already at the last stage.');
        } else {
          widget.doAdvance();
        }
      case TicketAction.reject:
        if (card.isBlocked) {
          widget.onRefused(card.blockedReason!);
          return;
        }
        final choice = await widget.askReject();
        if (choice != null) widget.doReject(choice);
      case TicketAction.moveTo:
        _longPress();
      case TicketAction.note:
        widget.onNote();
      case TicketAction.open:
        widget.onOpen();
    }
  }
}
