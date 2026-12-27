import 'dart:async';

import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/workflow_models.dart';
import '../services/load_status.dart';
import '../services/recruiter_api.dart';
import '../services/scorecard_controller.dart';
import '../widgets/feedback.dart';
import '../widgets/format.dart';

/// The scorecard of one interview: a rating per attribute, the kit's questions, an overall
/// recommendation and notes. The draft saves itself two seconds after the last edit, when the app
/// goes to the background and when the screen closes; Submit locks it.
class RecruiterScorecardScreen extends StatefulWidget {
  const RecruiterScorecardScreen({
    super.key,
    required this.panelId,
    this.autosaveDelay = const Duration(seconds: 2),
  });

  final String panelId;
  final Duration autosaveDelay;

  @override
  State<RecruiterScorecardScreen> createState() =>
      _RecruiterScorecardScreenState();
}

class _RecruiterScorecardScreenState extends State<RecruiterScorecardScreen>
    with WidgetsBindingObserver {
  late final ScorecardController _controller = ScorecardController(
    api: context.read<RecruiterApi>(),
    panelId: widget.panelId,
    autosaveDelay: widget.autosaveDelay,
  )..load();
  final Map<String, TextEditingController> _answerFields = {};
  TextEditingController? _notesField;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _controller.addListener(_syncFields);
  }

  /// Text fields are created once the form (and my saved draft) is known.
  void _syncFields() {
    if (_controller.status != LoadStatus.ready || _notesField != null) return;
    _notesField = TextEditingController(text: _controller.notes);
    for (final q in _controller.form!.questions) {
      _answerFields[q.id] = TextEditingController(
        text: _controller.answers[q.id] ?? '',
      );
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused || state == AppLifecycleState.hidden) {
      unawaited(_controller.flush());
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _controller.removeListener(_syncFields);
    // Leaving saves the draft; the controller is disposed once that finished.
    unawaited(_controller.flush().whenComplete(_controller.dispose));
    _notesField?.dispose();
    for (final f in _answerFields.values) {
      f.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    final c = _controller;
    if (c.overall == null) {
      showInfo(context, 'Choose an overall recommendation before submitting.');
      return;
    }
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Submit this scorecard?'),
        content: const Text('Once submitted it cannot be changed.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('Keep editing'),
          ),
          FilledButton(
            key: const Key('scorecard-submit-confirm'),
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('Submit'),
          ),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    final problem = await c.submit();
    if (!mounted) return;
    if (problem == null) {
      showInfo(context, 'Scorecard submitted');
    } else {
      showRetry(context, problem, _submit);
    }
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final form = _controller.form;
        return Scaffold(
          appBar: AppBar(
            title: Text(
              form == null ? 'Scorecard' : 'Scorecard: ${form.candidateName}',
              overflow: TextOverflow.ellipsis,
            ),
            actions: [
              if (form != null)
                IconButton(
                  key: const Key('scorecard-open-candidate'),
                  tooltip: 'Open ${form.candidateName}',
                  icon: const Icon(Icons.person_outline_rounded),
                  onPressed: () =>
                      context.push(Routes.candidateCard(form.candidateId)),
                ),
            ],
          ),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 4),
            LoadStatus.error => ErrorState(
              message: _controller.error ?? 'We could not load this scorecard.',
              onRetry: _controller.load,
            ),
            LoadStatus.ready => _Form(
              controller: _controller,
              form: form!,
              notes: _notesField!,
              answers: _answerFields,
            ),
          },
          // In the bottom bar slot so a snackbar floats above Submit instead of covering it.
          bottomNavigationBar: _controller.status == LoadStatus.ready
              ? _SubmitBar(controller: _controller, onSubmit: _submit)
              : null,
        );
      },
    );
  }
}

class _Form extends StatelessWidget {
  const _Form({
    required this.controller,
    required this.form,
    required this.notes,
    required this.answers,
  });

