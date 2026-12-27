import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/config.dart';
import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../app/theme/app_typography.dart';
import '../core/models/auth_models.dart';
import '../core/session/session_service.dart';
import '../core/widgets/brand_backdrop.dart';
import '../core/widgets/brand_logo.dart';

/// First launch: two big choices. The choice only selects which sign-in flow is shown; the
/// server never reveals whether an email belongs to staff (MOBILE-APP-PLAN.md 3.1).
class WelcomeScreen extends StatelessWidget {
  const WelcomeScreen({super.key, this.demo = AppConfigDefaults.demoLogin});

  /// Demo login: both choices lead to the ready lists instead of the typed sign-in screens.
  final bool demo;

  Future<void> _choose(BuildContext context, AppSide side) async {
    final session = context.read<SessionService>();
    await session.rememberSide(side);
    if (!context.mounted) return;
    context.go(side == AppSide.staff
        ? (demo ? Routes.demoStaff : Routes.staffSignIn)
        : (demo ? Routes.demoCandidateAgency : Routes.candidateAgency));
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final fonts = AppFonts();
    return Scaffold(
      body: BrandBackdrop(
        child: SafeArea(
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 480),
              child: SingleChildScrollView(
                padding: const EdgeInsets.fromLTRB(24, 24, 24, 24),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    BrandLogo(markSize: 40),
                    const SizedBox(height: 56),
                    Text('YOUR HIRING PIPELINE, IN YOUR POCKET', style: fonts.eyebrow(t.accent)),
                    const SizedBox(height: 14),
                    Text(
                      'Welcome to HireHub',
                      style: text.displaySmall?.copyWith(fontSize: 36, height: 1.05),
                    ),
                    const SizedBox(height: 12),
                    Text(
                      'Choose how you will use the app. You can switch at any time.',
                      style: text.bodyLarge?.copyWith(color: t.textMuted),
                    ),
                    const SizedBox(height: 32),
                    _ChoiceCard(
                      key: const Key('choose-candidate'),
                      icon: Icons.medical_services_rounded,
                      title: "I'm a healthcare professional",
                      subtitle: 'Follow your applications, interviews and offers.',
                      filled: false,
                      onTap: () => _choose(context, AppSide.candidate),
                    ),
                    const SizedBox(height: 14),
                    _ChoiceCard(
                      key: const Key('choose-staff'),
                      icon: Icons.groups_rounded,
                      title: "I'm a recruiter",
                      subtitle: 'Review candidates, approvals and your pipeline.',
                      filled: true,
                      onTap: () => _choose(context, AppSide.staff),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _ChoiceCard extends StatelessWidget {
  const _ChoiceCard({
    super.key,
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.filled,
    required this.onTap,
  });

  final IconData icon;
  final String title;
  final String subtitle;
  final bool filled;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final fg = filled ? t.onBand : t.text;
    final muted = filled ? t.onBandMuted : t.textMuted;
    return Semantics(
      button: true,
      label: title,
      child: Material(
        color: filled ? t.band : t.surface,
        borderRadius: AppRadius.lgAll,
        child: InkWell(
          borderRadius: AppRadius.lgAll,
          onTap: onTap,
          child: Container(
            constraints: const BoxConstraints(minHeight: 104),
            padding: const EdgeInsets.all(18),
            decoration: BoxDecoration(
              borderRadius: AppRadius.lgAll,
              border: Border.all(color: filled ? (t.isDark ? const Color(0xFF4A42A8) : Colors.transparent) : t.border),
              boxShadow: t.shadowMd,
            ),
            child: Row(
              children: [
                Container(
                  width: 52,
                  height: 52,
                  decoration: BoxDecoration(
                    color: filled ? t.mint : t.primarySoft,
                    borderRadius: BorderRadius.circular(16),
                  ),
                  child: Icon(icon, color: filled ? t.onMint : t.accent, size: 26),
                ),
                const SizedBox(width: 16),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Text(title, style: text.titleLarge?.copyWith(color: fg, fontSize: 19)),
                      const SizedBox(height: 4),
                      Text(subtitle, style: text.bodyMedium?.copyWith(color: muted)),
                    ],
                  ),
                ),
                Icon(Icons.arrow_forward_rounded, color: filled ? t.mint : t.accent),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
