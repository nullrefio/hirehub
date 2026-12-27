import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/status_chip.dart';
import '../models/candidate_models.dart';

/// "Tue, Oct 6".
String dayLabel(DateTime when) => DateFormat.MMMEd().format(when.toLocal());

/// "Tue, Oct 6 at 2:00 PM".
String dayTimeLabel(DateTime when) => '${DateFormat.MMMEd().format(when.toLocal())} at ${DateFormat.jm().format(when.toLocal())}';

/// "2:00 PM - 2:45 PM".
String timeRangeLabel(DateTime start, DateTime end) =>
    '${DateFormat.jm().format(start.toLocal())} to ${DateFormat.jm().format(end.toLocal())}';

/// "Oct 6, 2026".
String dateLabel(DateTime when) => DateFormat.yMMMd().format(when.toLocal());

/// The tone of a stage chip.
StatusTone stageTone(CandidateStageKind kind) => switch (kind) {
      CandidateStageKind.active => StatusTone.brand,
      CandidateStageKind.onHold => StatusTone.warning,
      CandidateStageKind.hired => StatusTone.hired,
      CandidateStageKind.rejected => StatusTone.danger,
      CandidateStageKind.withdrawn => StatusTone.neutral,
    };

/// The candidate-facing stage of an application as a chip.
class StageBadge extends StatelessWidget {
  const StageBadge({super.key, required this.label, required this.kind});

  final String label;
  final CandidateStageKind kind;

  @override
  Widget build(BuildContext context) => StatusChip(label: label, tone: stageTone(kind));
}

/// A small uppercase group title above a list.
class SectionTitle extends StatelessWidget {
  const SectionTitle(this.title, {super.key, this.trailing});

  final String title;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.fromLTRB(4, AppSpacing.xl, 4, AppSpacing.sm),
      child: Row(
        children: [
          Expanded(
            child: Semantics(
              header: true,
              child: Text(title.toUpperCase(), style: text.labelSmall?.copyWith(color: t.textFaint, letterSpacing: 1.2)),
            ),
          ),
          ?trailing,
        ],
      ),
    );
  }
}

/// A card for something the candidate has to do: pick an interview time, respond to an offer.
class AttentionCard extends StatelessWidget {
  const AttentionCard({super.key, required this.kind, required this.jobTitle, required this.onTap, this.expiresAt});

  final PendingActionKind kind;
  final String jobTitle;
  final DateTime? expiresAt;
  final VoidCallback onTap;

