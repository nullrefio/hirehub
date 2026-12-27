import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../models/recruiter_models.dart';
import '../services/contact_actions.dart';
import 'sheets.dart';

/// Saves a call or text log (the screen does the optimistic update and shows Retry on failure).
typedef ContactLogSaver = Future<void> Function(NoteKind kind, ContactOutcome outcome, String? note);

/// The Call / Text / Email buttons of the candidate card (48 dp, labelled).
///
/// Call and Text launch the phone or messages app and remember it; when the app comes back to the
/// foreground ([WidgetsBindingObserver]) a "Log this call?" sheet asks how it went. The OS does
/// not hand over call logs, so this return prompt is the reliable way to log (plan section 5.2).
/// The prompt only follows a real trip away (the app was paused or hidden first), so a cancelled
/// iOS call confirmation does not ask.
class ContactActionBar extends StatefulWidget {
  const ContactActionBar({super.key, required this.candidate, required this.launcher, required this.onLog});

  final CandidateCard candidate;
  final ContactLauncher launcher;
  final ContactLogSaver onLog;

  @override
  State<ContactActionBar> createState() => _ContactActionBarState();
}

class _ContactActionBarState extends State<ContactActionBar> with WidgetsBindingObserver {
  /// How long a launched call or text can still be logged on return.
  static const _promptWindow = Duration(minutes: 30);

  NoteKind? _pending;
  DateTime? _launchedAt;
  bool _wentAway = false;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (_pending == null) return;
    if (state == AppLifecycleState.paused || state == AppLifecycleState.hidden) {
      _wentAway = true;
    } else if (state == AppLifecycleState.resumed && _wentAway) {
      _promptLog();
    }
  }

  Future<void> _launch(NoteKind kind) async {
    final phone = widget.candidate.phone!;
    final ok = kind == NoteKind.call ? await widget.launcher.call(phone) : await widget.launcher.text(phone);
    if (!mounted) return;
    if (!ok) {
      _pending = null;
      ScaffoldMessenger.maybeOf(context)?.showSnackBar(SnackBar(content: Text('This device cannot ${kind == NoteKind.call ? 'place calls' : 'send texts'}.')));
      return;
    }
    _pending = kind;
    _launchedAt = DateTime.now();
    _wentAway = false;
  }

  Future<void> _promptLog() async {
    final kind = _pending;
    final launchedAt = _launchedAt;
    _pending = null;
    _wentAway = false;
    if (kind == null || !mounted) return;
    if (launchedAt != null && DateTime.now().difference(launchedAt) > _promptWindow) return;
    final entry = await showContactLogSheet(context, kind: kind, candidateName: widget.candidate.fullName);
    if (entry != null) await widget.onLog(kind, entry.outcome, entry.note);
  }

  Future<void> _email() async {
    final ok = await widget.launcher.email(widget.candidate.email!);
    if (!ok && mounted) {
      ScaffoldMessenger.maybeOf(context)?.showSnackBar(const SnackBar(content: Text('No mail app is set up on this device.')));
    }
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.candidate;
    Widget button(Key key, IconData icon, String label, String semantics, VoidCallback? onPressed, {bool primary = false}) {
      final style = ButtonStyle(
        minimumSize: const WidgetStatePropertyAll(Size(0, AppSpacing.touchTarget)),
        padding: const WidgetStatePropertyAll(EdgeInsets.symmetric(horizontal: 8)),
      );
      final child = Row(mainAxisAlignment: MainAxisAlignment.center, mainAxisSize: MainAxisSize.min, children: [
        Icon(icon, size: 20),
        const SizedBox(width: 6),
        Flexible(child: Text(label, overflow: TextOverflow.ellipsis)),
      ]);
      return Expanded(
        child: Semantics(
          label: semantics,
          button: true,
          excludeSemantics: true,
          enabled: onPressed != null,
          onTap: onPressed,
          child: primary
              ? FilledButton(key: key, style: style, onPressed: onPressed, child: child)
              : OutlinedButton(key: key, style: style, onPressed: onPressed, child: child),
        ),
      );
    }

    return Row(
      children: [
        button(const Key('contact-call'), Icons.call_rounded, 'Call', 'Call ${c.fullName}', c.hasPhone ? () => _launch(NoteKind.call) : null, primary: true),
        const SizedBox(width: AppSpacing.sm),
        button(const Key('contact-text'), Icons.sms_rounded, 'Text', 'Text ${c.fullName}', c.hasPhone ? () => _launch(NoteKind.text) : null),
        const SizedBox(width: AppSpacing.sm),
        button(const Key('contact-email'), Icons.mail_rounded, 'Email', 'Email ${c.fullName}', c.hasEmail ? _email : null),
      ],
    );
  }
}
