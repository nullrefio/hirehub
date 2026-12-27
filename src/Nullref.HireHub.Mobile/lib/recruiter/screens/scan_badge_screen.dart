import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/badge/badge_payload.dart';
import '../../core/badge/badge_scanner.dart';
import '../../core/session/session_service.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/loading_button.dart';
import '../services/badge_scan_controller.dart';
import '../services/permissions.dart';
import '../services/recruiter_api.dart';

/// "Scan badge" (MOBILE-APP-PLAN.md section 11, phase 3): the camera reads a candidate's HireHub QR (My QR in their app) or a conference badge's
/// contact card. A person who is already a candidate opens on their card; somebody new opens the Capture CV review form with the details the
/// badge held. Without a camera, or without permission for it, the same lookup works by typing the code or the email.
class ScanBadgeScreen extends StatefulWidget {
  const ScanBadgeScreen({super.key, this.initialCode});

  /// A code from a deep link: looked up as soon as the screen opens.
  final String? initialCode;

  @override
  State<ScanBadgeScreen> createState() => _ScanBadgeScreenState();
}

class _ScanBadgeScreenState extends State<ScanBadgeScreen> {
  late final BadgeScanner _scanner = context.read<BadgeScanner>();
  late final BadgeScanController _controller = BadgeScanController(api: context.read<RecruiterApi>());
  final _manual = TextEditingController();

  ScannerIssue? _issue;
  bool _busy = false;
  _Message? _message;
  String? _lastRaw;
  DateTime _lastAt = DateTime.fromMillisecondsSinceEpoch(0);

  @override
  void initState() {
    super.initState();
    final code = widget.initialCode;
    if (code != null) {
      WidgetsBinding.instance.addPostFrameCallback((_) => _handle(code));
    }
  }

  @override
  void dispose() {
    _manual.dispose();
    super.dispose();
  }

  bool get _canCapture => canCaptureCandidates(context.read<SessionService>().staff?.profile) && context.read<VersionGate>().featureEnabled('EventCapture');

  Future<void> _handle(String raw, {bool typed = false}) async {
    if (_busy || !mounted) return;
    final now = DateTime.now();
    // The camera keeps seeing the same QR: do not say the same thing again and again.
    if (!typed && raw == _lastRaw && now.difference(_lastAt) < const Duration(seconds: 4)) {
      return;
    }
    _lastRaw = raw;
    _lastAt = now;

    final payload = parseBadgePayload(raw);
    if (payload == null) {
      setState(
        () => _message = const _Message(
          StatusTone.warning,
          'That is not a HireHub badge',
          'Scan a candidate\'s My QR, or a badge with a contact card (vCard, MECARD or an email).',
        ),
      );
      return;
    }
    setState(() {
      _busy = true;
      _message = null;
    });
    final outcome = await _controller.resolve(payload);
    if (!mounted) return;
    switch (outcome) {
      case OpenCandidate(:final candidateId):
        await context.push<void>(Routes.candidateCard(candidateId));
      case StartCapture(:final prefill):
        if (_canCapture) {
          await context.push<void>(Routes.captureCv, extra: prefill);
        } else {
          setState(
            () => _message = _Message(
              StatusTone.brand,
              'Not a candidate yet',
              '${prefill.email ?? 'This person'} is not in HireHub, and your role cannot add candidates.',
            ),
          );
        }
      case BadgeFailure(:final message):
        setState(() => _message = _Message(StatusTone.danger, 'Could not look that up', message));
    }
    if (!mounted) return;
    setState(() {
      _busy = false;
      _lastRaw = null;
    });
  }

