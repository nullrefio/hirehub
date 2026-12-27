import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/api/api_exception.dart';
import '../core/services/auth_api.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/error_banner.dart';
import '../core/widgets/loading_button.dart';
import '../core/widgets/state_views.dart';

/// Candidate sign-in, step 2: the email address. The server always answers 202, whether or not
/// the address is known, so the screen never says whether an account exists.
class CandidateEmailScreen extends StatefulWidget {
  const CandidateEmailScreen({super.key, required this.slug, this.agencyName, this.add = false});

  final String slug;
  final String? agencyName;

  /// Adding an agency to a signed-in candidate shell (the current agency stays signed in).
  final bool add;

  @override
  State<CandidateEmailScreen> createState() => _CandidateEmailScreenState();
}

class _CandidateEmailScreenState extends State<CandidateEmailScreen> {
  final _formKey = GlobalKey<FormState>();
  final _email = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _email.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate() || _busy) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    final email = _email.text.trim();
    try {
      await context.read<AuthApi>().requestLink(
            tenantSlug: widget.slug,
            email: email,
            device: context.read<SessionService>().deviceInfo,
          );
      if (!mounted) return;
      context.push(Routes.candidateCheckEmailFor(slug: widget.slug, email: email, name: widget.agencyName, add: widget.add));
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = switch (e.status) {
          429 => 'Too many requests. Wait a few minutes before asking for another email.',
          0 => e.message,
          _ => 'Could not send the email right now. Please try again.',
        };
      });
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final name = widget.agencyName ?? widget.slug;
    return AuthScaffold(
      showBack: true,
      showSwitch: !widget.add,
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const SizedBox(height: 12),
            Text('Your email', style: text.headlineMedium),
            const SizedBox(height: 8),
            Text(
              'We will email you a sign-in link and a 6-digit code. No password needed.',
              style: text.bodyLarge?.copyWith(color: t.textMuted),
            ),
            const SizedBox(height: 20),
            Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: t.surface,
                borderRadius: AppRadius.lgAll,
                border: Border.all(color: t.border),
              ),
              child: Row(
                children: [
                  Avatar(name: name, size: 40),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(widget.add ? 'Adding' : 'Signing in to', style: text.bodySmall),
                        Text(name, style: text.titleMedium),
                      ],
                    ),
                  ),
                  TextButton(onPressed: () => widget.add ? (context.canPop() ? context.pop() : context.go(Routes.candidateAgencyAdd)) : context.go(Routes.candidateAgency), child: const Text('Change')),
                ],
              ),
            ),
            const SizedBox(height: 20),
            TextFormField(
              key: const Key('candidate-email'),
              controller: _email,
              keyboardType: TextInputType.emailAddress,
              textInputAction: TextInputAction.done,
              autofillHints: const [AutofillHints.email],
              autocorrect: false,
              onFieldSubmitted: (_) => _submit(),
              decoration: const InputDecoration(labelText: 'Email address', prefixIcon: Icon(Icons.mail_outline_rounded)),
              validator: (v) => (v == null || !v.contains('@') || v.trim().length < 5) ? 'Enter a valid email address.' : null,
            ),
            if (_error != null) ...[const SizedBox(height: 14), ErrorBanner(message: _error!)],
            const SizedBox(height: 24),
            LoadingButton(key: const Key('candidate-send'), label: 'Email me a sign-in link', loading: _busy, onPressed: _submit),
          ],
        ),
      ),
    );
  }
}