  final ScorecardController controller;
  final ScorecardForm form;
  final TextEditingController notes;
  final Map<String, TextEditingController> answers;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final locked = controller.submitted;
    final attributeCount = form.categories.fold<int>(
      0,
      (n, c) => n + c.attributes.length,
    );
    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.gutter,
        AppSpacing.sm,
        AppSpacing.gutter,
        AppSpacing.xl,
      ),
      children: [
        Card(
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              children: [
                Avatar(name: form.candidateName, size: 48),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(form.candidateName, style: text.titleMedium),
                      Text(
                        '${form.jobTitle}  ·  ${dateTimeLabel(form.scheduledStart)}',
                        style: text.bodySmall?.copyWith(color: t.textMuted),
                      ),
                      if (form.kitName != null)
                        Text(
                          form.kitName!,
                          style: text.bodySmall?.copyWith(color: t.textFaint),
                        ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
        const SizedBox(height: AppSpacing.md),
        _SaveStatus(controller: controller),
        if (attributeCount == 0 && form.questions.isEmpty)
          Padding(
            padding: const EdgeInsets.only(top: AppSpacing.lg),
            child: Text(
              'This scorecard has no attributes yet. You can still give an overall recommendation.',
              style: text.bodyMedium?.copyWith(color: t.textMuted),
            ),
          ),
        for (final category in form.categories)
          if (category.attributes.isNotEmpty) ...[
            _SectionTitle(category.name),
            for (final a in category.attributes)
              _AttributeRow(
                attribute: a,
                controller: controller,
                locked: locked,
              ),
          ],
        if (form.questions.isNotEmpty) ...[
          const _SectionTitle('Questions'),
          for (final q in form.questions)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.md),
              child: TextField(
                key: Key('answer-${q.id}'),
                controller: answers[q.id],
                enabled: !locked,
                minLines: 2,
                maxLines: 5,
                textCapitalization: TextCapitalization.sentences,
                decoration: InputDecoration(
                  labelText: q.text,
                  alignLabelWithHint: true,
                ),
                onChanged: (v) => controller.setAnswer(q.id, v),
              ),
            ),
        ],
        const _SectionTitle('Overall recommendation'),
        _RatingChips(
          keyPrefix: 'overall',
          label: 'Overall recommendation',
          selected: controller.overall,
          enabled: !locked,
          onPick: controller.setOverall,
        ),
        const SizedBox(height: AppSpacing.lg),
        TextField(
          key: const Key('scorecard-notes'),
          controller: notes,
          enabled: !locked,
          minLines: 3,
          maxLines: 8,
          textCapitalization: TextCapitalization.sentences,
          decoration: const InputDecoration(
            labelText: 'Notes',
            alignLabelWithHint: true,
          ),
          onChanged: controller.setNotes,
        ),
      ],
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.title);

  final String title;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: AppSpacing.xl, bottom: AppSpacing.sm),
    child: Semantics(
      header: true,
      child: Text(title, style: Theme.of(context).textTheme.titleMedium),
    ),
  );
}

class _SaveStatus extends StatelessWidget {
  const _SaveStatus({required this.controller});

  final ScorecardController controller;

