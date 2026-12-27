import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/speech/speech_engine.dart';
import '../../core/widgets/status_chip.dart';
import '../models/recruiter_models.dart';
import '../services/load_status.dart';
import '../services/recruiter_api.dart';

/// The shared frame of the recruiter bottom sheets: drag handle, title, body, keyboard inset.
class SheetFrame extends StatelessWidget {
  const SheetFrame({super.key, required this.title, this.subtitle, required this.child});

  final String title;
  final String? subtitle;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return SafeArea(
      child: SingleChildScrollView(
        padding: EdgeInsets.fromLTRB(AppSpacing.xl, AppSpacing.sm, AppSpacing.xl, AppSpacing.xl + MediaQuery.viewInsetsOf(context).bottom),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(title, style: text.titleLarge),
            if (subtitle != null) ...[
              const SizedBox(height: 2),
              Text(subtitle!, style: text.bodyMedium?.copyWith(color: t.textMuted)),
            ],
            const SizedBox(height: AppSpacing.lg),
            child,
          ],
        ),
      ),
    );
  }
}

Future<T?> _showSheet<T>(BuildContext context, WidgetBuilder builder) =>
    showModalBottomSheet<T>(context: context, isScrollControlled: true, useSafeArea: true, showDragHandle: true, builder: builder);

/// What the reject sheet returns.
class RejectChoice {
  const RejectChoice(this.reason, this.note);

  final RejectReason reason;
  final String? note;
}

/// "Reject [name]?": pick an outcome reason (required) and add an optional note.
Future<RejectChoice?> showRejectSheet(BuildContext context, {required String candidateName, required List<RejectReason> reasons}) =>
    _showSheet<RejectChoice>(context, (_) => _RejectSheet(candidateName: candidateName, reasons: reasons));

class _RejectSheet extends StatefulWidget {
  const _RejectSheet({required this.candidateName, required this.reasons});

  final String candidateName;
  final List<RejectReason> reasons;

  @override
  State<_RejectSheet> createState() => _RejectSheetState();
}

class _RejectSheetState extends State<_RejectSheet> {
  RejectReason? _selected;
  final _note = TextEditingController();

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return SheetFrame(
      key: const Key('reject-sheet'),
      title: 'Reject ${widget.candidateName}?',
      subtitle: 'Pick the outcome reason. It is recorded on the application.',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (widget.reasons.isEmpty)
            Text('No outcome reasons are set up for this job yet.', style: TextStyle(color: t.textMuted))
          else
            RadioGroup<String>(
              groupValue: _selected?.id,
              onChanged: (id) => setState(() => _selected = widget.reasons.firstWhere((r) => r.id == id)),
              child: Column(
                children: [
                  for (final r in widget.reasons)
                    RadioListTile<String>(
                      key: Key('reason-${r.id}'),
                      value: r.id,
                      title: Text(r.name),
                      contentPadding: EdgeInsets.zero,
                      visualDensity: VisualDensity.standard,
                    ),
                ],
              ),
            ),
          const SizedBox(height: AppSpacing.md),
          TextField(
            key: const Key('reject-note'),
            controller: _note,
            minLines: 1,
            maxLines: 3,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: 'Note (optional)'),
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('reject-confirm'),
            style: FilledButton.styleFrom(backgroundColor: t.danger, foregroundColor: t.isDark ? BrandColors.ink : t.onPrimary),
            onPressed: _selected == null
                ? null
                : () => Navigator.pop(context, RejectChoice(_selected!, _note.text.trim().isEmpty ? null : _note.text.trim())),
            child: const Text('Reject candidate'),
          ),
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('Cancel')),
        ],
      ),
    );
  }
}

/// "Move to...": the other stages of the ticket's pipeline; a stage the rules refuse is shown with
/// the reason and cannot be picked. Returns the chosen stage id.
Future<String?> showMoveToSheet(BuildContext context, {required RecruiterApi api, required TicketCard card}) =>
    _showSheet<String>(context, (_) => _MoveToSheet(api: api, card: card));

class _MoveToSheet extends StatefulWidget {
  const _MoveToSheet({required this.api, required this.card});