  void _submitManual() {
    final text = _manual.text.trim();
    if (text.isEmpty) return;
    FocusScope.of(context).unfocus();
    _handle(text, typed: true);
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Scan badge')),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
        children: [
          Text('Point the camera at a candidate\'s HireHub QR, or at a badge with a contact card.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
          const SizedBox(height: AppSpacing.lg),
          if (_issue != null)
            _Notice(
              key: const Key('scanner-unavailable'),
              tone: StatusTone.warning,
              icon: _issue == ScannerIssue.permissionDenied ? Icons.no_photography_outlined : Icons.videocam_off_outlined,
              title: _issue == ScannerIssue.permissionDenied ? 'Camera access is off' : 'No camera to scan with',
              message: _issue == ScannerIssue.permissionDenied
                  ? 'Allow the camera for HireHub in your phone\'s Settings, or type the code or email below.'
                  : 'This device cannot scan right now. Type the code or email below instead.',
            )
          else
            Semantics(
              label: 'Camera view. Point it at a QR code.',
              child: AspectRatio(
                aspectRatio: 1,
                child: DecoratedBox(
                  position: DecorationPosition.foreground,
                  decoration: BoxDecoration(
                    borderRadius: AppRadius.lgAll,
                    border: Border.all(color: t.borderStrong),
                  ),
                  child: ClipRRect(
                    borderRadius: AppRadius.lgAll,
                    child: Stack(
                      fit: StackFit.expand,
                      children: [
                        const ColoredBox(color: Color(0xFF0B0D12)),
                        _scanner.build(context, onCode: _handle, onIssue: (issue) => setState(() => _issue = issue)),
                        const IgnorePointer(
                          child: Padding(
                            padding: EdgeInsets.all(44),
                            child: DecoratedBox(
                              decoration: BoxDecoration(
                                border: Border.fromBorderSide(BorderSide(color: Colors.white, width: 3)),
                                borderRadius: BorderRadius.all(Radius.circular(24)),
                              ),
                            ),
                          ),
                        ),
                        if (_busy)
                          Container(
                            key: const Key('scan-busy'),
                            color: const Color(0xB30B0D12),
                            alignment: Alignment.center,
                            child: const Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                CircularProgressIndicator(color: Colors.white),
                                SizedBox(height: AppSpacing.md),
                                Text('Looking them up...', style: TextStyle(color: Colors.white)),
                              ],
                            ),
                          ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          if (_message != null) ...[
            const SizedBox(height: AppSpacing.md),
            _Notice(
              key: const Key('scan-message'),
              tone: _message!.tone,
              icon: _message!.tone == StatusTone.danger ? Icons.error_outline_rounded : Icons.info_outline_rounded,
              title: _message!.title,
              message: _message!.body,
            ),
          ],
          const SizedBox(height: AppSpacing.xl),
          Text('Or type it', style: text.titleSmall),
          const SizedBox(height: AppSpacing.sm),
          TextField(
            key: const Key('badge-manual-field'),
            controller: _manual,
            enabled: !_busy,
            keyboardType: TextInputType.emailAddress,
            autocorrect: false,
            textInputAction: TextInputAction.search,
            onSubmitted: (_) => _submitManual(),
            decoration: const InputDecoration(labelText: 'Code or email', hintText: 'K7M2-QX3T-B4NC or name@example.com'),
          ),
          const SizedBox(height: AppSpacing.md),
          LoadingButton(key: const Key('badge-manual-go'), label: 'Look up', icon: Icons.search_rounded, loading: _busy, onPressed: _submitManual),
        ],
      ),
    );
  }
}

class _Message {
  const _Message(this.tone, this.title, this.body);
  final StatusTone tone;
  final String title;
  final String body;
}

/// A tinted card with an icon, a title and a message.
class _Notice extends StatelessWidget {
  const _Notice({super.key, required this.tone, required this.icon, required this.title, required this.message});

  final StatusTone tone;
  final IconData icon;
  final String title;
  final String message;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final c = tone.colors(t);
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(color: c.background, borderRadius: AppRadius.lgAll),
      child: Semantics(
        container: true,
        liveRegion: true,
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Icon(icon, color: c.foreground),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(title, style: text.titleSmall?.copyWith(color: c.foreground)),
                  const SizedBox(height: 2),
                  Text(message, style: text.bodyMedium?.copyWith(color: t.text)),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
