import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/models/availability_models.dart';
import '../../core/models/referral_models.dart';
import '../../core/session/session_service.dart';
import '../../core/widgets/credential_checklist.dart';
import '../../core/widgets/referral_status_chip.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/recruiter_models.dart';
import '../services/candidate_card_controller.dart';
import '../services/contact_actions.dart';
import '../services/load_status.dart';
import '../services/permissions.dart';
import '../services/recently_viewed.dart';
import '../services/recruiter_api.dart';
import '../widgets/contact_action_bar.dart';
import '../widgets/feedback.dart';
import '../widgets/format.dart';
import '../widgets/sheets.dart';
import '../widgets/timeline_tile.dart';
import 'pipeline_screen.dart' show stageColorFor;

/// The candidate card: header, Call / Text / Email, applications, notes, the merged timeline and
/// the resume. Notes and call logs are optimistic with a Retry snackbar.
class CandidateCardScreen extends StatefulWidget {
  const CandidateCardScreen({super.key, required this.candidateId});

  final String candidateId;

  @override
  State<CandidateCardScreen> createState() => _CandidateCardScreenState();
}

class _CandidateCardScreenState extends State<CandidateCardScreen> {
  late final CandidateCardController _controller;
  bool _openingResume = false;
  bool _startingMessage = false;

  @override
  void initState() {
    super.initState();
    final profile = context.read<SessionService>().staff?.profile;
    _controller = CandidateCardController(
      api: context.read<RecruiterApi>(),
      candidateId: widget.candidateId,
      authorName: profile?.fullName.isNotEmpty == true ? profile!.fullName : 'You',
    )..load().then((_) => _remember());
  }