  final RecruiterApi api;
  final TicketCard card;

  @override
  State<_MoveToSheet> createState() => _MoveToSheetState();
}

class _MoveToSheetState extends State<_MoveToSheet> {
  late Future<List<StageTransition>> _future = widget.api.transitions(widget.card.ticketId);

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return SheetFrame(
      key: const Key('move-to-sheet'),
      title: 'Move ${widget.card.candidateName} to...',
      subtitle: 'Now in ${widget.card.stageName}',
      child: FutureBuilder<List<StageTransition>>(
        future: _future,
        builder: (context, snap) {
          if (snap.connectionState != ConnectionState.done) {
            return const Padding(padding: EdgeInsets.all(AppSpacing.xl), child: Center(child: CircularProgressIndicator()));
          }
          if (snap.hasError) {
            return Column(
              children: [
                Text(errorText(snap.error!), style: TextStyle(color: t.danger)),
                TextButton(onPressed: () => setState(() => _future = widget.api.transitions(widget.card.ticketId)), child: const Text('Try again')),
              ],
            );
          }
          final stages = snap.data!.where((s) => s.stageId != widget.card.stageId).toList();
          if (stages.isEmpty) return Text('There is nowhere else to move this candidate.', style: TextStyle(color: t.textMuted));
          return Column(
            children: [
              for (final s in stages)
                ListTile(
                  key: Key('move-${s.stageId}'),
                  contentPadding: EdgeInsets.zero,
                  minTileHeight: AppSpacing.touchTarget,
                  enabled: s.isAvailable,
                  leading: Icon(s.isAvailable ? Icons.arrow_forward_rounded : Icons.lock_outline_rounded, color: s.isAvailable ? t.accent : t.textFaint),
                  title: Text(s.stageName),
                  subtitle: s.isAvailable
                      ? (s.transitionName == null ? null : Text(s.transitionName!))
                      : Text(s.disabledReasons.isEmpty ? 'Not available right now.' : s.disabledReasons.join(' ')),
                  onTap: s.isAvailable ? () => Navigator.pop(context, s.stageId) : null,
                ),
            ],
          );
        },
      ),
    );
  }
}

/// What the quick-note sheet returns: the text and whether it was dictated (stored as kind
/// VoiceNote; only this text is sent, the audio never leaves the phone).
class QuickNote {
  const QuickNote(this.body, {this.voice = false});

  final String body;
  final bool voice;
}

/// Quick note in two taps: open, type (dictate with the mic, or pick a phrase), save.
Future<QuickNote?> showQuickNoteSheet(BuildContext context, {required String candidateName}) {
  final engine = Provider.of<SpeechEngine>(context, listen: false);
  return _showSheet<QuickNote>(context, (_) => _QuickNoteSheet(candidateName: candidateName, engine: engine));
}

class _QuickNoteSheet extends StatefulWidget {
  const _QuickNoteSheet({required this.candidateName, required this.engine});

  final String candidateName;
  final SpeechEngine engine;

  @override
  State<_QuickNoteSheet> createState() => _QuickNoteSheetState();
}

class _QuickNoteSheetState extends State<_QuickNoteSheet> {
  static const _phrases = ['Left a voicemail', 'Will call back', 'Sent the job details', 'Strong candidate'];
  final _controller = TextEditingController();
  bool _listening = false;
  bool _voice = false;
  bool _ready = false;
  String _base = '';
  String? _notice;

  @override
  void initState() {
    super.initState();
    _controller.addListener(() => setState(() {}));
  }

  @override
  void dispose() {
    if (_listening) widget.engine.cancel();
    _controller.dispose();
    super.dispose();
  }

