import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/models/availability_models.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/loading_button.dart';
import '../../core/widgets/state_views.dart';
import '../services/candidate_api.dart';
import '../services/load_controller.dart';
import '../widgets/candidate_widgets.dart';

/// "Availability & preferences" (Profile): when the candidate can start, where, which shift, for how
/// long, the lowest pay and which specialties, plus "Still accurate" to restart the 30-day clock
/// without changing anything. Saving also counts as confirming.
class CandidateAvailabilityScreen extends StatefulWidget {
  const CandidateAvailabilityScreen({super.key});

  @override
  State<CandidateAvailabilityScreen> createState() => _CandidateAvailabilityScreenState();
}

class _CandidateAvailabilityScreenState extends State<CandidateAvailabilityScreen> {
  late final CandidateApi _api = context.read<CandidateApi>();
  late final LoadController<CandidateAvailability> _controller = LoadController(_api.availability)..load();

  bool _seeded = false;
  bool _dirty = false;
  bool _saving = false;
  bool _confirming = false;

  List<AvailabilityWindow> _windows = [];
  List<String> _states = [];
  List<String> _specialties = [];
  ShiftPreference? _shift;
  TravelPreference? _travel;
  RatePeriod? _ratePeriod;
  final _minWeeks = TextEditingController();
  final _maxWeeks = TextEditingController();
  final _rate = TextEditingController();
  final _notes = TextEditingController();
  Map<String, String> _errors = {};

  static const _maxWindows = 10;

  @override
  void initState() {
    super.initState();
    _controller.addListener(_seed);
  }

  @override
  void dispose() {
    _controller.removeListener(_seed);
    _controller.dispose();
    for (final c in [_minWeeks, _maxWeeks, _rate, _notes]) {
      c.dispose();
    }
    super.dispose();
  }

  /// Fills the form once, from the first answer. Later refreshes never overwrite what is being typed.
  void _seed() {
    if (_seeded || _controller.status != LoadStatus.ready) return;
    _seeded = true;
    final a = _controller.data!;
    setState(() => _fill(a));
  }

  void _fill(CandidateAvailability a) {
    _windows = [...a.windows];
    _states = [...a.preferredStates];
    _specialties = [...a.specialties];
    _shift = a.shift;
    _travel = a.travelPreference;
    _ratePeriod = a.ratePeriod;
    _minWeeks.text = a.minWeeks?.toString() ?? '';
    _maxWeeks.text = a.maxWeeks?.toString() ?? '';
    _rate.text = a.minRate == null ? '' : (a.minRate! == a.minRate!.roundToDouble() ? a.minRate!.toStringAsFixed(0) : a.minRate!.toStringAsFixed(2));
    _notes.text = a.notes ?? '';
    _dirty = false;
    _errors = {};
  }

  void _touch(VoidCallback change) => setState(() {
        change();
        _dirty = true;
      });

  Future<void> _addWindow() async {
    final today = DateUtils.dateOnly(DateTime.now());
    final range = await showDateRangePicker(
      context: context,
      firstDate: today,
      lastDate: DateTime(today.year + 3, today.month, today.day),
      helpText: 'When can you start and stop?',
      saveText: 'Add',
    );
    if (range == null || !mounted) return;
    _touch(() => _windows = [..._windows, AvailabilityWindow(from: DateUtils.dateOnly(range.start), to: DateUtils.dateOnly(range.end))]
      ..sort((a, b) => a.from.compareTo(b.from)));
  }

  /// Checks what the server checks, so the person gets a message under the field.
  Map<String, String> _validate() {
    final errors = <String, String>{};
    final lo = _minWeeks.text.trim().isEmpty ? null : int.tryParse(_minWeeks.text.trim());
    final hi = _maxWeeks.text.trim().isEmpty ? null : int.tryParse(_maxWeeks.text.trim());
    if (_minWeeks.text.trim().isNotEmpty && (lo == null || lo < 1 || lo > 104)) errors['minWeeks'] = 'Enter 1 to 104 weeks';
    if (_maxWeeks.text.trim().isNotEmpty && (hi == null || hi < 1 || hi > 104)) errors['maxWeeks'] = 'Enter 1 to 104 weeks';
    if (errors.isEmpty && lo != null && hi != null && lo > hi) errors['maxWeeks'] = 'Must be at least the shortest';
    if (_rate.text.trim().isNotEmpty) {
      final r = double.tryParse(_rate.text.trim().replaceAll(',', '.'));
      if (r == null || r < 0) {
        errors['rate'] = 'Enter an amount';
      } else if (_ratePeriod == null) {
        errors['ratePeriod'] = 'Choose per hour, day, week or year';
      }
    }
    return errors;
  }

  CandidateAvailability _build() {
    final rate = double.tryParse(_rate.text.trim().replaceAll(',', '.'));
    return CandidateAvailability(
      windows: _windows,
      preferredStates: _states,
      shift: _shift,
      minWeeks: int.tryParse(_minWeeks.text.trim()),
      maxWeeks: int.tryParse(_maxWeeks.text.trim()),
      minRate: rate,
      ratePeriod: rate == null ? null : _ratePeriod,
      specialties: _specialties,
      travelPreference: _travel,
      notes: _notes.text,
    );
  }

