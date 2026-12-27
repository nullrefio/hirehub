import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../app/theme/app_tokens.dart';
import '../core/models/auth_models.dart';
import '../core/session/session_service.dart';
import '../core/widgets/brand_backdrop.dart';
import '../core/widgets/brand_logo.dart';

/// Covers the recruiter side while the biometric gate is closed (launch, and after 5 minutes in
/// the background). Nothing under it is built into the visible tree for the person.
class LockScreen extends StatefulWidget {
  const LockScreen({super.key});

  @override
  State<LockScreen> createState() => _LockScreenState();
}

class _LockScreenState extends State<LockScreen> with WidgetsBindingObserver {
  bool _prompting = false;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    WidgetsBinding.instance.addPostFrameCallback((_) => _prompt());
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) _prompt();
  }

  Future<void> _prompt() async {
    if (_prompting || !mounted) return;
    _prompting = true;
    try {
      await context.read<SessionService>().unlock();
    } finally {
      _prompting = false;
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Scaffold(
      body: BrandBackdrop(
        child: SafeArea(
          child: Center(
            child: Padding(
              padding: const EdgeInsets.all(32),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  const BrandMark(size: 72),
                  const SizedBox(height: 28),
                  Text('HireHub is locked', style: text.headlineSmall),
                  const SizedBox(height: 8),
                  Text(
                    'Unlock to see your candidates.',
                    style: text.bodyMedium?.copyWith(color: t.textMuted),
                    textAlign: TextAlign.center,
                  ),
                  const SizedBox(height: 28),
                  FilledButton.icon(
                    key: const Key('unlock'),
                    onPressed: _prompt,
                    icon: const Icon(Icons.fingerprint_rounded),
                    label: const Text('Unlock'),
                  ),
                  const SizedBox(height: 8),
                  TextButton(
                    onPressed: () => context.read<SessionService>().signOut(AppSide.staff),
                    child: const Text('Sign out'),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
