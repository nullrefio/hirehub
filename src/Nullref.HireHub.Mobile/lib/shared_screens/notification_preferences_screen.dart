import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../app/theme/app_tokens.dart';
import '../core/models/notification_models.dart';
import '../core/services/notification_api.dart';
import '../core/widgets/state_views.dart';

/// What each notification type is called and why it is sent.
class NotificationTypeCopy {
  const NotificationTypeCopy(this.title, this.description);

  final String title;
  final String description;
}

NotificationTypeCopy notificationTypeCopy(NotificationType type) => switch (type) {
      NotificationType.newApplicant => const NotificationTypeCopy('New applicants', 'Someone applies to a job you own.'),
      NotificationType.candidateMessage => const NotificationTypeCopy('Candidate messages', 'A candidate writes in a conversation you are in.'),
      NotificationType.approvalNeeded => const NotificationTypeCopy('Approvals', 'An offer is waiting for your approval.'),
      NotificationType.scorecardDue => const NotificationTypeCopy('Scorecards due', 'You owe feedback after an interview.'),
      NotificationType.stageStalled => const NotificationTypeCopy('Stalled candidates', 'A daily digest of candidates past their stage target.'),
      NotificationType.interviewSoon => const NotificationTypeCopy('Interviews starting soon', '30 minutes before an interview you are on.'),
      NotificationType.candidateActionDone => const NotificationTypeCopy('Candidate actions', 'A candidate picks a slot or answers an offer.'),
      NotificationType.statusChanged => const NotificationTypeCopy('Application updates', 'Your application moves to a new status.'),
      NotificationType.interviewInvite => const NotificationTypeCopy('Interview invitations', 'You are invited to pick an interview time.'),
      NotificationType.interviewReminder => const NotificationTypeCopy('Interview reminders', 'A day and an hour before your interview.'),
      NotificationType.offerReceived => const NotificationTypeCopy('Offers', 'You receive an offer.'),
      NotificationType.newMessage => const NotificationTypeCopy('Messages', 'The agency writes to you.'),
      NotificationType.documentReviewed => const NotificationTypeCopy('Document reviews', 'A document you uploaded was reviewed.'),
      NotificationType.documentExpiring => const NotificationTypeCopy('Expiring documents', 'A credential is about to expire.'),
      NotificationType.jobMatches => const NotificationTypeCopy('Job matches', 'New jobs that fit you.'),
      NotificationType.credentialsExpiring => const NotificationTypeCopy('Expiring candidate documents', 'A digest of candidate licences and certifications about to expire.'),
      NotificationType.availabilityCheck => const NotificationTypeCopy('Availability check', 'A reminder to confirm your availability is still right.'),
      NotificationType.referralUpdate => const NotificationTypeCopy('Referrals', 'Someone you referred applies or is hired.'),
      NotificationType.unknown => const NotificationTypeCopy('Other', ''),
    };

/// Per-type push and email switches plus one quiet-hours window (applied to every type), for either
/// side. Each change saves at once; a failed save puts the switch back and offers Retry.
class NotificationPreferencesScreen extends StatefulWidget {
  const NotificationPreferencesScreen({super.key});

  @override
  State<NotificationPreferencesScreen> createState() => _NotificationPreferencesScreenState();
}

