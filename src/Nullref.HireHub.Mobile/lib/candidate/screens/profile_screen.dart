import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/models/auth_models.dart';
import '../../core/session/session_models.dart';
import '../../core/session/session_service.dart';
import '../../core/util/load_status.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../../shared_screens/settings_section.dart';
import '../models/candidate_models.dart';
import '../services/action_controllers.dart';
import '../services/agency_unread.dart';
import '../services/candidate_api.dart';
import '../widgets/agency_switcher.dart';
import '../widgets/candidate_widgets.dart';

/// Candidate "Profile" tab: name, phone (editable), email (the sign-in identity, read-only), the
/// agency, notification preferences, signed-in devices, "Request data deletion", appearance,
/// switch side and sign out.
class CandidateProfileScreen extends StatefulWidget {
  const CandidateProfileScreen({super.key, required this.appVersion});

  final String appVersion;

  @override
  State<CandidateProfileScreen> createState() => _CandidateProfileScreenState();
}

class _CandidateProfileScreenState extends State<CandidateProfileScreen> {
  late final ProfileController _controller = ProfileController(api: context.read<CandidateApi>())..load();
  DataDeletionRequest? _deletion;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _editPhone(CandidateProfile profile) async {
    final saved = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (ctx) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(ctx).bottom),
        child: SafeArea(child: SingleChildScrollView(child: _PhoneSheet(initial: profile.phone ?? '', controller: _controller))),
      ),
    );
    if (saved == true && mounted) showInfo(context, 'Phone number updated');
  }

  Future<void> _requestDeletion() async {
    final reason = await showDialog<String>(context: context, builder: (ctx) => const _DeletionDialog());
    if (reason == null || !mounted) return;
    try {
      final request = await _controller.requestDeletion(reason: reason.isEmpty ? null : reason);
      if (!mounted) return;
      setState(() => _deletion = request);
      showInfo(context, 'Request sent. Your agency will review it.');
    } catch (e) {
      if (mounted) showRetry(context, errorText(e), _requestDeletion);
    }
  }

  /// The agencies this phone is signed in to: tap one to switch, the menu signs out of just that
  /// one, and "Add another agency" runs the agency sign-in without signing anything out.
  List<Widget> _agencyRows(BuildContext context) {
    final session = context.watch<SessionService>();
    final unread = context.watch<AgencyUnreadController>();
    final active = session.candidate?.tenantSlug;
    final many = session.candidateSessions.length > 1;
    return [
      // With one agency the profile card above already says it; the list appears from the second.
      if (many)
        for (final a in session.candidateSessions)
          AgencyTile(
            agency: a,
            active: a.tenantSlug == active,
            unread: unread.unreadFor(a.tenantSlug),
            onTap: a.tenantSlug == active ? null : () => session.switchCandidateAgency(a.tenantSlug),
            trailing: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (a.tenantSlug == active)
                  Icon(Icons.check_circle_rounded, color: context.tokens.success, semanticLabel: 'Active agency')
                else if (unread.unreadFor(a.tenantSlug) > 0)
                  Badge(key: Key('agency-unread-${a.tenantSlug}'), label: Text('${unread.unreadFor(a.tenantSlug)}')),
                PopupMenuButton<String>(
                  key: Key('agency-menu-${a.tenantSlug}'),
                  tooltip: 'Options for ${a.tenantName}',
                  onSelected: (_) => _signOutAgency(a),
                  itemBuilder: (_) => [PopupMenuItem(key: Key('agency-sign-out-${a.tenantSlug}'), value: 'sign-out', child: Text('Sign out of ${a.tenantName}'))],
                ),
              ],
            ),
          ),
      ListTile(
        key: const Key('add-agency-profile'),
        leading: const Icon(Icons.add_circle_outline_rounded),
        title: const Text('Add another agency'),
        subtitle: Text(many ? 'You stay signed in to the others.' : 'Work with more than one agency? Sign in to another without signing out of this one.'),
        onTap: () => context.push(Routes.candidateAgencyAdd),
      ),
    ];
  }

  Future<void> _signOutAgency(CandidateSession agency) async {
    final session = context.read<SessionService>();
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text('Sign out of ${agency.tenantName}?'),
        content: const Text('You stay signed in to your other agencies. You will need a new email link or code to come back.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Cancel')),
          TextButton(key: const Key('sign-out-confirm'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Sign out')),
        ],
      ),
    );
    if (ok == true) await session.signOutCandidate(agency.tenantSlug);
  }

  @override
  Widget build(BuildContext context) {
    final deletion = _deletion;
    return Scaffold(
      appBar: const HireHubAppBar(title: 'Profile'),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) => RefreshIndicator(
          onRefresh: _controller.load,
          child: SettingsSection(
            side: AppSide.candidate,
            appVersion: widget.appVersion,
            workRows: [
              if (context.select<VersionGate, bool>((g) => g.featureEnabled('Availability')))
                ListTile(
                  key: const Key('open-availability'),
                  leading: const Icon(Icons.event_available_outlined),
                  title: const Text('Availability & preferences'),
                  subtitle: const Text('When, where and how you want to work.'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => context.push(Routes.availability),
                ),
              if (context.select<VersionGate, bool>((g) => g.featureEnabled('BadgeScan')))
                ListTile(
                  key: const Key('open-my-qr'),
                  leading: const Icon(Icons.qr_code_2_rounded),
                  title: const Text('My QR'),
                  subtitle: const Text('Show a recruiter at an event to share your details.'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => context.push(Routes.myQr),
                ),
              if (context.select<VersionGate, bool>((g) => g.featureEnabled('Referrals')))
                ListTile(
                  key: const Key('open-referrals'),
                  leading: const Icon(Icons.group_add_outlined),
                  title: const Text('Refer a colleague'),
                  subtitle: const Text('Share a job and see how your referrals go.'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => context.push(Routes.referrals),
                ),
            ],
            header: _ProfileCard(controller: _controller, onEditPhone: _editPhone),
            agencyRows: _agencyRows(context),
            securityRows: [
              ListTile(
                key: const Key('open-devices'),
                leading: const Icon(Icons.devices_rounded),
                title: const Text('Signed-in devices'),
                subtitle: const Text('See where you are signed in and sign other phones out.'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => context.push(Routes.candidateDevices),
              ),
            ],
            privacyRows: [
              ListTile(
                key: const Key('request-deletion'),
                leading: const Icon(Icons.delete_outline_rounded),
                title: const Text('Request data deletion'),
                subtitle: Text(deletion == null
                    ? 'Ask your agency to delete what it holds about you.'
                    : (deletion.status == DeletionStatus.pending ? 'Requested ${dateLabel(deletion.requestedAt)}. Waiting for your agency.' : 'Request ${deletion.status.name}.')),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: deletion?.status == DeletionStatus.pending ? null : _requestDeletion,
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _ProfileCard extends StatelessWidget {
  const _ProfileCard({required this.controller, required this.onEditPhone});

  final ProfileController controller;
  final void Function(CandidateProfile profile) onEditPhone;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final session = context.watch<SessionService>().candidate;
    final p = controller.data;
    final name = p?.fullName.isNotEmpty == true ? p!.fullName : (session?.email ?? 'Candidate');
    final agency = p?.companyName ?? session?.tenantName ?? '';
    Widget row(IconData icon, String label, Widget value, {Widget? trailing}) => Padding(
          padding: const EdgeInsets.symmetric(vertical: 6),
          child: Row(
            children: [
              Icon(icon, size: 20, color: t.textMuted),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [Text(label, style: text.labelSmall?.copyWith(color: t.textFaint)), value],
                ),
              ),
              ?trailing,
            ],
          ),
        );
    return Card(
      key: const Key('profile-card'),
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Avatar(name: name, size: 52),
                const SizedBox(width: 14),
                Expanded(
                  child: p == null && controller.status == LoadStatus.loading
                      ? Container(height: 18, decoration: BoxDecoration(color: t.bgElevated, borderRadius: BorderRadius.circular(6)))
                      : Text(name, style: text.titleLarge, maxLines: 2, overflow: TextOverflow.ellipsis),
                ),
              ],
            ),
            if (controller.status == LoadStatus.error) ...[
              const SizedBox(height: AppSpacing.md),
              NoticeCard(
                icon: Icons.cloud_off_rounded,
                tone: StatusTone.warning,
                title: 'Could not load your details',
                message: controller.error ?? 'Try again.',
                child: OutlinedButton(key: const Key('profile-retry'), onPressed: controller.load, child: const Text('Try again')),
              ),
            ],
            const SizedBox(height: AppSpacing.md),
            Divider(color: t.border, height: 1),
            const SizedBox(height: AppSpacing.sm),
            row(
              Icons.mail_outline_rounded,
              'Email',
              Text(p?.email ?? session?.email ?? '', style: text.bodyLarge),
              trailing: const StatusChip(label: 'Sign-in', icon: Icons.lock_outline_rounded),
            ),
            row(
              Icons.phone_outlined,
              'Phone',
              Text(p == null ? '' : ((p.phone ?? '').isEmpty ? 'Not set' : p.phone!), key: const Key('profile-phone'), style: text.bodyLarge),
              trailing: p == null
                  ? null
                  : TextButton(
                      key: const Key('edit-phone'),
                      onPressed: () => onEditPhone(p),
                      child: Semantics(label: 'Edit phone number', excludeSemantics: true, child: const Text('Edit')),
                    ),
            ),
            row(
              Icons.business_rounded,
              'Agency',
              Text(agency, style: text.bodyLarge),
              trailing: Avatar(name: agency.isEmpty ? 'HireHub' : agency, imageUrl: p?.companyLogoUrl, size: 32),
            ),
          ],
        ),
      ),
    );
  }
}

/// Edits the phone number. 7 to 15 digits, with `+ ( ) - . space` allowed (the server's rule); the
/// server's reason is shown when it still refuses.
class _PhoneSheet extends StatefulWidget {
  const _PhoneSheet({required this.initial, required this.controller});

  final String initial;
  final ProfileController controller;

  @override
  State<_PhoneSheet> createState() => _PhoneSheetState();
}

class _PhoneSheetState extends State<_PhoneSheet> {
  late final TextEditingController _phone = TextEditingController(text: widget.initial);
  bool _saving = false;
  String? _error;

  /// The local check; null when fine.
  static String? validate(String value) {
    final v = value.trim();
    if (v.isEmpty) return 'Enter your phone number.';
    if (RegExp(r'[^0-9+()\-. ]').hasMatch(v)) return 'Use digits, spaces and + ( ) - . only.';
    final digits = v.replaceAll(RegExp(r'[^0-9]'), '').length;
    if (digits < 7 || digits > 15) return 'A phone number has 7 to 15 digits.';
    return null;
  }

  @override
  void dispose() {
    _phone.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    final problem = validate(_phone.text);
    if (problem != null) {
      setState(() => _error = problem);
      return;
    }
    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      await widget.controller.savePhone(_phone.text);
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) {
        setState(() {
          _saving = false;
          _error = errorText(e);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    final t = context.tokens;
    return Padding(
      padding: const EdgeInsets.fromLTRB(AppSpacing.xl, 0, AppSpacing.xl, AppSpacing.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        mainAxisSize: MainAxisSize.min,
        children: [
          Text('Phone number', style: text.headlineSmall),
          const SizedBox(height: AppSpacing.sm),
          Text('Your recruiters use this to reach you.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
          const SizedBox(height: AppSpacing.lg),
          TextField(
            key: const Key('phone-field'),
            controller: _phone,
            autofocus: true,
            keyboardType: TextInputType.phone,
            autofillHints: const [AutofillHints.telephoneNumber],
            decoration: InputDecoration(labelText: 'Phone', errorText: _error),
            onSubmitted: (_) => _save(),
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('phone-save'),
            onPressed: _saving ? null : _save,
            child: _saving ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.5)) : const Text('Save'),
          ),
          const SizedBox(height: AppSpacing.xs),
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text('Cancel')),
        ],
      ),
    );
  }
}

/// Confirms a data-deletion request, with an optional reason. Pops the trimmed reason (possibly
/// empty) when confirmed and null when cancelled.
class _DeletionDialog extends StatefulWidget {
  const _DeletionDialog();

  @override
  State<_DeletionDialog> createState() => _DeletionDialogState();
}

class _DeletionDialogState extends State<_DeletionDialog> {
  final _reason = TextEditingController();

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Request data deletion?'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Text('We will ask your agency to delete the information it holds about you. They review each request, and you will hear from them. Active applications may end.'),
            const SizedBox(height: AppSpacing.md),
            TextField(key: const Key('deletion-reason'), controller: _reason, maxLength: 500, decoration: const InputDecoration(labelText: 'Reason (optional)')),
          ],
        ),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context), child: const Text('Cancel')),
        TextButton(key: const Key('deletion-confirm'), onPressed: () => Navigator.pop(context, _reason.text.trim()), child: const Text('Send request')),
      ],
    );
  }
}
