import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../app/theme/app_tokens.dart';
import '../app/theme/status_tones.dart';
import '../core/models/notification_models.dart';
import '../core/services/sessions_api.dart';
import '../core/util/load_status.dart';
import '../core/widgets/state_views.dart';
import '../core/widgets/status_chip.dart';

/// "Signed-in devices": every phone this account is signed in on, with Revoke for the others
/// (the current device signs out from the settings screen).
class SignedInDevicesScreen extends StatefulWidget {
  const SignedInDevicesScreen({super.key, required this.api, this.comeBackHint = 'your email and password'});

  /// The side's sessions endpoint.
  final SessionsApi api;

  /// What the other phone needs to sign in again, for the confirmation text.
  final String comeBackHint;

  @override
  State<SignedInDevicesScreen> createState() => _SignedInDevicesScreenState();
}

class _SignedInDevicesScreenState extends State<SignedInDevicesScreen> {
  SessionsApi get _api => widget.api;
  LoadStatus _status = LoadStatus.loading;
  List<MobileSessionInfo> _sessions = const [];
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final items = await _api.list();
      if (!mounted) return;
      setState(() {
        _sessions = items..sort((a, b) => b.lastUsedAt.compareTo(a.lastUsedAt));
        _status = LoadStatus.ready;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _status = _sessions.isEmpty ? LoadStatus.error : _status;
        _error = errorText(e);
      });
    }
  }

  Future<void> _revoke(MobileSessionInfo s) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Sign out that device?'),
        content: Text('${_name(s)} will need ${widget.comeBackHint} to come back.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Cancel')),
          TextButton(key: const Key('revoke-confirm'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Sign out')),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    final before = _sessions;
    setState(() => _sessions = [for (final x in _sessions) if (x.id != s.id) x]);
    try {
      await _api.revoke(s.id);
    } catch (e) {
      if (!mounted) return;
      setState(() => _sessions = before);
      ScaffoldMessenger.maybeOf(context)?.showSnackBar(SnackBar(
        content: Text('Could not sign that device out. ${errorText(e)}'),
        action: SnackBarAction(label: 'Retry', onPressed: () => _revoke(s)),
      ));
    }
  }

  static String _name(MobileSessionInfo s) => (s.deviceName != null && s.deviceName!.isNotEmpty) ? s.deviceName! : '${s.platform} device';

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Signed-in devices')),
      body: switch (_status) {
        LoadStatus.loading => const SkeletonList(count: 3),
        LoadStatus.error => ErrorState(message: _error ?? 'We could not load your devices.', onRetry: _load),
        LoadStatus.ready => RefreshIndicator(
            onRefresh: _load,
            child: ListView.separated(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
              itemCount: _sessions.length,
              separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.sm),
              itemBuilder: (context, i) {
                final s = _sessions[i];
                return Card(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(AppSpacing.lg, AppSpacing.md, AppSpacing.xs, AppSpacing.md),
                    child: Row(
                      children: [
                        Icon(s.platform.toLowerCase() == 'ios' ? Icons.phone_iphone_rounded : Icons.phone_android_rounded, color: t.accent),
                        const SizedBox(width: AppSpacing.md),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(_name(s), style: text.titleSmall),
                              Text('${s.platform}  ·  app ${s.appVersion}', style: text.bodySmall?.copyWith(color: t.textMuted)),
                              Text('Last used ${DateFormat.MMMd().add_jm().format(s.lastUsedAt.toLocal())}', style: text.bodySmall?.copyWith(color: t.textFaint)),
                            ],
                          ),
                        ),
                        if (s.isCurrent)
                          const Padding(padding: EdgeInsets.only(right: AppSpacing.md), child: StatusChip(label: 'This device', tone: StatusTone.success))
                        else
                          TextButton(
                            key: Key('revoke-${s.id}'),
                            onPressed: () => _revoke(s),
                            child: Semantics(label: 'Sign out ${_name(s)}', excludeSemantics: true, child: const Text('Revoke')),
                          ),
                      ],
                    ),
                  ),
                );
              },
            ),
          ),
      },
    );
  }
}