  void _remember() {
    final card = _controller.card;
    if (card == null || !mounted) return;
    context.read<RecentlyViewedCandidates>().add(RecentCandidate(
          id: card.id,
          name: card.fullName,
          subtitle: card.applications.isEmpty ? card.specialty : '${card.applications.first.jobTitle}, ${card.applications.first.stageName}',
        ));
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _addNote() async {
    final card = _controller.card;
    if (card == null) return;
    final note = await showQuickNoteSheet(context, candidateName: card.fullName);
    if (note == null || !mounted) return;
    await _saveNote(note);
  }

  Future<void> _saveNote(QuickNote note) async {
    final error = await _controller.addNote(note.body, voice: note.voice);
    if (!mounted) return;
    if (error == null) {
      showInfo(context, 'Note saved');
    } else {
      showRetry(context, 'The note was not saved. $error', () => _saveNote(note));
    }
  }

  /// Messages the candidate: pick the application (when there are several), write, send. The
  /// server starts the conversation or posts into the existing one; the thread opens on success.
  Future<void> _message() async {
    final card = _controller.card;
    if (card == null || card.applications.isEmpty || _startingMessage) return;
    final message = await showNewMessageSheet(context, candidateName: card.fullName, applications: card.applications);
    if (message == null || !mounted) return;
    await _sendMessage(message);
  }

  Future<void> _sendMessage(NewMessage message) async {
    setState(() => _startingMessage = true);
    try {
      final thread = await context.read<RecruiterApi>().startConversation(ticketId: message.ticketId, body: message.body);
      if (!mounted) return;
      setState(() => _startingMessage = false);
      showInfo(context, 'Message sent');
      await context.push<void>(Routes.conversation(thread.summary.conversationId));
    } catch (e) {
      if (!mounted) return;
      setState(() => _startingMessage = false);
      showRetry(context, 'The message was not sent. ${errorText(e)}', () => _sendMessage(message));
    }
  }

  Future<void> _saveLog(NoteKind kind, ContactOutcome outcome, String? note) async {
    final error = await _controller.logContact(kind: kind, outcome: outcome, note: note);
    if (!mounted) return;
    if (error == null) {
      showInfo(context, kind == NoteKind.text ? 'Text logged' : 'Call logged');
    } else {
      showRetry(context, 'The log was not saved. $error', () => _saveLog(kind, outcome, note));
    }
  }

  Future<void> _viewResume(CandidateCard card) async {
    setState(() => _openingResume = true);
    try {
      await context.read<ResumeViewer>().view(card.id, card.resume);
    } catch (e) {
      if (mounted) showInfo(context, 'The resume could not be opened. ${errorText(e)}');
    }
    if (mounted) setState(() => _openingResume = false);
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final card = _controller.card;
        return Scaffold(
          appBar: AppBar(
            title: Text(card?.fullName ?? 'Candidate', overflow: TextOverflow.ellipsis),
            actions: [
              if (card != null && card.applications.isNotEmpty && canMessageCandidates(context.read<SessionService>().staff?.profile))
                IconButton(
                  key: const Key('message-candidate'),
                  tooltip: 'Message ${card.fullName}',
                  icon: const Icon(Icons.chat_bubble_outline_rounded),
                  onPressed: _startingMessage ? null : _message,
                ),
              if (card != null) IconButton(key: const Key('add-note-appbar'), tooltip: 'Add a note', icon: const Icon(Icons.edit_note_rounded), onPressed: _addNote),
            ],
          ),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 4),
            LoadStatus.error => ErrorState(message: _controller.error ?? 'We could not load this candidate.', onRetry: _controller.load),
            LoadStatus.ready => RefreshIndicator(
                onRefresh: _controller.load,
                child: ListView(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                  children: [
                    _Header(card: card!, launcher: context.read<ContactLauncher>(), onLog: _saveLog),
                    if (card.applications.isNotEmpty) ...[
                      const _SectionTitle('Applications'),
                      for (final a in card.applications) ...[_ApplicationTile(card: a), const SizedBox(height: AppSpacing.sm)],
                    ],
                    if (card.checklists.isNotEmpty) ...[
                      const _SectionTitle('Credentials'),
                      for (final c in card.checklists) ...[
                        CredentialChecklistCard(key: Key('checklist-card-${c.ticketId}'), title: c.jobTitle, checklist: c.checklist),
                        const SizedBox(height: AppSpacing.sm),
                      ],
                    ],
                    if (card.referrals.isNotEmpty) ...[
                      const _SectionTitle('Referral'),
                      for (final r in card.referrals) ...[_ReferralTile(referral: r), const SizedBox(height: AppSpacing.sm)],
                    ],
                    const _SectionTitle('Availability'),
                    _AvailabilityTile(availability: card.availability),
                    if (card.resume.hasResume) ...[
                      const _SectionTitle('Resume'),
                      _ResumeTile(info: card.resume, busy: _openingResume, onView: () => _viewResume(card)),
                    ],
                    _SectionTitle('Notes', trailing: TextButton.icon(key: const Key('add-note'), onPressed: _addNote, icon: const Icon(Icons.add_rounded, size: 18), label: const Text('Add note'))),
                    _Notes(card: card),
                    const _SectionTitle('Timeline'),
                    _Timeline(controller: _controller),
                  ],
                ),
              ),
          },
        );
      },
    );
  }
}

/// "Referred by {name}" for one application, with how far the referral got.
class _ReferralTile extends StatelessWidget {
  const _ReferralTile({required this.referral});

