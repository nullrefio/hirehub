import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/api/api_exception.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/feedback.dart';
import '../core/widgets/state_views.dart';

/// Target of the emailed link: `/auth/candidate/verify/{slug}#token=...`. It signs the candidate
/// in at once (there is no "Continue" button; email scanners cannot open apps) and lands on Home.
class CandidateVerifyScreen extends StatefulWidget {
  const CandidateVerifyScreen({super.key, required this.slug, required this.token});

  final String slug;
  final String? token;

  @override
  State<CandidateVerifyScreen> createState() => _CandidateVerifyScreenState();
}

class _CandidateVerifyScreenState extends State<CandidateVerifyScreen> {
  bool _failed = false;
  bool _network = false;
  String? _message;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _verify());
  }

  Future<void> _verify() async {
    final token = widget.token;
    if (token == null || token.isEmpty) {
      setState(() {
        _failed = true;
        _message = 'This link is incomplete.';
      });
      return;
    }
    setState(() => _failed = false);
    try {
      final session = context.read<SessionService>();
      final hadOthers = session.hasCandidate;
      await session.signInCandidateWithToken(tenantSlug: widget.slug, token: token);
      if (!mounted) return;
      // The link is an explicit sign-in: the agency is added next to any others and becomes the
      // active one.
      if (hadOthers) showInfo(context, 'You are now in ${session.candidate?.tenantName ?? widget.slug}.');
      context.go(Routes.home);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _failed = true;
        _network = e.isNetwork;
        _message = e.isNetwork ? e.message : 'This link has expired or was already used.';
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return AuthScaffold(
      showSwitch: false,
      child: Column(
        children: [
          const SizedBox(height: 64),
          if (!_failed) ...[
            const SizedBox(width: 44, height: 44, child: CircularProgressIndicator(strokeWidth: 3.4)),
            const SizedBox(height: 24),
            Text('Signing you in', style: text.headlineSmall),
            const SizedBox(height: 8),
            Text('One moment.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
          ] else ...[
            BrandIconTile(icon: Icons.link_off_rounded, tone: t.danger),
            const SizedBox(height: 24),
            Text("We couldn't sign you in", style: text.headlineSmall, textAlign: TextAlign.center),
            const SizedBox(height: 8),
            Text(_message ?? '', style: text.bodyMedium?.copyWith(color: t.textMuted), textAlign: TextAlign.center),
            const SizedBox(height: 24),
            FilledButton(
              onPressed: () => context.go(Routes.candidateEmailFor(slug: widget.slug)),
              child: const Text('Get a new link'),
            ),
            if (_network)
              TextButton(onPressed: _verify, child: const Text('Try again')),
          ],
        ],
      ),
    );
  }
}
