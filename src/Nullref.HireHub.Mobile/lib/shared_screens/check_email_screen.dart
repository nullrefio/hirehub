import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/api/api_exception.dart';
import '../core/services/auth_api.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/code_input.dart';
import '../core/widgets/error_banner.dart';
import '../core/widgets/state_views.dart';

/// Candidate sign-in, step 3: "Check your email". Tapping the link opens the app (deep link);
/// typing or pasting the 6-digit code signs in here (for reading email on another device).
class CheckEmailScreen extends StatefulWidget {
  const CheckEmailScreen({super.key, required this.slug, required this.email, this.add = false});

  final String slug;
  final String email;

  /// Adding an agency: verifying adds a session next to the others and opens its Home.
  final bool add;

  @override
  State<CheckEmailScreen> createState() => _CheckEmailScreenState();
}

class _CheckEmailScreenState extends State<CheckEmailScreen> {
  static const _resendSeconds = 30;

  final _code = TextEditingController();
  bool _busy = false;
  bool _wrong = false;
  String? _error;
  int _cooldown = _resendSeconds;
  Timer? _timer;
  bool _resent = false;

  @override
  void initState() {
    super.initState();
    _startCooldown();
  }

  @override
  void dispose() {
    _timer?.cancel();
    _code.dispose();
    super.dispose();
  }

  void _startCooldown() {
    _timer?.cancel();
    setState(() => _cooldown = _resendSeconds);
    _timer = Timer.periodic(const Duration(seconds: 1), (t) {
      if (!mounted) return;
      setState(() => _cooldown = (_cooldown - 1).clamp(0, _resendSeconds));
      if (_cooldown == 0) t.cancel();
    });
  }

  Future<void> _verify(String code) async {
    if (_busy) return;
    setState(() {
      _busy = true;
      _wrong = false;
      _error = null;
    });
    try {
      await context.read<SessionService>().signInCandidateWithCode(tenantSlug: widget.slug, email: widget.email, code: code);
      // Signed-out sign-in: the router guard moves to the shell. Adding an agency starts from a
      // shell, so go to the new agency's Home explicitly.
      if (mounted) context.go(Routes.home);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _wrong = e.status == 400;
        _error = e.status == 400
            ? 'That code did not work. Check it, or ask for a new email.'
            : e.isNetwork
                ? e.message
                : 'Could not sign in right now. Please try again.';
      });
      if (e.status == 400) _code.clear();
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _resend() async {
    if (_cooldown > 0) return;
    try {
      await context.read<AuthApi>().requestLink(
            tenantSlug: widget.slug,
            email: widget.email,
            device: context.read<SessionService>().deviceInfo,
          );
      if (!mounted) return;
      setState(() => _resent = true);
      _startCooldown();
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _error = e.status == 429 ? 'Too many requests. Wait a few minutes and try again.' : e.message);
    }
  }

  Future<void> _paste() async {
    final data = await Clipboard.getData(Clipboard.kTextPlain);
    final digits = (data?.text ?? '').replaceAll(RegExp(r'\D'), '');
    if (digits.isEmpty) return;
    _code.text = digits.length > 6 ? digits.substring(0, 6) : digits;
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return AuthScaffold(
      showBack: true,
      showSwitch: !widget.add,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const SizedBox(height: 12),
          const Center(child: BrandIconTile(icon: Icons.mark_email_read_rounded)),
          const SizedBox(height: 20),
          Text('Check your email', style: text.headlineMedium, textAlign: TextAlign.center),
          const SizedBox(height: 8),
          Text.rich(
            TextSpan(
              style: text.bodyLarge?.copyWith(color: t.textMuted),
              children: [
                const TextSpan(text: 'If '),
                TextSpan(text: widget.email, style: TextStyle(color: t.text, fontWeight: FontWeight.w600)),
                const TextSpan(text: ' is registered, you will get a link and a 6-digit code. Tap the link on this phone, or enter the code below.'),
              ],
            ),
            textAlign: TextAlign.center,
          ),
          const SizedBox(height: 28),
          CodeInput(
            key: const Key('code-input'),
            controller: _code,
            enabled: !_busy,
            hasError: _wrong,
            onCompleted: _verify,
          ),
          const SizedBox(height: 8),
          Align(
            alignment: Alignment.center,
            child: TextButton.icon(
              onPressed: _busy ? null : _paste,
              icon: const Icon(Icons.content_paste_rounded, size: 18),
              label: const Text('Paste code'),
            ),
          ),
          if (_busy) const Padding(padding: EdgeInsets.only(top: 8), child: LinearProgressIndicator()),
          if (_error != null) ...[const SizedBox(height: 12), ErrorBanner(message: _error!)],
          const SizedBox(height: 20),
          Center(
            child: TextButton(
              onPressed: _cooldown == 0 ? _resend : null,
              child: Text(_cooldown > 0 ? 'Send again in ${_cooldown}s' : (_resent ? 'Send it again' : "Didn't get it? Send again")),
            ),
          ),
          Center(
            child: TextButton(
              onPressed: () => context.canPop() ? context.pop() : null,
              child: const Text('Use a different email'),
            ),
          ),
        ],
      ),
    );
  }
}