  final RecruiterReferral referral;

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    final job = referral.jobTitle.isEmpty ? '' : ' for ${referral.jobTitle}';
    return Semantics(
      container: true,
      label: 'Referred by ${referral.referrerName}$job, ${referral.status.label}',
      child: ExcludeSemantics(
        child: Card(
          key: Key('referral-${referral.ticketId}'),
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Row(
              children: [
                const Icon(Icons.group_add_outlined),
                const SizedBox(width: AppSpacing.sm),
                Expanded(child: Text('Referred by ${referral.referrerName}$job', style: text.titleSmall)),
                const SizedBox(width: AppSpacing.sm),
                ReferralStatusChip(status: referral.status),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.title, {this.trailing});

  final String title;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(top: AppSpacing.xl, bottom: AppSpacing.sm),
      child: Row(
        children: [
          Expanded(child: Semantics(header: true, child: Text(title, style: Theme.of(context).textTheme.titleMedium))),
          ?trailing,
        ],
      ),
    );
  }
}

/// What the candidate told us about when and where they can work, with "Last confirmed" (stale after 30 days).
class _AvailabilityTile extends StatelessWidget {
  const _AvailabilityTile({required this.availability});

  final CandidateAvailability availability;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    if (!availability.exists) {
      return Card(
        key: const Key('availability-empty'),
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.lg),
          child: Text('Has not shared availability yet.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
        ),
      );
    }
    final fmt = DateFormat.yMMMd();
    final summary = availability.summary;
    final at = availability.confirmedAt;
    final days = availability.daysSinceConfirmed;
    return Card(
      key: const Key('availability-tile'),
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (availability.windows.isEmpty && summary.isEmpty) Text('No details given.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
            for (final w in availability.windows)
              Row(
                children: [
                  Icon(Icons.date_range_rounded, size: 18, color: t.textMuted),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(child: Text('${fmt.format(w.from)} to ${fmt.format(w.to)}', style: text.titleSmall)),
                ],
              ),
            if (summary.isNotEmpty) ...[
              if (availability.windows.isNotEmpty) const SizedBox(height: AppSpacing.sm),
              Text(summary, key: const Key('availability-summary'), style: text.bodyMedium),
            ],
            if ((availability.notes ?? '').isNotEmpty) ...[
              const SizedBox(height: AppSpacing.sm),
              Text(availability.notes!, style: text.bodySmall?.copyWith(color: t.textMuted)),
            ],
            const SizedBox(height: AppSpacing.md),
            Row(
              children: [
                Expanded(
                  child: Text(
                    at == null ? 'Last confirmed unknown' : 'Last confirmed ${fmt.format(at.toLocal())}${days == null ? '' : (days == 0 ? ' (today)' : ' ($days ${days == 1 ? 'day' : 'days'} ago)')}',
                    key: const Key('availability-confirmed'),
                    style: text.bodySmall?.copyWith(color: t.textFaint),
                  ),
                ),
                if (availability.isStale) const StatusChip(label: 'Needs a refresh', tone: StatusTone.warning),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _Header extends StatelessWidget {
  const _Header({required this.card, required this.launcher, required this.onLog});

  final CandidateCard card;
  final ContactLauncher launcher;
  final ContactLogSaver onLog;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final subtitle = [if (card.specialty != null) card.specialty!, if (card.source != null) 'via ${card.source}'].join('  ·  ');
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Avatar(name: card.fullName, size: 56),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(card.fullName, style: text.titleLarge),
                      if (subtitle.isNotEmpty) Text(subtitle, style: text.bodyMedium?.copyWith(color: t.textMuted)),
                      if (card.lastContactAt != null) Text('Last contact ${relativeTime(card.lastContactAt!)}', style: text.bodySmall?.copyWith(color: t.textFaint)),
                    ],
                  ),
                ),
              ],
            ),
            if (card.tags.isNotEmpty || card.applications.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.md),
              Wrap(
                spacing: 6,
                runSpacing: 6,
                children: [
                  for (var i = 0; i < card.applications.length; i++) StageChip(label: card.applications[i].stageName, color: stageColorFor(i)),
                  for (final tag in card.tags) StatusChip(label: tag, tone: StatusTone.neutral),
                ],
              ),
            ],
            const SizedBox(height: AppSpacing.lg),
            ContactActionBar(candidate: card, launcher: launcher, onLog: onLog),
          ],
        ),
      ),
    );
  }
}

class _ApplicationTile extends StatelessWidget {
  const _ApplicationTile({required this.card});

