import 'dart:ui';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../app/theme/app_tokens.dart';
import '../models/auth_models.dart';
import '../session/session_service.dart';
import '../widgets/brand_logo.dart';

/// Hides recruiter data from the OS task switcher (MOBILE-APP-PLAN.md section 8):
/// `FLAG_SECURE` on Android (screenshots and recents thumbnails blocked) through a tiny platform
/// channel in `MainActivity`, and a brand cover on iOS while the app is inactive. Candidate-side
/// screens are not covered.
class PrivacyShield extends StatefulWidget {
  const PrivacyShield({super.key, required this.session, required this.child});

  final SessionService session;
  final Widget child;

  static const MethodChannel channel = MethodChannel('cc.hirehub.app/privacy');

  @override
  State<PrivacyShield> createState() => _PrivacyShieldState();
}

class _PrivacyShieldState extends State<PrivacyShield> with WidgetsBindingObserver {
  bool _covered = false;
  bool? _secure;

  bool get _staffActive => widget.session.activeSide == AppSide.staff;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    widget.session.addListener(_sync);
    _sync();
  }

  @override
  void didUpdateWidget(PrivacyShield old) {
    super.didUpdateWidget(old);
    if (old.session != widget.session) {
      old.session.removeListener(_sync);
      widget.session.addListener(_sync);
      _sync();
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    widget.session.removeListener(_sync);
    super.dispose();
  }

  void _sync() {
    final secure = _staffActive;
    if (secure != _secure) {
      _secure = secure;
      _setSecure(secure);
    }
    if (mounted) setState(() {});
  }

  Future<void> _setSecure(bool secure) async {
    if (defaultTargetPlatform != TargetPlatform.android) return;
    try {
      await PrivacyShield.channel.invokeMethod<void>('setSecure', secure);
    } catch (_) {
      // Missing plugin (tests, other hosts): the cover below still applies.
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final cover = state == AppLifecycleState.inactive || state == AppLifecycleState.paused || state == AppLifecycleState.hidden;
    if (cover != _covered) setState(() => _covered = cover);
  }

  @override
  Widget build(BuildContext context) {
    final show = _covered && _staffActive && defaultTargetPlatform == TargetPlatform.iOS;
    return Stack(
      fit: StackFit.passthrough,
      children: [
        widget.child,
        if (show)
          Positioned.fill(
            child: BackdropFilter(
              filter: ImageFilter.blur(sigmaX: 24, sigmaY: 24),
              child: ColoredBox(
                color: context.tokens.bg.withValues(alpha: 0.92),
                child: const Center(child: BrandMark(size: 72)),
              ),
            ),
          ),
      ],
    );
  }
}
