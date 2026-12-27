import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../app/routing/routes.dart';
import '../../core/models/auth_models.dart';
import '../../core/widgets/app_bar.dart';
import '../../shared_screens/settings_section.dart';

/// Recruiter "More" tab: profile, notifications, biometric lock, theme, signed-in devices, switch
/// side, sign out and about/version.
class RecruiterMoreScreen extends StatelessWidget {
  const RecruiterMoreScreen({super.key, required this.appVersion});

  final String appVersion;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: const HireHubAppBar(title: 'More'),
      body: SettingsSection(
        side: AppSide.staff,
        appVersion: appVersion,
        workRows: [
          ListTile(
            key: const Key('open-approvals'),
            leading: const Icon(Icons.verified_outlined),
            title: const Text('Approvals'),
            subtitle: const Text('Offers, openings and kickoffs waiting for you.'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => context.push(Routes.approvals),
          ),
          ListTile(
            key: const Key('open-interviews'),
            leading: const Icon(Icons.event_rounded),
            title: const Text('Interviews'),
            subtitle: const Text('This week, with join links and scorecards.'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => context.push(Routes.interviews),
          ),
        ],
        securityRows: [
          ListTile(
            key: const Key('open-devices'),
            leading: const Icon(Icons.devices_rounded),
            title: const Text('Signed-in devices'),
            subtitle: const Text('See where you are signed in and sign other phones out.'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => context.push(Routes.devices),
          ),
        ],
      ),
    );
  }
}