class _NotificationPreferencesScreenState extends State<NotificationPreferencesScreen> {
  late final NotificationApi _api = context.read<NotificationApi>();
  List<NotificationPreference>? _prefs;
  bool _failed = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _failed = false);
    try {
      final prefs = await _api.preferences();
      if (mounted) setState(() => _prefs = prefs);
    } catch (_) {
      if (mounted) setState(() => _failed = true);
    }
  }

  /// Applies [change] to the list, saves it, and rolls back when the save fails.
  Future<void> _save(List<NotificationPreference> next) async {
    final before = _prefs!;
    setState(() => _prefs = next);
    try {
      final saved = await _api.updatePreferences(next);
      if (mounted && saved.isNotEmpty) setState(() => _prefs = saved);
    } catch (_) {
      if (!mounted) return;
      setState(() => _prefs = before);
      ScaffoldMessenger.maybeOf(context)
        ?..clearSnackBars()
        ..showSnackBar(SnackBar(content: const Text('Could not save. Your settings are unchanged.'), action: SnackBarAction(label: 'Retry', onPressed: () => _save(next))));
    }
  }

  void _toggle(NotificationPreference p, {bool? push, bool? email}) {
    _save([
      for (final x in _prefs!)
        x.type == p.type
            ? NotificationPreference(
                type: x.type,
                pushEnabled: push ?? x.pushEnabled,
                emailEnabled: email ?? x.emailEnabled,
                quietHoursStart: x.quietHoursStart,
                quietHoursEnd: x.quietHoursEnd,
              )
            : x,
    ]);
  }

  void _setQuietHours(String? start, String? end) {
    _save([
      for (final x in _prefs!)
        NotificationPreference(type: x.type, pushEnabled: x.pushEnabled, emailEnabled: x.emailEnabled, quietHoursStart: start, quietHoursEnd: end),
    ]);
  }

  static TimeOfDay? _parse(String? value) {
    if (value == null) return null;
    final parts = value.split(':');
    if (parts.length < 2) return null;
    return TimeOfDay(hour: int.tryParse(parts[0]) ?? 0, minute: int.tryParse(parts[1]) ?? 0);
  }

  static String _wire(TimeOfDay t) => '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}:00';

  Future<void> _pickQuiet({required bool start}) async {
    final prefs = _prefs!;
    final currentStart = prefs.map((p) => p.quietHoursStart).firstWhere((v) => v != null, orElse: () => null);
    final currentEnd = prefs.map((p) => p.quietHoursEnd).firstWhere((v) => v != null, orElse: () => null);
    final picked = await showTimePicker(
      context: context,
      initialTime: _parse(start ? currentStart : currentEnd) ?? TimeOfDay(hour: start ? 21 : 7, minute: 0),
      helpText: start ? 'Quiet hours start' : 'Quiet hours end',
    );
    if (picked == null || !mounted) return;
    final startValue = start ? _wire(picked) : (currentStart ?? '21:00:00');
    final endValue = start ? (currentEnd ?? '07:00:00') : _wire(picked);
    _setQuietHours(startValue, endValue);
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final prefs = _prefs;
    return Scaffold(
      appBar: AppBar(title: const Text('Notification preferences')),
      body: _failed
          ? ErrorState(message: 'We could not load your preferences.', onRetry: _load)
          : prefs == null
              ? const SkeletonList(count: 6)
              : ListView(
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
                  children: [
                    _QuietHoursCard(
                      start: _parse(prefs.map((p) => p.quietHoursStart).firstWhere((v) => v != null, orElse: () => null)),
                      end: _parse(prefs.map((p) => p.quietHoursEnd).firstWhere((v) => v != null, orElse: () => null)),
                      onPickStart: () => _pickQuiet(start: true),
                      onPickEnd: () => _pickQuiet(start: false),
                      onClear: () => _setQuietHours(null, null),
                    ),
                    const SizedBox(height: AppSpacing.lg),
                    for (final p in prefs) ...[
                      Card(
                        child: Padding(
                          padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Padding(
                                padding: const EdgeInsets.fromLTRB(AppSpacing.lg, AppSpacing.sm, AppSpacing.lg, 0),
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(notificationTypeCopy(p.type).title, style: text.titleSmall),
                                    Text(notificationTypeCopy(p.type).description, style: text.bodySmall?.copyWith(color: t.textMuted)),
                                  ],
                                ),
                              ),
                              SwitchListTile(
                                key: Key('push-${p.type.wire}'),
                                dense: true,
                                title: const Text('Push'),
                                value: p.pushEnabled,
                                onChanged: (v) => _toggle(p, push: v),
                              ),
                              SwitchListTile(
                                key: Key('email-${p.type.wire}'),
                                dense: true,
                                title: const Text('Email'),
                                value: p.emailEnabled,
                                onChanged: (v) => _toggle(p, email: v),
                              ),
                            ],
                          ),
                        ),
                      ),
                      const SizedBox(height: AppSpacing.sm),
                    ],
                  ],
                ),
    );
  }
}

class _QuietHoursCard extends StatelessWidget {
  const _QuietHoursCard({required this.start, required this.end, required this.onPickStart, required this.onPickEnd, required this.onClear});

  final TimeOfDay? start;
  final TimeOfDay? end;
  final VoidCallback onPickStart;
  final VoidCallback onPickEnd;
  final VoidCallback onClear;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final on = start != null && end != null;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(children: [
              Icon(Icons.bedtime_outlined, color: t.accent),
              const SizedBox(width: AppSpacing.sm),
              Expanded(child: Text('Quiet hours', style: text.titleMedium)),
              if (on) TextButton(onPressed: onClear, child: const Text('Turn off')),
            ]),
            Text('No push notifications in this window, in the time zone of your phone. They still arrive in the inbox.', style: text.bodySmall?.copyWith(color: t.textMuted)),
            const SizedBox(height: AppSpacing.md),
            Row(
              children: [
                Expanded(child: OutlinedButton(key: const Key('quiet-start'), onPressed: onPickStart, child: Text(start == null ? 'From' : 'From ${start!.format(context)}'))),
                const SizedBox(width: AppSpacing.md),
                Expanded(child: OutlinedButton(key: const Key('quiet-end'), onPressed: onPickEnd, child: Text(end == null ? 'Until' : 'Until ${end!.format(context)}'))),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