  Future<void> _toggleMic() async {
    if (_listening) {
      await widget.engine.stop();
      return;
    }
    setState(() => _notice = null);
    if (!_ready) {
      final availability = await widget.engine.prepare();
      if (!mounted) return;
      switch (availability) {
        case SpeechAvailability.available:
          _ready = true;
        case SpeechAvailability.denied:
          setState(() => _notice = 'Microphone access is off for HireHub. Turn it on in Settings to dictate, or type your note.');
          return;
        case SpeechAvailability.unavailable:
          setState(() => _notice = 'Dictation is not available on this device. Type your note instead.');
          return;
      }
    }
    FocusManager.instance.primaryFocus?.unfocus();
    _base = _controller.text.trimRight();
    setState(() => _listening = true);
    await widget.engine.start(
      onText: (text, isFinal) {
        if (!mounted || text.trim().isEmpty) return;
        _voice = true;
        _controller.text = _base.isEmpty ? text : '$_base $text';
      },
      onDone: () {
        if (mounted) setState(() => _listening = false);
      },
      onError: (reason) {
        if (!mounted) return;
        setState(() {
          _listening = false;
          _notice = 'Dictation stopped. You can keep typing.';
        });
      },
    );
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final body = _controller.text.trim();
    return SheetFrame(
      key: const Key('quick-note-sheet'),
      title: 'Note on ${widget.candidateName}',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: TextField(
                  key: const Key('note-field'),
                  controller: _controller,
                  autofocus: true,
                  readOnly: _listening,
                  minLines: 2,
                  maxLines: 5,
                  textCapitalization: TextCapitalization.sentences,
                  decoration: const InputDecoration(labelText: 'What should the team know?', floatingLabelBehavior: FloatingLabelBehavior.always),
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: IconButton.filledTonal(
                  key: const Key('note-mic'),
                  tooltip: _listening ? 'Stop dictating' : 'Dictate a note',
                  constraints: const BoxConstraints(minWidth: AppSpacing.touchTarget, minHeight: AppSpacing.touchTarget),
                  style: _listening ? IconButton.styleFrom(backgroundColor: t.danger, foregroundColor: t.isDark ? BrandColors.ink : t.onPrimary) : null,
                  onPressed: _toggleMic,
                  icon: Icon(_listening ? Icons.stop_rounded : Icons.mic_rounded),
                ),
              ),
            ],
          ),
          if (_listening)
            Padding(
              padding: const EdgeInsets.only(top: AppSpacing.sm),
              child: Semantics(
                key: const Key('note-listening'),
                liveRegion: true,
                child: Row(
                  children: [
                    Icon(Icons.graphic_eq_rounded, size: 18, color: t.danger),
                    const SizedBox(width: AppSpacing.sm),
                    Expanded(child: Text('Listening. Speak your note, then tap stop to edit it.', style: text.bodySmall?.copyWith(color: t.textMuted))),
                  ],
                ),
              ),
            ),
          if (_notice != null)
            Container(
              key: const Key('note-voice-notice'),
              margin: const EdgeInsets.only(top: AppSpacing.sm),
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: BoxDecoration(color: t.warningSoft, borderRadius: AppRadius.mdAll),
              child: Semantics(
                liveRegion: true,
                child: Row(
                  children: [
                    Icon(Icons.mic_off_rounded, color: t.warning, size: 20),
                    const SizedBox(width: AppSpacing.sm),
                    Expanded(child: Text(_notice!, style: TextStyle(color: t.warning))),
                  ],
                ),
              ),
            ),
          Padding(
            padding: const EdgeInsets.only(top: AppSpacing.sm),
            child: Text('Dictation runs on your phone. The audio is never saved or sent; only the text you save is.', style: text.bodySmall?.copyWith(color: t.textFaint)),
          ),
          const SizedBox(height: AppSpacing.md),
          Wrap(
            spacing: AppSpacing.sm,
            runSpacing: AppSpacing.sm,
            children: [
              for (final p in _phrases)
                ActionChip(
                  label: Text(p),
                  onPressed: _listening
                      ? null
                      : () => setState(() {
                            _controller.text = p;
                            _controller.selection = TextSelection.collapsed(offset: p.length);
                          }),
                ),
            ],
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('note-save'),
            onPressed: body.isEmpty || _listening ? null : () => Navigator.pop(context, QuickNote(body, voice: _voice)),
            child: const Text('Save note'),
          ),
        ],
      ),
    );
  }
}