  Future<void> _save() async {
    if (_saving) return;
    final errors = _validate();
    setState(() => _errors = errors);
    if (errors.isNotEmpty) return;
    setState(() => _saving = true);
    try {
      final saved = await _api.saveAvailability(_build());
      if (!mounted) return;
      _controller.replace(saved);
      setState(() {
        _fill(saved);
        _saving = false;
      });
      showInfo(context, 'Saved. Your availability is up to date.');
      if (context.canPop()) context.pop(true);
    } catch (e) {
      if (!mounted) return;
      setState(() => _saving = false);
      showRetry(context, errorText(e), _save);
    }
  }

  Future<void> _confirm() async {
    if (_confirming) return;
    setState(() => _confirming = true);
    try {
      final confirmed = await _api.confirmAvailability();
      if (!mounted) return;
      _controller.replace(confirmed);
      showInfo(context, 'Thanks, your availability is confirmed.');
    } catch (e) {
      if (mounted) showRetry(context, errorText(e), _confirm);
    } finally {
      if (mounted) setState(() => _confirming = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final ready = _controller.status == LoadStatus.ready;
        return Scaffold(
          appBar: AppBar(title: const Text('Availability & preferences')),
          bottomNavigationBar: !ready
              ? null
              : DecoratedBox(
                  decoration: BoxDecoration(color: context.tokens.surface, border: Border(top: BorderSide(color: context.tokens.border))),
                  child: SafeArea(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.sm),
                      child: SizedBox(
                        width: double.infinity,
                        child: LoadingButton(key: const Key('availability-save'), label: 'Save', loading: _saving, onPressed: _save),
                      ),
                    ),
                  ),
                ),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 4),
            LoadStatus.error => ErrorState(message: _controller.error ?? 'We could not load your availability.', onRetry: _controller.load),
            LoadStatus.ready => _form(_controller.data!),
          },
        );
      },
    );
  }

  Widget _form(CandidateAvailability saved) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    Widget field(String label, Widget child) => Padding(
          padding: const EdgeInsets.only(bottom: AppSpacing.md),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text(label, style: text.labelLarge), const SizedBox(height: 6), child]),
        );
    return ListView(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        if (saved.exists) _ConfirmCard(availability: saved, busy: _confirming, enabled: !_dirty, onConfirm: _confirm),
        const SectionTitle('When can you work?'),
        for (final w in _windows)
          Card(
            key: Key('window-${wireDate(w.from)}'),
            child: ListTile(
              leading: Icon(Icons.date_range_rounded, color: t.accent),
              title: Text('${dateLabel(w.from)} to ${dateLabel(w.to)}'),
              trailing: IconButton(
                tooltip: 'Remove these dates',
                icon: const Icon(Icons.close_rounded),
                onPressed: () => _touch(() => _windows = _windows.where((x) => x != w).toList()),
              ),
            ),
          ),
        if (_windows.length < _maxWindows) ...[
          const SizedBox(height: AppSpacing.sm),
          OutlinedButton.icon(key: const Key('add-window'), onPressed: _addWindow, icon: const Icon(Icons.add_rounded), label: const Text('Add dates')),
        ],
        const SectionTitle('Where and what'),
        field(
          'Preferred states',
          _TokenField(
            keyPrefix: 'states',
            hint: 'e.g. TX, CA',
            values: _states,
            maxItems: 60,
            capitalization: TextCapitalization.characters,
            onChanged: (v) => _touch(() => _states = v),
          ),
        ),
        field(
          'Specialties',
          _TokenField(
            keyPrefix: 'specialties',
            hint: 'e.g. ICU, ER',
            values: _specialties,
            maxItems: 20,
            capitalization: TextCapitalization.words,
            onChanged: (v) => _touch(() => _specialties = v),
          ),
        ),
        field(
          'Shift',
          Wrap(spacing: 8, runSpacing: 4, children: [
            for (final s in ShiftPreference.values)
              ChoiceChip(
                key: Key('shift-${s.wire}'),
                label: Text(s.label),
                selected: _shift == s,
                onSelected: (on) => _touch(() => _shift = on ? s : null),
              ),
          ]),
        ),
        field(
          'Travel',
          Wrap(spacing: 8, runSpacing: 4, children: [
            for (final s in TravelPreference.values)
              ChoiceChip(
                key: Key('travel-${s.wire}'),
                label: Text(s.label),
                selected: _travel == s,
                onSelected: (on) => _touch(() => _travel = on ? s : null),
              ),
          ]),
        ),
        const SectionTitle('Length and pay'),
        field(
          'Assignment length (weeks)',
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: TextField(
                  key: const Key('weeks-min'),
                  controller: _minWeeks,
                  keyboardType: TextInputType.number,
                  decoration: InputDecoration(labelText: 'Shortest', errorText: _errors['minWeeks']),
                  onChanged: (_) => _touch(() {}),
                ),
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: TextField(
                  key: const Key('weeks-max'),
                  controller: _maxWeeks,
                  keyboardType: TextInputType.number,
                  decoration: InputDecoration(labelText: 'Longest', errorText: _errors['maxWeeks']),
                  onChanged: (_) => _touch(() {}),
                ),
              ),
            ],
          ),
        ),
        field(
          'Lowest pay you would take',
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: TextField(
                  key: const Key('rate'),
                  controller: _rate,
                  keyboardType: const TextInputType.numberWithOptions(decimal: true),
                  decoration: InputDecoration(labelText: 'Amount', prefixText: '\$ ', errorText: _errors['rate']),
                  onChanged: (_) => _touch(() {}),
                ),
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: DropdownButtonFormField<RatePeriod>(
                  key: const Key('rate-period'),
                  initialValue: _ratePeriod,
                  isExpanded: true,
                  decoration: InputDecoration(labelText: 'Per', errorText: _errors['ratePeriod']),
                  items: [for (final p in RatePeriod.values) DropdownMenuItem(value: p, child: Text(p.label))],
                  onChanged: (p) => _touch(() => _ratePeriod = p),
                ),
              ),
            ],
          ),
        ),
        field(
          'Anything else',
          TextField(
            key: const Key('notes'),
            controller: _notes,
            minLines: 3,
            maxLines: 6,
            maxLength: 1000,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(hintText: 'Dates that are flexible, a preferred facility, anything a recruiter should know'),
            onChanged: (_) => _touch(() {}),
          ),
        ),
      ],
    );
  }
}

