import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/api/api_exception.dart';
import '../../core/models/referral_models.dart';
import '../../core/session/session_service.dart';
import '../services/candidate_api.dart';
import '../services/referral_sharing.dart';
import 'candidate_widgets.dart';

/// "Refer a colleague": makes a referral link (to [jobId] when given, otherwise to the whole career site) and hands it to the
/// system share sheet with a prefilled message. Completes with the referral that was made, or null when nothing was.
Future<Referral?> showReferSheet(BuildContext context, {String? jobId, String? jobTitle}) => showModalBottomSheet<Referral>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      useSafeArea: true,
      builder: (ctx) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(ctx).bottom),
        child: ReferSheet(jobId: jobId, jobTitle: jobTitle),
      ),
    );

enum _Phase { form, creating, ready, closedJob, limit, unavailable, failed }

class ReferSheet extends StatefulWidget {
  const ReferSheet({super.key, this.jobId, this.jobTitle});

  final String? jobId;
  final String? jobTitle;

  @override
  State<ReferSheet> createState() => _ReferSheetState();
}

class _ReferSheetState extends State<ReferSheet> {
  final TextEditingController _email = TextEditingController();
  _Phase _phase = _Phase.form;
  String? _emailError;
  String? _message;
  Referral? _referral;

  /// Set once a closed job fell back to the agency's careers page.
  bool _general = false;

  String? get _jobId => _general ? null : widget.jobId;
  String? get _jobTitle => _general ? null : widget.jobTitle;

  @override
  void dispose() {
    _email.dispose();
    super.dispose();
  }

