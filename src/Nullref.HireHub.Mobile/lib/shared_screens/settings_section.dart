import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../app/theme/theme_controller.dart';
import '../core/models/auth_models.dart';
import '../core/session/session_service.dart';
import '../core/widgets/state_views.dart';

/// The account, appearance, security and about rows shared by the recruiter "More" tab and the
/// candidate "Profile" tab.
class SettingsSection extends StatelessWidget {
  const SettingsSection({
    super.key,
    required this.side,
    required this.appVersion,
    this.securityRows = const [],
    this.workRows = const [],
    this.privacyRows = const [],
    this.agencyRows = const [],
    this.header,
  });

  final AppSide side;
  final String appVersion;

  /// Side-specific rows added to the Security group (the recruiter's signed-in devices).
  final List<Widget> securityRows;

  /// Rows of a "Privacy" group below Security (the candidate's data deletion request).
  final List<Widget> privacyRows;

  /// Rows of an "Agencies" group at the top (the candidate's signed-in agencies and "Add another").
  final List<Widget> agencyRows;

  /// Replaces the default name card at the top (the candidate's profile card with the phone).
  final Widget? header;

  /// Side-specific rows of a "Work" group above Appearance (the recruiter's approvals and interviews).
  final List<Widget> workRows;

  /// [all] signs a candidate out of every agency; otherwise just the active one (staff: the one session).
  Future<void> _confirmSignOut(BuildContext context, {bool all = false}) async {
    final session = context.read<SessionService>();
    final several = side == AppSide.candidate && session.candidateSessions.length > 1;
    final agency = session.candidate?.tenantName ?? 'this agency';
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(all ? 'Sign out of all agencies?' : (several ? 'Sign out of $agency?' : 'Sign out?')),
        content: Text(side == AppSide.staff
            ? 'You will need your email and password to come back.'
            : all
                ? 'You will need a new email link or code for each agency to come back.'
                : several
                    ? 'You stay signed in to your other agencies. You will need a new email link or code to come back to $agency.'
                    : 'You will need a new email link or code to come back.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Cancel')),
          TextButton(key: const Key('sign-out-confirm'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Sign out')),
        ],
      ),
    );
    if (ok != true) return;
    if (side == AppSide.staff) {
      await session.signOut(side);
    } else if (all) {
      await session.signOutAllCandidates();
    } else {
      final slug = session.candidate?.tenantSlug;
      if (slug != null) await session.signOutCandidate(slug);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final session = context.watch<SessionService>();
    final theme = context.watch<ThemeController>();
    final isStaff = side == AppSide.staff;
    final String name;
    final String subtitle;
    if (isStaff) {
      final p = session.staff?.profile;
      name = p?.fullName.isNotEmpty == true ? p!.fullName : 'Recruiter';
      subtitle = p == null ? '' : '${p.tenantName}  ·  ${p.email}';
    } else {
      name = session.candidate?.email ?? 'Candidate';
      subtitle = session.candidate?.tenantName ?? '';
    }
    final signOutLabel = !isStaff && session.candidateSessions.length > 1 ? 'Sign out of ${session.candidate?.tenantName ?? 'this agency'}' : 'Sign out';
    final otherSide = isStaff ? AppSide.candidate : AppSide.staff;
    final otherLabel = isStaff ? 'candidate' : 'recruiter';

    Widget group(String title, List<Widget> children) => Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(4, 20, 4, 8),
              child: Text(title.toUpperCase(), style: text.labelSmall?.copyWith(color: t.textFaint, letterSpacing: 1.2)),
            ),
            Card(
              clipBehavior: Clip.antiAlias,
              child: Column(children: [
                for (var i = 0; i < children.length; i++) ...[
                  if (i > 0) const Divider(height: 1, indent: 16),
                  children[i],
                ],
              ]),
            ),
          ],
        );

    return ListView(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, 8, AppSpacing.gutter, 32),
      children: [
        header ??
            Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Row(
              children: [
                Avatar(name: name, size: 52),
                const SizedBox(width: 14),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(name, style: text.titleMedium, overflow: TextOverflow.ellipsis),
                      if (subtitle.isNotEmpty)
                        Text(subtitle, style: text.bodySmall?.copyWith(color: t.textMuted), overflow: TextOverflow.ellipsis),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
        if (agencyRows.isNotEmpty) group('Agencies', agencyRows),
        if (workRows.isNotEmpty) group('Work', workRows),
        group('Appearance', [
          Padding(
            padding: const EdgeInsets.all(14),
            child: SizedBox(
              width: double.infinity,
              child: SegmentedButton<ThemeMode>(
                key: const Key('theme-mode'),
                showSelectedIcon: false,
                segments: const [
                  ButtonSegment(value: ThemeMode.system, label: Text('System'), icon: Icon(Icons.brightness_auto_rounded)),
                  ButtonSegment(value: ThemeMode.light, label: Text('Light'), icon: Icon(Icons.light_mode_rounded)),
                  ButtonSegment(value: ThemeMode.dark, label: Text('Dark'), icon: Icon(Icons.dark_mode_rounded)),
                ],
                selected: {theme.mode},
                onSelectionChanged: (s) => theme.setMode(s.first),
              ),
            ),
          ),
        ]),
        group('Notifications', [
          ListTile(
            leading: const Icon(Icons.notifications_none_rounded),
            title: const Text('Inbox'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => context.push(Routes.notifications),
          ),
          ListTile(
            key: const Key('open-notification-preferences'),
            leading: const Icon(Icons.tune_rounded),
            title: const Text('Notification preferences'),
            subtitle: const Text('Choose what reaches you, and quiet hours.'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => context.push(Routes.notificationPreferences),
          ),
        ]),
        if (isStaff || securityRows.isNotEmpty)
          group('Security', [
            ...securityRows,
            if (isStaff)
              FutureBuilder<bool>(
              future: session.biometricsAvailable(),
              builder: (context, snap) => SwitchListTile(
                secondary: const Icon(Icons.fingerprint_rounded),
                title: const Text('Lock with biometrics'),
                subtitle: Text(
                  snap.data == false
                      ? 'Not available on this device.'
                      : 'Ask for Face ID or fingerprint on launch and after 5 minutes away.',
                ),
                value: session.biometricEnabled && snap.data != false,
                onChanged: snap.data == true ? (v) => session.setBiometricEnabled(v) : null,
              ),
            ),
          ]),
        if (privacyRows.isNotEmpty) group('Privacy', privacyRows),
        group('Account', [
          if (session.hasSession(otherSide))
            ListTile(
              key: const Key('switch-side'),
              leading: const Icon(Icons.swap_horiz_rounded),
              title: Text('Switch to $otherLabel'),
              onTap: () => session.switchSide(otherSide),
            )
          else
            ListTile(
              key: const Key('add-side'),
              leading: const Icon(Icons.person_add_alt_1_rounded),
              title: Text('Sign in as a $otherLabel'),
              onTap: () => context.go(otherSide == AppSide.staff ? Routes.staffSignIn : Routes.candidateAgency),
            ),
          ListTile(
            key: const Key('sign-out'),
            leading: Icon(Icons.logout_rounded, color: t.danger),
            title: Text(signOutLabel, style: TextStyle(color: t.danger)),
            onTap: () => _confirmSignOut(context),
          ),
          if (!isStaff && session.candidateSessions.length > 1)
            ListTile(
              key: const Key('sign-out-all'),
              leading: Icon(Icons.logout_rounded, color: t.danger),
              title: Text('Sign out of all agencies', style: TextStyle(color: t.danger)),
              onTap: () => _confirmSignOut(context, all: true),
            ),
        ]),
        group('About', [
          ListTile(
            leading: const Icon(Icons.info_outline_rounded),
            title: const Text('HireHub'),
            subtitle: Text('Version $appVersion'),
          ),
          ListTile(
            leading: const Icon(Icons.mail_outline_rounded),
            title: const Text('Contact support'),
            onTap: () => launchUrl(Uri.parse('mailto:support@hirehub.cc')),
          ),
        ]),
      ],
    );
  }
}