/// What the call or text log sheet returns.
class ContactLogEntry {
  const ContactLogEntry(this.outcome, this.note);

  final ContactOutcome outcome;
  final String? note;
}

/// "Log this call?": outcome chips (required), optional note, Save or Skip. Null means Skip.
Future<ContactLogEntry?> showContactLogSheet(BuildContext context, {required NoteKind kind, required String candidateName}) =>
    _showSheet<ContactLogEntry>(context, (_) => _ContactLogSheet(kind: kind, candidateName: candidateName));

class _ContactLogSheet extends StatefulWidget {
  const _ContactLogSheet({required this.kind, required this.candidateName});

  final NoteKind kind;
  final String candidateName;

  @override
  State<_ContactLogSheet> createState() => _ContactLogSheetState();
}

class _ContactLogSheetState extends State<_ContactLogSheet> {
  late ContactOutcome? _outcome = widget.kind == NoteKind.text ? ContactOutcome.texted : null;
  final _note = TextEditingController();

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final noun = widget.kind == NoteKind.text ? 'text' : 'call';
    return SheetFrame(
      key: const Key('contact-log-sheet'),
      title: 'Log this $noun?',
      subtitle: widget.candidateName,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Wrap(
            spacing: AppSpacing.sm,
            runSpacing: AppSpacing.sm,
            children: [
              for (final o in ContactOutcome.values)
                ConstrainedBox(
                  constraints: const BoxConstraints(minHeight: AppSpacing.touchTarget),
                  child: ChoiceChip(
                    key: Key('outcome-${o.wire}'),
                    label: Text(o.label),
                    selected: _outcome == o,
                    showCheckmark: false,
                    onSelected: (_) => setState(() => _outcome = o),
                  ),
                ),
            ],
          ),
          const SizedBox(height: AppSpacing.lg),
          TextField(
            key: const Key('log-note'),
            controller: _note,
            minLines: 1,
            maxLines: 3,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: 'Note (optional)'),
          ),
          const SizedBox(height: AppSpacing.lg),
          Row(
            children: [
              Expanded(child: OutlinedButton(key: const Key('log-skip'), onPressed: () => Navigator.pop(context), child: const Text('Skip'))),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: FilledButton(
                  key: const Key('log-save'),
                  onPressed: _outcome == null
                      ? null
                      : () => Navigator.pop(context, ContactLogEntry(_outcome!, _note.text.trim().isEmpty ? null : _note.text.trim())),
                  child: const Text('Save'),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

/// The action a person picked in the ticket actions sheet.
enum TicketAction { advance, reject, moveTo, note, open }

/// The button alternative to swiping and long-pressing: everything a board card offers, with a
/// blocked ticket's reason in place of the move actions.
Future<TicketAction?> showTicketActionsSheet(BuildContext context, {required TicketCard card, required String? nextStageName, bool readOnly = false}) =>
    _showSheet<TicketAction>(context, (_) => _TicketActionsSheet(card: card, nextStageName: nextStageName, readOnly: readOnly));

class _TicketActionsSheet extends StatelessWidget {
  const _TicketActionsSheet({required this.card, required this.nextStageName, required this.readOnly});

  final TicketCard card;
  final String? nextStageName;
  final bool readOnly;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    Widget tile(String key, IconData icon, String title, TicketAction action, {String? subtitle, bool enabled = true, Color? color}) => ListTile(
          key: Key(key),
          contentPadding: EdgeInsets.zero,
          minTileHeight: AppSpacing.touchTarget,
          enabled: enabled,
          leading: Icon(icon, color: enabled ? (color ?? t.accent) : t.textFaint),
          title: Text(title),
          subtitle: subtitle == null ? null : Text(subtitle),
          onTap: enabled ? () => Navigator.pop(context, action) : null,
        );
    final blocked = card.isBlocked ? card.blockedReason : null;
    return SheetFrame(
      key: const Key('ticket-actions-sheet'),
      title: card.candidateName,
      subtitle: '${card.stageName}  ·  ${card.jobTitle}',
      child: Column(
        children: [
          if (blocked != null && !readOnly)
            Container(
              margin: const EdgeInsets.only(bottom: AppSpacing.sm),
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: BoxDecoration(color: t.warningSoft, borderRadius: AppRadius.mdAll),
              child: Row(
                children: [
                  Icon(Icons.lock_outline_rounded, color: t.warning, size: 20),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(child: Text('Blocked: $blocked', style: TextStyle(color: t.warning))),
                ],
              ),
            ),
          if (readOnly)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: Text('Your role can view this board but not move candidates.', style: TextStyle(color: t.textMuted)),
            )
          else ...[
            tile(
              'action-advance',
              Icons.arrow_forward_rounded,
              nextStageName == null ? 'Advance (last stage)' : 'Advance to $nextStageName',
              TicketAction.advance,
              enabled: blocked == null && nextStageName != null,
            ),
            tile('action-move', Icons.swap_horiz_rounded, 'Move to...', TicketAction.moveTo, enabled: blocked == null),
            tile('action-reject', Icons.close_rounded, 'Reject...', TicketAction.reject, enabled: blocked == null, color: t.danger),
          ],
          tile('action-note', Icons.edit_note_rounded, 'Add a note', TicketAction.note),
          tile('action-open', Icons.person_outline_rounded, 'Open candidate', TicketAction.open),
        ],
      ),
    );
  }
}

/// A small stalled / blocked marker used by the board and Today cards.
class StalledChip extends StatelessWidget {
  const StalledChip({super.key, required this.card});

  final TicketCard card;

  @override
  Widget build(BuildContext context) {
    final target = card.targetDays;
    return StatusChip(label: target == null ? 'Stalled' : 'Stalled · target ${target}d', tone: StatusTone.warning, icon: Icons.hourglass_bottom_rounded);
  }
}

/// Approve or reject confirmation: the summary of what is decided, a note (optional for approve,
/// required for reject) and one confirm button. Returns the note (empty for none), or null when
/// cancelled.
Future<String?> showDecisionSheet(
  BuildContext context, {
  required bool approve,
  required String title,
  required String summary,
  String confirmLabel = '',
}) =>
    _showSheet<String>(context, (_) => _DecisionSheet(approve: approve, title: title, summary: summary, confirmLabel: confirmLabel));

class _DecisionSheet extends StatefulWidget {
  const _DecisionSheet({required this.approve, required this.title, required this.summary, required this.confirmLabel});

  final bool approve;
  final String title;
  final String summary;
  final String confirmLabel;

  @override
  State<_DecisionSheet> createState() => _DecisionSheetState();
}

class _DecisionSheetState extends State<_DecisionSheet> {
  final _note = TextEditingController();

  @override
  void initState() {
    super.initState();
    _note.addListener(() => setState(() {}));
  }

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final note = _note.text.trim();
    final tooLong = note.length > 500;
    final canConfirm = !tooLong && (widget.approve || note.isNotEmpty);
    final label = widget.confirmLabel.isNotEmpty ? widget.confirmLabel : (widget.approve ? 'Approve' : 'Reject');
    return SheetFrame(
      key: Key(widget.approve ? 'approve-sheet' : 'reject-approval-sheet'),
      title: widget.title,
      subtitle: widget.summary,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            key: const Key('decision-note'),
            controller: _note,
            autofocus: !widget.approve,
            minLines: 2,
            maxLines: 4,
            textCapitalization: TextCapitalization.sentences,
            decoration: InputDecoration(
              labelText: widget.approve ? 'Note (optional)' : 'Why are you rejecting this?',
              helperText: widget.approve ? null : 'A note is required. The requester sees it.',
              errorText: tooLong ? 'Keep the note to 500 characters or fewer.' : null,
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('decision-confirm'),
            style: widget.approve ? null : FilledButton.styleFrom(backgroundColor: t.danger, foregroundColor: t.isDark ? BrandColors.ink : t.onPrimary),
            onPressed: canConfirm ? () => Navigator.pop(context, _note.text.trim()) : null,
            child: Text(label),
          ),
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('Cancel')),
        ],
      ),
    );
  }
}