  @override
  Widget build(BuildContext context) {
    if (controller.submitted) {
      return const Align(
        alignment: Alignment.centerLeft,
        child: StatusChip(
          label: 'Submitted. This scorecard is locked.',
          tone: StatusTone.success,
          icon: Icons.lock_outline_rounded,
        ),
      );
    }
    switch (controller.saveState) {
      case SaveState.idle:
        return const Align(
          alignment: Alignment.centerLeft,
          child: StatusChip(label: 'Not started', tone: StatusTone.neutral),
        );
      case SaveState.dirty:
        return const Align(
          alignment: Alignment.centerLeft,
          child: StatusChip(
            label: 'Unsaved changes',
            tone: StatusTone.neutral,
            icon: Icons.edit_outlined,
          ),
        );
      case SaveState.saving:
        return const Align(
          alignment: Alignment.centerLeft,
          child: StatusChip(
            label: 'Saving draft...',
            tone: StatusTone.neutral,
            icon: Icons.sync_rounded,
          ),
        );
      case SaveState.saved:
        return const Align(
          alignment: Alignment.centerLeft,
          child: StatusChip(
            label: 'Draft saved',
            tone: StatusTone.success,
            icon: Icons.cloud_done_outlined,
          ),
        );
      case SaveState.failed:
        return Row(
          children: [
            const StatusChip(
              label: 'Draft not saved',
              tone: StatusTone.warning,
              icon: Icons.cloud_off_rounded,
            ),
            const SizedBox(width: AppSpacing.sm),
            TextButton(
              key: const Key('scorecard-retry-save'),
              onPressed: controller.flush,
              child: const Text('Retry'),
            ),
          ],
        );
    }
  }
}

class _AttributeRow extends StatelessWidget {
  const _AttributeRow({
    required this.attribute,
    required this.controller,
    required this.locked,
  });

  final FormAttribute attribute;
  final ScorecardController controller;
  final bool locked;

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.lg),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Flexible(child: Text(attribute.name, style: text.titleSmall)),
              if (attribute.isFocus) ...[
                const SizedBox(width: AppSpacing.sm),
                const StatusChip(label: 'Focus', tone: StatusTone.brand),
              ],
            ],
          ),
          const SizedBox(height: AppSpacing.sm),
          _RatingChips(
            keyPrefix: 'rate-${attribute.id}',
            label: attribute.name,
            selected: controller.ratings[attribute.id],
            enabled: !locked,
            onPick: (r) => controller.setRating(attribute.id, r),
          ),
        ],
      ),
    );
  }
}

class _RatingChips extends StatelessWidget {
  const _RatingChips({
    required this.keyPrefix,
    required this.label,
    required this.selected,
    required this.enabled,
    required this.onPick,
  });

  final String keyPrefix;
  final String label;
  final ScorecardRating? selected;
  final bool enabled;
  final void Function(ScorecardRating) onPick;

  @override
  Widget build(BuildContext context) {
    return Wrap(
      spacing: AppSpacing.sm,
      runSpacing: AppSpacing.sm,
      children: [
        for (final r in ScorecardRating.values)
          ConstrainedBox(
            constraints: const BoxConstraints(
              minHeight: AppSpacing.touchTarget,
            ),
            child: Semantics(
              label: '$label: ${r.label}',
              button: true,
              selected: selected == r,
              excludeSemantics: true,
              onTap: enabled ? () => onPick(r) : null,
              child: ChoiceChip(
                key: Key('$keyPrefix-${r.wire}'),
                label: Text(r.label),
                selected: selected == r,
                showCheckmark: false,
                onSelected: enabled ? (_) => onPick(r) : null,
              ),
            ),
          ),
      ],
    );
  }
}

class _SubmitBar extends StatelessWidget {
  const _SubmitBar({required this.controller, required this.onSubmit});

  final ScorecardController controller;
  final VoidCallback onSubmit;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    if (controller.submitted) return const SizedBox.shrink();
    return DecoratedBox(
      decoration: BoxDecoration(
        color: t.surface,
        border: Border(top: BorderSide(color: t.border)),
      ),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.gutter,
            AppSpacing.md,
            AppSpacing.gutter,
            AppSpacing.md,
          ),
          child: FilledButton(
            key: const Key('scorecard-submit'),
            style: FilledButton.styleFrom(
              minimumSize: const Size(double.infinity, AppSpacing.touchTarget),
            ),
            onPressed: controller.submitting ? null : onSubmit,
            child: controller.submitting
                ? const SizedBox(
                    width: 20,
                    height: 20,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : const Text('Submit scorecard'),
          ),
        ),
      ),
    );
  }
}