  final TicketCard card;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.md),
        child: Row(
          children: [
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(card.jobTitle, style: text.titleSmall),
                  Text('${card.stageName}  ·  ${daysInStageLabel(card)}', style: text.bodySmall?.copyWith(color: t.textMuted)),
                  if (card.isStalled || card.isBlocked) ...[
                    const SizedBox(height: 6),
                    Wrap(spacing: 6, runSpacing: 4, children: [
                      if (card.isStalled) StatusChip(label: 'Stalled', tone: StatusTone.warning, icon: Icons.hourglass_bottom_rounded),
                      if (card.isBlocked) StatusChip(label: 'Blocked: ${card.blockedReason}', tone: StatusTone.warning, icon: Icons.lock_outline_rounded),
                    ]),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _ResumeTile extends StatelessWidget {
  const _ResumeTile({required this.info, required this.busy, required this.onView});

  final ResumeInfo info;
  final bool busy;
  final VoidCallback onView;

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.md),
        child: Row(
          children: [
            const Icon(Icons.description_outlined),
            const SizedBox(width: AppSpacing.md),
            Expanded(child: Text(info.fileName ?? 'Resume', style: text.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis)),
            const SizedBox(width: AppSpacing.sm),
            FilledButton.tonal(
              key: const Key('view-resume'),
              style: FilledButton.styleFrom(minimumSize: const Size(0, AppSpacing.touchTarget)),
              onPressed: busy ? null : onView,
              child: busy ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2)) : const Text('View'),
            ),
          ],
        ),
      ),
    );
  }
}

class _Notes extends StatelessWidget {
  const _Notes({required this.card});

  final CandidateCard card;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    if (card.notes.isEmpty) {
      return Text('No notes yet. Add the first one in two taps.', style: text.bodyMedium?.copyWith(color: t.textMuted));
    }
    return Card(
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: AppSpacing.md, vertical: AppSpacing.xs),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            for (var i = 0; i < card.notes.length; i++) ...[
              if (i > 0) const Divider(),
              _NoteRow(note: card.notes[i]),
            ],
            if (card.notesTotal > card.notes.length)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
                child: Text('${card.notesTotal - card.notes.length} older notes are in the timeline below.', style: text.bodySmall?.copyWith(color: t.textMuted)),
              ),
          ],
        ),
      ),
    );
  }
}

class _NoteRow extends StatelessWidget {
  const _NoteRow({required this.note});

  final RecruiterNote note;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final label = switch (note.kind) {
      NoteKind.note => null,
      NoteKind.call => 'Call',
      NoteKind.text => 'Text',
      NoteKind.email => 'Email',
      NoteKind.voiceNote => 'Voice note',
    };
    final pending = note.id.startsWith('pending-');
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (label != null)
            Wrap(spacing: 6, children: [
              StatusChip(label: label, tone: StatusTone.success),
              if (note.outcome != null) StatusChip(label: note.outcome!.label, tone: StatusTone.neutral),
            ]),
          if (note.body.isNotEmpty) Text(note.body, style: text.bodyMedium),
          const SizedBox(height: 2),
          Text(
            [if (note.authorName != null) note.authorName!, pending ? 'Saving...' : relativeTime(note.createdAt)].join('  ·  '),
            style: text.bodySmall?.copyWith(color: t.textFaint),
          ),
        ],
      ),
    );
  }
}

class _Timeline extends StatelessWidget {
  const _Timeline({required this.controller});

  final CandidateCardController controller;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    if (controller.timeline.isEmpty && controller.timelineLoading) {
      return const Padding(padding: EdgeInsets.all(AppSpacing.lg), child: Center(child: CircularProgressIndicator()));
    }
    if (controller.timeline.isEmpty && controller.timelineError != null) {
      return Column(children: [
        Text(controller.timelineError!, style: text.bodyMedium?.copyWith(color: t.danger)),
        TextButton(onPressed: controller.load, child: const Text('Try again')),
      ]);
    }
    if (controller.timeline.isEmpty) return Text('Nothing has happened yet.', style: text.bodyMedium?.copyWith(color: t.textMuted));
    return Card(
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: AppSpacing.md, vertical: AppSpacing.xs),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            for (final item in controller.timeline) TimelineTile(item: item),
            if (controller.timelineError != null) Text(controller.timelineError!, style: text.bodySmall?.copyWith(color: t.danger)),
            if (controller.timelineHasMore)
              TextButton(
                key: const Key('timeline-more'),
                onPressed: controller.timelineLoading ? null : controller.loadMoreTimeline,
                child: controller.timelineLoading ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2)) : const Text('Load older activity'),
              ),
          ],
        ),
      ),
    );
  }
}