/// The hiring manager's thumbs: an optional comment, then confirm. Returns the comment (empty for
/// none) or null when cancelled.
Future<String?> showReviewSheet(BuildContext context, {required bool up, required String candidateName}) =>
    _showSheet<String>(context, (_) => _ReviewSheet(up: up, candidateName: candidateName));

class _ReviewSheet extends StatefulWidget {
  const _ReviewSheet({required this.up, required this.candidateName});

  final bool up;
  final String candidateName;

  @override
  State<_ReviewSheet> createState() => _ReviewSheetState();
}

class _ReviewSheetState extends State<_ReviewSheet> {
  final _comment = TextEditingController();

  @override
  void dispose() {
    _comment.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return SheetFrame(
      key: const Key('review-sheet'),
      title: widget.up ? 'Thumbs up for ${widget.candidateName}?' : 'Thumbs down for ${widget.candidateName}?',
      subtitle: 'Your view is added to the candidate\'s notes for the recruiter.',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            key: const Key('review-comment'),
            controller: _comment,
            minLines: 2,
            maxLines: 4,
            maxLength: 1000,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: 'Comment (optional)'),
          ),
          const SizedBox(height: AppSpacing.md),
          FilledButton.icon(
            key: const Key('review-confirm'),
            style: widget.up ? null : FilledButton.styleFrom(backgroundColor: t.danger, foregroundColor: t.isDark ? BrandColors.ink : t.onPrimary),
            onPressed: () => Navigator.pop(context, _comment.text.trim()),
            icon: Icon(widget.up ? Icons.thumb_up_alt_rounded : Icons.thumb_down_alt_rounded),
            label: Text(widget.up ? 'Thumbs up' : 'Thumbs down'),
          ),
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('Cancel')),
        ],
      ),
    );
  }
}

