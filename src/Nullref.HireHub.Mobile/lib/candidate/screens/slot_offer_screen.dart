import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/state_views.dart';
import '../models/candidate_models.dart';
import '../services/action_controllers.dart';
import '../services/candidate_api.dart';
import '../services/device_actions.dart';
import '../widgets/candidate_widgets.dart';

/// The interview invitation: a native slot picker (days with times), a confirmation, then the
/// booked interview with "Add to calendar" and "Join" when there is a video link. A closed,
/// cancelled or expired invitation says so and offers to message the recruiter.
class CandidateSlotOfferScreen extends StatefulWidget {
  const CandidateSlotOfferScreen({super.key, required this.offerId});

  final String offerId;

  @override
  State<CandidateSlotOfferScreen> createState() => _CandidateSlotOfferScreenState();
}

class _CandidateSlotOfferScreenState extends State<CandidateSlotOfferScreen> {
  late final SlotOfferController _controller = SlotOfferController(api: context.read<CandidateApi>(), offerId: widget.offerId)..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _confirm(SlotOffer offer) async {
    final option = offer.options.where((o) => o.id == _controller.selectedOptionId).firstOrNull;
    if (option == null) return;
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Book this interview?'),
        content: Text('${dayTimeLabel(option.start)}\n${timeRangeLabel(option.start, option.end)}\n\n${offer.jobTitle} at ${offer.companyName}'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Cancel')),
          FilledButton(key: const Key('book-confirm'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Book it')),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    await _controller.book();
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final offer = _controller.data;
        final picking = offer != null && offer.isOpen && _controller.confirmation == null;
        return Scaffold(
          appBar: AppBar(title: const Text('Interview time')),
          bottomNavigationBar: picking ? _ConfirmBar(controller: _controller, offer: offer, onConfirm: () => _confirm(offer)) : null,
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 3),
            LoadStatus.error => _controller.errorStatus == 404
                ? const EmptyState(icon: Icons.event_busy_rounded, title: 'Invitation not found', message: 'This interview invitation is no longer available.')
                : ErrorState(message: _controller.error ?? 'We could not load this invitation.', onRetry: _controller.load),
            LoadStatus.ready => RefreshIndicator(
                onRefresh: _controller.load,
                child: ListView(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                  children: [
                    if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
                    if (_controller.actionError != null) ...[
                      NoticeCard(
                        key: const Key('slot-error'),
                        icon: Icons.error_outline_rounded,
                        tone: StatusTone.danger,
                        title: 'That did not work',
                        message: _controller.actionError!,
                      ),
                      const SizedBox(height: AppSpacing.md),
                    ],
                    if (_controller.confirmation != null)
                      _Booked(offer: offer!, start: _controller.confirmation!.start, end: _controller.confirmation!.end, location: _controller.confirmation!.location)
                    else if (offer!.status == SlotOfferStatus.fulfilled)
                      _Booked(offer: offer, start: offer.selected?.start, end: offer.selected?.end)
                    else if (offer.status == SlotOfferStatus.cancelled)
                      _Closed(offer: offer, title: 'This invitation was cancelled', message: 'The recruiter withdrew these times. Message them if you still want to interview.')
                    else if (offer.isExpired)
                      _Closed(offer: offer, title: 'This invitation has expired', message: 'The time to choose has passed. Message your recruiter to get new times.')
                    else
                      _Picker(controller: _controller, offer: offer),
                  ],
                ),
              ),
          },
        );
      },
    );
  }
}

class _Header extends StatelessWidget {
  const _Header({required this.offer, required this.subtitle});

  final SlotOffer offer;
  final String subtitle;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(header: true, child: Text(offer.jobTitle, style: text.headlineSmall)),
        Text(offer.companyName, style: text.bodyMedium?.copyWith(color: t.textMuted)),
        if (subtitle.isNotEmpty) ...[const SizedBox(height: AppSpacing.md), Text(subtitle, style: text.bodyMedium)],
      ],
    );
  }
}

class _Picker extends StatelessWidget {
  const _Picker({required this.controller, required this.offer});

  final SlotOfferController controller;
  final SlotOffer offer;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final days = <DateTime, List<SlotOption>>{};
    for (final o in [...offer.options]..sort((a, b) => a.start.compareTo(b.start))) {
      final d = o.start.toLocal();
      days.putIfAbsent(DateTime(d.year, d.month, d.day), () => []).add(o);
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _Header(offer: offer, subtitle: 'Pick the time that suits you best. Times are shown in your phone\'s time zone.'),
        const SizedBox(height: AppSpacing.sm),
        Text('Choose by ${dayTimeLabel(offer.expiresAt)}', style: text.bodySmall?.copyWith(color: t.warning, fontWeight: FontWeight.w600)),
        if (offer.options.isEmpty)
          const Padding(padding: EdgeInsets.only(top: AppSpacing.xl), child: EmptyState(icon: Icons.event_busy_rounded, title: 'No times left', message: 'Message your recruiter to get new times.')),
        for (final entry in days.entries) ...[
          SectionTitle(dayLabel(entry.key)),
          Wrap(
            spacing: AppSpacing.sm,
            runSpacing: AppSpacing.sm,
            children: [
              for (final o in entry.value)
                _SlotChip(
                  key: Key('slot-${o.id}'),
                  option: o,
                  selected: controller.selectedOptionId == o.id,
                  enabled: !controller.busy,
                  onTap: () => controller.select(o.id),
                ),
            ],
          ),
        ],
      ],
    );
  }
}

class _SlotChip extends StatelessWidget {
  const _SlotChip({super.key, required this.option, required this.selected, required this.enabled, required this.onTap});

