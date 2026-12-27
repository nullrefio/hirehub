import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/demo/demo_catalog.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import 'demo_widgets.dart';

/// Demo login, candidate side, step 1: the demo agencies as a ready list (no typing). Replaces
/// `CandidateAgencyScreen` while `AppConfigDefaults.demoLogin` is on.
///
/// With [add] ("Add another agency" from the signed-in shell) the current agency stays signed in;
/// an agency this phone already has a session for opens instead of listing its candidates.
class DemoCandidateAgencyScreen extends StatelessWidget {
  const DemoCandidateAgencyScreen({super.key, this.add = false});

  final bool add;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final session = context.watch<SessionService>();
    return AuthScaffold(
      showBack: add,
      showSwitch: !add,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const SizedBox(height: 12),
          Text(add ? 'Add another agency' : 'Choose an agency', style: text.headlineMedium),
          const SizedBox(height: 8),
          Text(
            add
                ? 'You stay signed in to your other agencies. Pick a demo agency.'
                : 'Pick a demo agency, then a sample candidate to sign in as. No email needed.',
            style: text.bodyLarge?.copyWith(color: t.textMuted),
          ),
          const SizedBox(height: 24),
          for (final agency in DemoCatalog.agencies) ...[
            Builder(builder: (context) {
              final signedIn = add && session.hasCandidateFor(agency.slug);
              return DemoTile(
                key: Key('demo-agency-${agency.slug}'),
                name: agency.name,
                subtitle: signedIn ? 'Already signed in. Tap to switch.' : null,
                icon: signedIn ? Icons.check_circle_rounded : null,
                onTap: () async {
                  if (signedIn) {
                    await session.switchCandidateAgency(agency.slug);
                    if (context.mounted) context.go(Routes.home);
                    return;
                  }
                  context.push(Routes.demoCandidateAccountsFor(slug: agency.slug, name: agency.name, add: add));
                },
              );
            }),
            const SizedBox(height: 10),
          ],
        ],
      ),
    );
  }
}