/// What the new message sheet returns.
class NewMessage {
  const NewMessage(this.ticketId, this.body);

  final String ticketId;
  final String body;
}

/// "Message [name]": pick the application the message is about (when there are several) and write
/// the first message. The server starts the conversation or posts into the existing one.
Future<NewMessage?> showNewMessageSheet(BuildContext context, {required String candidateName, required List<TicketCard> applications}) =>
    _showSheet<NewMessage>(context, (_) => _NewMessageSheet(candidateName: candidateName, applications: applications));

class _NewMessageSheet extends StatefulWidget {
  const _NewMessageSheet({required this.candidateName, required this.applications});

  final String candidateName;
  final List<TicketCard> applications;

  @override
  State<_NewMessageSheet> createState() => _NewMessageSheetState();
}

class _NewMessageSheetState extends State<_NewMessageSheet> {
  late String _ticketId = widget.applications.first.ticketId;
  final _body = TextEditingController();

  @override
  void initState() {
    super.initState();
    _body.addListener(() => setState(() {}));
  }

  @override
  void dispose() {
    _body.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final body = _body.text.trim();
    return SheetFrame(
      key: const Key('new-message-sheet'),
      title: 'Message ${widget.candidateName}',
      subtitle: 'They get it in the HireHub app and by email.',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (widget.applications.length > 1) ...[
            Text('About which application?', style: Theme.of(context).textTheme.labelLarge),
            RadioGroup<String>(
              groupValue: _ticketId,
              onChanged: (id) => setState(() => _ticketId = id ?? _ticketId),
              child: Column(
                children: [
                  for (final a in widget.applications)
                    RadioListTile<String>(
                      key: Key('about-${a.ticketId}'),
                      value: a.ticketId,
                      title: Text(a.jobTitle),
                      subtitle: Text(a.stageName),
                      contentPadding: EdgeInsets.zero,
                    ),
                ],
              ),
            ),
          ],
          TextField(
            key: const Key('new-message-body'),
            controller: _body,
            autofocus: true,
            minLines: 3,
            maxLines: 6,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: 'Message'),
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton.icon(
            key: const Key('new-message-send'),
            onPressed: body.isEmpty ? null : () => Navigator.pop(context, NewMessage(_ticketId, body)),
            icon: const Icon(Icons.send_rounded),
            label: const Text('Send'),
          ),
        ],
      ),
    );
  }
}