  final SlotOption option;
  final bool selected;
  final bool enabled;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final label = timeRangeLabel(option.start, option.end);
    return Semantics(
      button: true,
      selected: selected,
      label: '${dayTimeLabel(option.start)}, $label',
      excludeSemantics: true,
      child: Material(
        color: selected ? t.primary : t.surface,
        borderRadius: AppRadius.mdAll,
        child: InkWell(
          borderRadius: AppRadius.mdAll,
          onTap: enabled ? onTap : null,
          child: Container(
            constraints: const BoxConstraints(minHeight: AppSpacing.touchTarget, minWidth: 136),
            padding: const EdgeInsets.symmetric(horizontal: AppSpacing.lg, vertical: AppSpacing.md),
            decoration: BoxDecoration(borderRadius: AppRadius.mdAll, border: Border.all(color: selected ? t.primary : t.borderStrong, width: selected ? 2 : 1)),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (selected) ...[Icon(Icons.check_circle_rounded, size: 18, color: t.onPrimary), const SizedBox(width: 6)],
                Flexible(child: Text(label, style: text.titleSmall?.copyWith(color: selected ? t.onPrimary : t.text))),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _ConfirmBar extends StatelessWidget {
  const _ConfirmBar({required this.controller, required this.offer, required this.onConfirm});

  final SlotOfferController controller;
  final SlotOffer offer;
  final VoidCallback onConfirm;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final selected = offer.options.where((o) => o.id == controller.selectedOptionId).firstOrNull;
    return DecoratedBox(
      decoration: BoxDecoration(color: t.surface, border: Border(top: BorderSide(color: t.border))),
      child: SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.sm),
          child: FilledButton(
            key: const Key('confirm-slot'),
            onPressed: selected == null || controller.busy ? null : onConfirm,
            child: controller.busy
                ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.5))
                : Text(selected == null ? 'Choose a time' : 'Confirm ${dayTimeLabel(selected.start)}'),
          ),
        ),
      ),
    );
  }
}

class _Booked extends StatelessWidget {
  const _Booked({required this.offer, this.start, this.end, this.location});

  final SlotOffer offer;
  final DateTime? start;
  final DateTime? end;
  final String? location;

  Future<void> _addToCalendar(BuildContext context) async {
    final s = start;
    final e = end;
    if (s == null || e == null) return;
    try {
      await context.read<CalendarExporter>().add(CalendarEvent(
            id: offer.id,
            title: 'Interview: ${offer.jobTitle} at ${offer.companyName}',
            start: s,
            end: e,
            location: location,
          ));
    } catch (_) {
      if (context.mounted) showInfo(context, 'Could not open your calendar. Try again.');
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final link = LinkLauncher.webLink(location);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          key: const Key('slot-booked'),
          width: double.infinity,
          padding: const EdgeInsets.all(AppSpacing.xl),
          decoration: BoxDecoration(color: t.successSoft, borderRadius: AppRadius.lgAll),
          child: Semantics(
            container: true,
            liveRegion: true,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(children: [
                  Icon(Icons.event_available_rounded, color: t.success),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(child: Text('Your interview is booked', style: text.titleMedium?.copyWith(color: t.success))),
                ]),
                if (start != null) ...[
                  const SizedBox(height: AppSpacing.md),
                  Text(dayLabel(start!), style: text.headlineSmall),
                  if (end != null) Text(timeRangeLabel(start!, end!), style: text.titleMedium),
                ],
                const SizedBox(height: AppSpacing.sm),
                Text('${offer.jobTitle} at ${offer.companyName}', style: text.bodyMedium?.copyWith(color: t.textMuted)),
                if (location != null && location!.isNotEmpty && link == null) ...[
                  const SizedBox(height: AppSpacing.sm),
                  Row(children: [Icon(Icons.place_outlined, size: 18, color: t.textMuted), const SizedBox(width: 6), Expanded(child: Text(location!, style: text.bodyMedium))]),
                ],
              ],
            ),
          ),
        ),
        const SizedBox(height: AppSpacing.lg),
        if (link != null) ...[
          FilledButton.icon(
            key: const Key('join-interview'),
            onPressed: () => context.read<LinkLauncher>().open(link.toString()),
            icon: const Icon(Icons.videocam_rounded),
            label: const Text('Join interview'),
          ),
          const SizedBox(height: AppSpacing.sm),
        ],
        if (start != null)
          OutlinedButton.icon(
            key: const Key('add-to-calendar'),
            onPressed: () => _addToCalendar(context),
            icon: const Icon(Icons.edit_calendar_rounded),
            label: const Text('Add to calendar'),
          ),
        const SizedBox(height: AppSpacing.sm),
        TextButton(
          key: const Key('view-application'),
          onPressed: () => context.pushReplacement(Routes.application(offer.ticketId)),
          child: const Text('View application'),
        ),
      ],
    );
  }
}

class _Closed extends StatelessWidget {
  const _Closed({required this.offer, required this.title, required this.message});

  final SlotOffer offer;
  final String title;
  final String message;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _Header(offer: offer, subtitle: ''),
        const SizedBox(height: AppSpacing.sm),
        NoticeCard(
          key: const Key('slot-closed'),
          icon: Icons.event_busy_rounded,
          tone: StatusTone.warning,
          title: title,
          message: message,
          child: FilledButton.icon(
            key: const Key('message-about-slot'),
            onPressed: () => context.pushReplacement(Routes.compose(ticketId: offer.ticketId, jobTitle: offer.jobTitle)),
            icon: const Icon(Icons.chat_bubble_outline_rounded),
            label: const Text('Message recruiter'),
          ),
        ),
      ],
    );
  }
}
