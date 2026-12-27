import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/api/api_exception.dart';
import '../core/demo/demo_catalog.dart';
import '../core/models/auth_models.dart';
import '../core/services/auth_api.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/error_banner.dart';
import '../core/widgets/state_views.dart';
import 'demo_widgets.dart';

const _notEnabled = 'Demo sign-in is not enabled on this server';

/// Demo login, candidate side, step 2: the sample candidates the server offers for the agency
/// (`GET auth/candidate/demo-accounts`); a tap signs in (`POST auth/candidate/demo-login`) with no
/// email. A 404 means the server has demo off or does not know the agency.
class DemoCandidateAccountsScreen extends StatefulWidget {
  const DemoCandidateAccountsScreen({super.key, required this.slug, this.agencyName, this.add = false});

  final String slug;
  final String? agencyName;
  final bool add;

  @override
  State<DemoCandidateAccountsScreen> createState() => _DemoCandidateAccountsScreenState();
}

class _DemoCandidateAccountsScreenState extends State<DemoCandidateAccountsScreen> {
  List<DemoAccount>? _accounts;
  bool _loading = true;
  bool _notEnabledOnServer = false;
  String? _loadError;
  String? _signInError;
  String? _busyKey;

  String get _agencyName => widget.agencyName ?? DemoCatalog.agencyBySlug(widget.slug)?.name ?? widget.slug;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _load());
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _loadError = null;
      _notEnabledOnServer = false;
    });
    try {
      final items = await context.read<AuthApi>().demoAccounts(widget.slug);
      if (!mounted) return;
      setState(() => _accounts = items);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        if (e.status == 404) {
          _notEnabledOnServer = true;
        } else {
          _loadError = e.isNetwork ? e.message : 'Could not load the demo candidates. Please try again.';
        }
      });
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _signIn(DemoAccount account) async {
    if (_busyKey != null) return;
    setState(() {
      _busyKey = account.key;
      _signInError = null;
    });
    final session = context.read<SessionService>();
    try {
      await session.signInCandidateDemo(tenantSlug: widget.slug, key: account.key);
      // Signed-out sign-in: the router guard moves to the shell. Adding an agency starts from a
      // shell, so go to the new agency's Home explicitly.
      if (mounted) context.go(Routes.home);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _signInError = e.status == 404
            ? _notEnabled
            : e.isNetwork
                ? e.message
                : 'Could not sign in right now. Please try again.';
      });
    } finally {
      if (mounted) setState(() => _busyKey = null);
    }
  }

  void _back() => context.canPop() ? context.pop() : context.go(widget.add ? Routes.demoCandidateAgencyAdd : Routes.demoCandidateAgency);

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final accounts = _accounts ?? const <DemoAccount>[];
    return AuthScaffold(
      showBack: true,
      showSwitch: !widget.add,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const SizedBox(height: 12),
          Text(_agencyName, style: text.headlineMedium),
          const SizedBox(height: 8),
          Text('Tap a sample candidate to sign in as them.', style: text.bodyLarge?.copyWith(color: t.textMuted)),
          const SizedBox(height: 24),
          if (_loading)
            const Padding(padding: EdgeInsets.symmetric(vertical: 32), child: Center(child: CircularProgressIndicator()))
          else if (_notEnabledOnServer)
            Column(
              key: const Key('demo-not-enabled'),
              children: [
                const SizedBox(height: 8),
                const BrandIconTile(icon: Icons.science_outlined),
                const SizedBox(height: 20),
                Text(_notEnabled, style: text.titleLarge, textAlign: TextAlign.center),
                const SizedBox(height: 8),
                Text(
                  'Ask whoever runs the demo to turn it on, or go back.',
                  style: text.bodyMedium?.copyWith(color: t.textMuted),
                  textAlign: TextAlign.center,
                ),
                const SizedBox(height: 20),
                OutlinedButton.icon(
                  key: const Key('demo-back'),
                  onPressed: _back,
                  icon: const Icon(Icons.arrow_back_rounded),
                  label: const Text('Back'),
                ),
              ],
            )
          else if (_loadError != null)
            Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                ErrorBanner(message: _loadError!),
                const SizedBox(height: 14),
                OutlinedButton.icon(
                  key: const Key('demo-retry'),
                  onPressed: _load,
                  icon: const Icon(Icons.refresh_rounded),
                  label: const Text('Try again'),
                ),
              ],
            )
          else ...[
            if (_signInError != null) ...[
              ErrorBanner(message: _signInError!),
              const SizedBox(height: 14),
            ],
            if (accounts.isEmpty)
              Text('No sample candidates for this agency yet.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
            for (final account in accounts) ...[
              DemoTile(
                key: Key('demo-candidate-${account.key}'),
                name: account.displayName,
                subtitle: account.headline,
                busy: _busyKey == account.key,
                onTap: _busyKey == null ? () => _signIn(account) : null,
              ),
              const SizedBox(height: 10),
            ],
          ],
        ],
      ),
    );
  }
}