  String get _title => kind == PendingActionKind.scheduleInterview ? 'Pick an interview time' : 'Respond to your offer';
  IconData get _icon => kind == PendingActionKind.scheduleInterview ? Icons.event_available_rounded : Icons.mark_email_read_rounded;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final deadline = expiresAt == null ? null : 'Reply by ${dayLabel(expiresAt!)}';
    return Material(
      color: t.primarySoft,
      borderRadius: AppRadius.lgAll,
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Semantics(
          button: true,
          label: '$_title. $jobTitle. ${deadline ?? ''}',
          excludeSemantics: true,
          child: Container(
            constraints: const BoxConstraints(minHeight: AppSpacing.touchTarget),
            decoration: BoxDecoration(borderRadius: AppRadius.lgAll, border: Border.all(color: t.primary.withValues(alpha: 0.25))),
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              children: [
                Container(
                  width: 44,
                  height: 44,
                  decoration: BoxDecoration(color: t.primary, borderRadius: BorderRadius.circular(14)),
                  child: Icon(_icon, color: t.onPrimary, size: 24),
                ),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(_title, style: text.titleSmall),
                      Text(jobTitle, style: text.bodyMedium?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                      if (deadline != null) Text(deadline, style: text.bodySmall?.copyWith(color: t.warning, fontWeight: FontWeight.w600)),
                    ],
                  ),
                ),
                Icon(Icons.chevron_right_rounded, color: t.accent),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// One application in a list: job, place, the candidate-facing stage and when it last moved.
class ApplicationCard extends StatelessWidget {
  const ApplicationCard({super.key, required this.application, required this.onTap, this.compact = false});

  final CandidateApplication application;
  final VoidCallback onTap;
  final bool compact;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final a = application;
    final needsYou = a.pendingActions.isNotEmpty;
    return Card(
      key: Key('application-${a.id}'),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Semantics(
          button: true,
          label: '${a.jobTitle}. ${a.place}. Status ${a.stageLabel}.${needsYou ? ' Needs your attention.' : ''} Updated ${dayLabel(a.lastUpdatedAt)}',
          excludeSemantics: true,
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              children: [
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(a.jobTitle, style: text.titleSmall, maxLines: 2, overflow: TextOverflow.ellipsis),
                      if (a.place.isNotEmpty) ...[
                        const SizedBox(height: 2),
                        Text(a.place, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                      ],
                      const SizedBox(height: AppSpacing.sm),
                      Wrap(
                        spacing: 8,
                        runSpacing: 6,
                        crossAxisAlignment: WrapCrossAlignment.center,
                        children: [
                          StageBadge(label: a.stageLabel, kind: a.stageKind),
                          if (needsYou) const StatusChip(label: 'Action needed', tone: StatusTone.warning, icon: Icons.bolt_rounded),
                          if (!compact) Text('Updated ${dayLabel(a.lastUpdatedAt)}', style: text.bodySmall?.copyWith(color: t.textFaint)),
                        ],
                      ),
                    ],
                  ),
                ),
                Icon(Icons.chevron_right_rounded, color: t.textFaint),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// The candidate-facing steps of an application, newest first, joined by a line.
class StageTimeline extends StatelessWidget {
  const StageTimeline({super.key, required this.entries});

  final List<TimelineEntry> entries;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final ordered = [...entries]..sort((a, b) => b.occurredAt.compareTo(a.occurredAt));
    return Column(
      children: [
        for (var i = 0; i < ordered.length; i++)
          Semantics(
            container: true,
            label: '${ordered[i].label}, ${dateLabel(ordered[i].occurredAt)}${i == 0 ? ', current' : ''}',
            excludeSemantics: true,
            child: IntrinsicHeight(
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  SizedBox(
                    width: 28,
                    child: Column(
                      children: [
                        Container(
                          width: i == 0 ? 16 : 12,
                          height: i == 0 ? 16 : 12,
                          margin: EdgeInsets.only(top: i == 0 ? 3 : 5),
                          decoration: BoxDecoration(
                            shape: BoxShape.circle,
                            color: i == 0 ? _dot(t, ordered[i].kind) : t.surface,
                            border: Border.all(color: i == 0 ? _dot(t, ordered[i].kind) : t.borderStrong, width: 2),
                          ),
                        ),
                        if (i < ordered.length - 1) Expanded(child: Container(width: 2, color: t.border)),
                      ],
                    ),
                  ),
                  Expanded(
                    child: Padding(
                      padding: const EdgeInsets.only(bottom: AppSpacing.lg),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(ordered[i].label, style: i == 0 ? text.titleSmall : text.bodyMedium?.copyWith(color: t.textMuted)),
                          Text(dateLabel(ordered[i].occurredAt), style: text.bodySmall?.copyWith(color: t.textFaint)),
                        ],
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }

  Color _dot(AppTokens t, CandidateStageKind kind) => switch (kind) {
        CandidateStageKind.hired => t.success,
        CandidateStageKind.rejected => t.danger,
        CandidateStageKind.withdrawn => t.textFaint,
        CandidateStageKind.onHold => t.warning,
        CandidateStageKind.active => t.primary,
      };
}

/// The "could not refresh, showing the last update" hint above a list.
class RefreshFailedHint extends StatelessWidget {
  const RefreshFailedHint({super.key});

  @override
  Widget build(BuildContext context) => const Align(
        alignment: Alignment.centerLeft,
        child: StatusChip(label: 'Could not refresh. Showing the last update.', tone: StatusTone.warning, icon: Icons.cloud_off_rounded),
      );
}

/// A message in the thread's colours for the card that says why an action is not possible
/// (closed, expired): quiet, with an optional action.
class NoticeCard extends StatelessWidget {
  const NoticeCard({super.key, required this.icon, required this.title, required this.message, this.tone = StatusTone.neutral, this.child});

  final IconData icon;
  final String title;
  final String message;
  final StatusTone tone;
  final Widget? child;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final c = tone.colors(t);
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(color: c.background, borderRadius: AppRadius.lgAll),
      child: Semantics(
        container: true,
        liveRegion: true,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(icon, color: c.foreground),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(title, style: text.titleSmall?.copyWith(color: tone == StatusTone.neutral ? t.text : c.foreground)),
                      const SizedBox(height: 2),
                      Text(message, style: text.bodyMedium?.copyWith(color: t.textMuted)),
                    ],
                  ),
                ),
              ],
            ),
            if (child != null) ...[const SizedBox(height: AppSpacing.md), child!],
          ],
        ),
      ),
    );
  }
}