  static final RegExp _looksLikeEmail = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  Future<void> _create() async {
    if (_phase == _Phase.creating) return;
    final hint = _email.text.trim();
    if (hint.isNotEmpty && !_looksLikeEmail.hasMatch(hint)) {
      setState(() => _emailError = 'Enter a full email address, or leave it empty.');
      return;
    }
    final own = context.read<SessionService>().candidate?.email.trim().toLowerCase();
    if (hint.isNotEmpty && own != null && hint.toLowerCase() == own) {
      setState(() => _emailError = 'That is your own address. Use your colleague\'s, or leave it empty.');
      return;
    }
    setState(() {
      _phase = _Phase.creating;
      _emailError = null;
      _message = null;
    });
    try {
      final referral = await context.read<CandidateApi>().createReferral(jobId: _jobId, referredEmail: hint.isEmpty ? null : hint);
      if (!mounted) return;
      setState(() {
        _referral = referral;
        _phase = _Phase.ready;
      });
      await _share();
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _message = e.message;
        _phase = switch ((e.status, e.code)) {
          (422, 'self_referral') => _Phase.form,
          (422, 'referral_limit') => _Phase.limit,
          (422, 'career_site_unavailable') => _Phase.unavailable,
          (404, _) when _jobId != null => _Phase.closedJob,
          (429, _) => _Phase.limit,
          _ => _Phase.failed,
        };
        if (e.code == 'self_referral') _emailError = 'That is your own address. Use your colleague\'s, or leave it empty.';
      });
    } catch (_) {
      if (mounted) {
        setState(() {
          _message = 'Something went wrong. Try again.';
          _phase = _Phase.failed;
        });
      }
    }
  }

  Future<void> _share() async {
    final referral = _referral;
    final url = referral?.url;
    if (referral == null || url == null) return;
    final agency = context.read<SessionService>().candidate?.tenantName;
    try {
      await context.read<ReferralSharer>().share(
            text: ReferralText.message(url: url, agency: agency, jobTitle: referral.jobTitle ?? _jobTitle),
            subject: ReferralText.subject(agency: agency, jobTitle: referral.jobTitle ?? _jobTitle),
          );
    } catch (_) {
      // No share sheet on this device: the link is on screen with Copy.
      if (mounted) setState(() => _message = 'Could not open the share sheet. Copy the link instead.');
    }
  }

  Future<void> _copy() async {
    final url = _referral?.url;
    if (url == null) return;
    await Clipboard.setData(ClipboardData(text: url));
    if (mounted) setState(() => _message = 'Link copied.');
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final agency = context.read<SessionService>().candidate?.tenantName;
    final forJob = _jobTitle != null;
    return SingleChildScrollView(
      key: const Key('refer-sheet'),
      padding: const EdgeInsets.fromLTRB(AppSpacing.xl, 0, AppSpacing.xl, AppSpacing.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Semantics(header: true, child: Text('Refer a colleague', style: text.headlineSmall)),
          const SizedBox(height: AppSpacing.sm),
          Text(
            forJob
                ? 'Share a link to $_jobTitle. If they apply through it, you will see how it goes under Referrals.'
                : 'Share a link to ${agency == null || agency.isEmpty ? 'your agency' : agency}\'s open assignments. If they apply through it, you will see how it goes under Referrals.',
            style: text.bodyMedium?.copyWith(color: t.textMuted),
          ),
          const SizedBox(height: AppSpacing.lg),
          ..._content(context),
        ],
      ),
    );
  }

  List<Widget> _content(BuildContext context) {
    switch (_phase) {
      case _Phase.form:
      case _Phase.creating:
        return [
          TextField(
            key: const Key('refer-email'),
            controller: _email,
            enabled: _phase != _Phase.creating,
            keyboardType: TextInputType.emailAddress,
            textInputAction: TextInputAction.done,
            autocorrect: false,
            decoration: InputDecoration(
              labelText: 'Their email (optional)',
              helperText: 'Only so you recognise the link in your list. We do not email them.',
              helperMaxLines: 2,
              errorText: _emailError,
              errorMaxLines: 2,
            ),
            onSubmitted: (_) => _create(),
          ),
          const SizedBox(height: AppSpacing.lg),
          _shareButton(label: 'Share link'),
        ];
      case _Phase.ready:
        final referral = _referral!;
        return [
          NoticeCard(
            key: const Key('refer-ready'),
            icon: Icons.check_circle_outline_rounded,
            tone: StatusTone.success,
            title: 'Your link is ready',
            message: _message ?? 'Pick a way to send it. You can follow it under Referrals.',
          ),
          if (referral.url != null) ...[
            const SizedBox(height: AppSpacing.md),
            SelectableText(referral.url!, key: const Key('refer-url'), style: Theme.of(context).textTheme.bodySmall?.copyWith(color: context.tokens.textMuted)),
          ],
          const SizedBox(height: AppSpacing.lg),
          Row(
            children: [
              Expanded(child: FilledButton.icon(key: const Key('refer-share-again'), onPressed: referral.url == null ? null : _share, icon: const Icon(Icons.ios_share_rounded), label: const Text('Share again'))),
              const SizedBox(width: AppSpacing.md),
              Expanded(child: OutlinedButton.icon(key: const Key('refer-copy'), onPressed: referral.url == null ? null : _copy, icon: const Icon(Icons.copy_rounded), label: const Text('Copy link'))),
            ],
          ),
          const SizedBox(height: AppSpacing.xs),
          TextButton(key: const Key('refer-done'), onPressed: () => Navigator.pop(context, referral), child: const Text('Done')),
        ];
      case _Phase.closedJob:
        return [
          NoticeCard(
            key: const Key('refer-closed'),
            icon: Icons.lock_outline_rounded,
            tone: StatusTone.neutral,
            title: 'This job is no longer open',
            message: 'It was filled or taken down, so it cannot be shared. You can share your agency\'s careers page instead.',
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('refer-general'),
            onPressed: () {
              setState(() {
                _general = true;
                _phase = _Phase.form;
              });
              _create();
            },
            child: const Text('Share the careers page'),
          ),
        ];
      case _Phase.limit:
        return [
          NoticeCard(
            key: const Key('refer-limit'),
            icon: Icons.hourglass_bottom_rounded,
            tone: StatusTone.warning,
            title: 'That is a lot of links',
            message: _message ?? 'You have made many referral links today. Try again tomorrow, or share one you already have from Referrals.',
          ),
        ];
      case _Phase.unavailable:
        return [
          NoticeCard(
            key: const Key('refer-unavailable'),
            icon: Icons.link_off_rounded,
            tone: StatusTone.neutral,
            title: 'Links are not ready yet',
            message: _message ?? 'Your agency has not turned on referral links yet.',
          ),
        ];
      case _Phase.failed:
        return [
          NoticeCard(key: const Key('refer-failed'), icon: Icons.error_outline_rounded, tone: StatusTone.danger, title: 'Could not make the link', message: _message ?? 'Try again.'),
          const SizedBox(height: AppSpacing.lg),
          _shareButton(label: 'Try again'),
        ];
    }
  }

  Widget _shareButton({required String label}) => FilledButton.icon(
        key: const Key('refer-share'),
        onPressed: _phase == _Phase.creating ? null : _create,
        icon: _phase == _Phase.creating
            ? SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.4, color: Theme.of(context).colorScheme.onPrimary))
            : const Icon(Icons.ios_share_rounded),
        label: Text(label),
      );
}