/// "Last confirmed Oct 3 (12 days ago)" with the one-tap "Still accurate".
class _ConfirmCard extends StatelessWidget {
  const _ConfirmCard({required this.availability, required this.busy, required this.enabled, required this.onConfirm});

  final CandidateAvailability availability;
  final bool busy;
  final bool enabled;
  final VoidCallback onConfirm;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final at = availability.confirmedAt;
    final days = availability.daysSinceConfirmed;
    final when = at == null ? '' : 'Last confirmed ${dateLabel(at)}${days == null ? '' : (days == 0 ? ' (today)' : ' ($days ${days == 1 ? 'day' : 'days'} ago)')}';
    return NoticeCard(
      key: const Key('availability-confirm-card'),
      icon: availability.isStale ? Icons.update_rounded : Icons.event_available_outlined,
      tone: availability.isStale ? StatusTone.warning : StatusTone.brand,
      title: availability.isStale ? 'Is this still right?' : 'Up to date',
      message: when,
      child: Align(
        alignment: Alignment.centerLeft,
        child: Padding(
          padding: const EdgeInsets.only(top: AppSpacing.sm),
          child: OutlinedButton(
            key: const Key('availability-confirm'),
            onPressed: enabled && !busy ? onConfirm : null,
            child: Text(enabled ? 'Still accurate' : 'Save your changes first', style: text.labelLarge?.copyWith(color: enabled ? t.accent : null)),
          ),
        ),
      ),
    );
  }
}

/// A list of short words (states, specialties): type and press Add or the keyboard's done key; each
/// one is a chip that can be removed. Duplicates (ignoring case) and blanks are dropped.
class _TokenField extends StatefulWidget {
  const _TokenField({
    required this.keyPrefix,
    required this.hint,
    required this.values,
    required this.onChanged,
    required this.maxItems,
    required this.capitalization,
  });

  final String keyPrefix;
  final String hint;
  final List<String> values;
  final ValueChanged<List<String>> onChanged;
  final int maxItems;
  final TextCapitalization capitalization;

  @override
  State<_TokenField> createState() => _TokenFieldState();
}

class _TokenFieldState extends State<_TokenField> {
  final _controller = TextEditingController();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _add() {
    final next = [...widget.values];
    for (final part in _controller.text.split(',')) {
      final word = part.trim();
      if (word.isEmpty || next.length >= widget.maxItems) continue;
      if (next.any((v) => v.toLowerCase() == word.toLowerCase())) continue;
      next.add(word);
    }
    _controller.clear();
    widget.onChanged(next);
  }

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: TextField(
                key: Key('${widget.keyPrefix}-field'),
                controller: _controller,
                textCapitalization: widget.capitalization,
                textInputAction: TextInputAction.done,
                decoration: InputDecoration(hintText: widget.hint),
                onSubmitted: (_) => _add(),
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            OutlinedButton(key: Key('${widget.keyPrefix}-add'), onPressed: _add, child: const Text('Add')),
          ],
        ),
        if (widget.values.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.sm),
          Wrap(spacing: 8, runSpacing: 4, children: [
            for (final v in widget.values)
              InputChip(
                key: Key('${widget.keyPrefix}-chip-$v'),
                label: Text(v),
                onDeleted: () => widget.onChanged(widget.values.where((x) => x != v).toList()),
                deleteButtonTooltipMessage: 'Remove $v',
              ),
          ]),
        ],
      ],
    );
  }
}
