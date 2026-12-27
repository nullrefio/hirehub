import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app/config.dart';
import '../core/widgets/brand_backdrop.dart';
import '../core/widgets/state_views.dart';

/// Blocks the app when the installed version is below `minSupportedVersion` of
/// `GET meta/app-config`.
class UpdateRequiredScreen extends StatelessWidget {
  const UpdateRequiredScreen({super.key, this.supportEmail});

  final String? supportEmail;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: BrandBackdrop(
        child: SafeArea(
          child: EmptyState(
            icon: Icons.system_update_rounded,
            title: 'Please update HireHub',
            message: 'This version is no longer supported. Update the app to keep using it.',
            actionLabel: 'Update',
            onAction: () => launchUrl(Uri.parse(AppConfigDefaults.updateUrl), mode: LaunchMode.externalApplication),
            eyebrow: supportEmail == null ? null : 'Need help? $supportEmail',
          ),
        ),
      ),
    );
  }
}
