import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/state_views.dart';
import '../models/candidate_models.dart';
import '../services/candidate_api.dart';
import '../services/load_controller.dart';
import '../services/messages_controller.dart';
import '../widgets/candidate_widgets.dart';

/// A new message to the agency about an application. Opened from "Message recruiter" (the
/// application is known) or from the Messages tab (the person picks one).
class CandidateComposeScreen extends StatefulWidget {
  const CandidateComposeScreen({super.key, this.ticketId, this.jobTitle});

  final String? ticketId;
  final String? jobTitle;

  @override
  State<CandidateComposeScreen> createState() => _CandidateComposeScreenState();
}

class _CandidateComposeScreenState extends State<CandidateComposeScreen> {
  late final CandidateApi _api = context.read<CandidateApi>();
  late final LoadController<List<CandidateApplication>>? _applications =
      widget.ticketId == null ? (LoadController(_api.applications)..load()) : null;
  final _body = TextEditingController();
  String? _ticketId;
  bool _sending = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _ticketId = widget.ticketId;
  }

  @override
  void dispose() {
    _applications?.dispose();
    _body.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final ticketId = _ticketId;
    final body = _body.text.trim();
    if (ticketId == null || body.isEmpty || _sending) return;
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      final thread = await _api.startConversation(ticketId: ticketId, body: body);
      if (!mounted) return;
      context.read<CandidateBadges>().refresh();
      context.pushReplacement(Routes.candidateConversationOf(thread.summary.conversationId));
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _sending = false;
        _error = errorText(e);
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final apps = _applications;
    return Scaffold(
      appBar: AppBar(title: const Text('New message')),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
        children: [
          if (widget.ticketId != null)
            Row(
              children: [
                Icon(Icons.work_outline_rounded, size: 18, color: t.textMuted),
                const SizedBox(width: 8),
                Expanded(child: Text('About ${widget.jobTitle ?? 'your application'}', style: text.titleSmall)),
              ],
            )
          else if (apps != null)
            ListenableBuilder(
              listenable: apps,
              builder: (context, _) {
                switch (apps.status) {
                  case LoadStatus.loading:
                    return const Padding(padding: EdgeInsets.all(AppSpacing.xl), child: Center(child: CircularProgressIndicator()));
                  case LoadStatus.error:
                    return SizedBox(height: 260, child: ErrorState(message: apps.error ?? 'We could not load your applications.', onRetry: apps.load));
                  case LoadStatus.ready:
                    final items = apps.data!;
                    if (items.isEmpty) {
                      return const SizedBox(
                        height: 300,
                        child: EmptyState(icon: Icons.work_outline_rounded, title: 'Nothing to message about yet', message: 'You can message your recruiter once you have applied for a job.'),
                      );
                    }
                    return Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text('Which application is this about?', style: text.titleSmall),
                        const SizedBox(height: AppSpacing.sm),
                        RadioGroup<String>(
                          groupValue: _ticketId,
                          onChanged: (v) => setState(() => _ticketId = v),
                          child: Column(
                            children: [
                              for (final a in items)
                                Card(
                                  margin: const EdgeInsets.only(bottom: AppSpacing.sm),
                                  child: RadioListTile<String>(
                                    key: Key('pick-${a.id}'),
                                    value: a.id,
                                    title: Text(a.jobTitle),
                                    subtitle: a.place.isEmpty ? null : Text(a.place),
                                  ),
                                ),
                            ],
                          ),
                        ),
                      ],
                    );
                }
              },
            ),
          if (_ticketId != null) ...[
            const SizedBox(height: AppSpacing.lg),
            if (_error != null) ...[
              NoticeCard(key: const Key('compose-error'), icon: Icons.error_outline_rounded, tone: StatusTone.danger, title: 'Message not sent', message: _error!),
              const SizedBox(height: AppSpacing.md),
            ],
            TextField(
              key: const Key('compose-body'),
              controller: _body,
              minLines: 5,
              maxLines: 10,
              maxLength: 10000,
              textCapitalization: TextCapitalization.sentences,
              decoration: const InputDecoration(labelText: 'Your message', alignLabelWithHint: true),
              onChanged: (_) => setState(() {}),
            ),
            const SizedBox(height: AppSpacing.sm),
            FilledButton.icon(
              key: const Key('compose-send'),
              onPressed: _body.text.trim().isEmpty || _sending ? null : _send,
              icon: _sending ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2.5)) : const Icon(Icons.send_rounded),
              label: Text(_sending ? 'Sending...' : 'Send message'),
            ),
          ],
        ],
      ),
    );
  }
}
