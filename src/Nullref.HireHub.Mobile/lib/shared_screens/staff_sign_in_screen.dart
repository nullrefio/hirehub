import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';

import '../core/api/api_exception.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/error_banner.dart';
import '../core/widgets/loading_button.dart';
import '../app/theme/app_tokens.dart';

/// Recruiter sign-in: email and password. On success the router guard moves to the recruiter shell.
class StaffSignInScreen extends StatefulWidget {
  const StaffSignInScreen({super.key});

  @override
  State<StaffSignInScreen> createState() => _StaffSignInScreenState();
}

class _StaffSignInScreenState extends State<StaffSignInScreen> {
  final _formKey = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _obscure = true;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate() || _busy) return;
    TextInput.finishAutofillContext();
    setState(() {
      _busy = true;
      _error = null;
    });
    final session = context.read<SessionService>();
    try {
      await session.signInStaff(email: _email.text, password: _password.text);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = switch (e.status) {
          401 => 'Email or password is incorrect.',
          429 => 'Too many attempts. Wait a few minutes and try again.',
          0 => e.message,
          _ => 'Could not sign in right now. Please try again.',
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
    return AuthScaffold(
      child: AutofillGroup(
        child: Form(
          key: _formKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const SizedBox(height: 12),
              Text('Recruiter sign-in', style: text.headlineMedium),
              const SizedBox(height: 8),
              Text('Use the email and password of your HireHub account.', style: text.bodyLarge?.copyWith(color: t.textMuted)),
              const SizedBox(height: 28),
              TextFormField(
                key: const Key('staff-email'),
                controller: _email,
                keyboardType: TextInputType.emailAddress,
                textInputAction: TextInputAction.next,
                autofillHints: const [AutofillHints.username, AutofillHints.email],
                autocorrect: false,
                decoration: const InputDecoration(labelText: 'Work email', prefixIcon: Icon(Icons.mail_outline_rounded)),
                validator: (v) => (v == null || !v.contains('@') || v.trim().length < 5) ? 'Enter your work email.' : null,
              ),
              const SizedBox(height: 14),
              TextFormField(
                key: const Key('staff-password'),
                controller: _password,
                obscureText: _obscure,
                textInputAction: TextInputAction.done,
                autofillHints: const [AutofillHints.password],
                onFieldSubmitted: (_) => _submit(),
                decoration: InputDecoration(
                  labelText: 'Password',
                  prefixIcon: const Icon(Icons.lock_outline_rounded),
                  suffixIcon: IconButton(
                    tooltip: _obscure ? 'Show password' : 'Hide password',
                    icon: Icon(_obscure ? Icons.visibility_outlined : Icons.visibility_off_outlined),
                    onPressed: () => setState(() => _obscure = !_obscure),
                  ),
                ),
                validator: (v) => (v == null || v.isEmpty) ? 'Enter your password.' : null,
              ),
              if (_error != null) ...[
                const SizedBox(height: 14),
                ErrorBanner(message: _error!),
              ],
              const SizedBox(height: 24),
              LoadingButton(key: const Key('staff-submit'), label: 'Sign in', loading: _busy, onPressed: _submit),
              const SizedBox(height: 20),
              Text(
                'Accounts are created by your agency administrator.',
                style: text.bodySmall?.copyWith(color: t.textFaint),
                textAlign: TextAlign.center,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
