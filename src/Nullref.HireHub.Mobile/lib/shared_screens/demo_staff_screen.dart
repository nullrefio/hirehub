import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../app/theme/app_tokens.dart';
import '../core/api/api_exception.dart';
import '../core/demo/demo_catalog.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/error_banner.dart';
import 'demo_widgets.dart';

/// Demo login, recruiter side: the seeded demo people by agency, one tap signs in (the credentials
/// live in [DemoCatalog] and are never shown). Replaces `StaffSignInScreen` while
/// `AppConfigDefaults.demoLogin` is on. On success the router guard moves to the recruiter shell.
class DemoStaffScreen extends StatefulWidget {
  const DemoStaffScreen({super.key});

  @override
  State<DemoStaffScreen> createState() => _DemoStaffScreenState();
}

class _DemoStaffScreenState extends State<DemoStaffScreen> {
  String? _busyKey;
  String? _error;

  Future<void> _signIn(DemoAgency agency, DemoStaffUser user) async {
    if (_busyKey != null) return;
    setState(() {
      _busyKey = user.handle;
      _error = null;
    });
    final session = context.read<SessionService>();
    try {
      // No "Lock HireHub?" prompt or biometric gate in the demo: set before signing in so the
      // recruiter shell never offers it.
      await session.markBiometricAsked();
      await session.setBiometricEnabled(false);
      await session.signInStaff(email: agency.emailOf(user), password: DemoCatalog.password);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e.isNetwork
            ? e.message
            : (e.status == 401 || e.status == 404)
                ? 'Demo data not seeded on this server. Ask whoever runs the demo to seed it, or try another server.'
                : 'Could not sign in right now. Please try again.';
      });
    } finally {
      if (mounted) setState(() => _busyKey = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return AuthScaffold(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const SizedBox(height: 12),
          Text('Choose a demo recruiter', style: text.headlineMedium),
          const SizedBox(height: 8),
          Text('Tap a person to sign in as them. No email or password needed.', style: text.bodyLarge?.copyWith(color: t.textMuted)),
          if (_error != null) ...[
            const SizedBox(height: 16),
            ErrorBanner(message: _error!),
          ],
          for (final agency in DemoCatalog.agencies) ...[
            DemoGroupHeader(agency.name),
            for (final user in agency.usersByRole) ...[
              DemoTile(
                key: Key('demo-user-${user.handle}'),
                name: user.fullName,
                subtitle: user.role.label,
                detail: user.title,
                busy: _busyKey == user.handle,
                onTap: _busyKey == null ? () => _signIn(agency, user) : null,
              ),
              const SizedBox(height: 10),
            ],
          ],
        ],
      ),
    );
  }
}
