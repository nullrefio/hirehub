import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/loading_button.dart';
import '../../core/widgets/state_views.dart';
import '../models/credential_models.dart';
import '../services/credential_api.dart';
import '../services/credentials_controller.dart';
import '../services/load_controller.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/credential_widgets.dart';

/// One document: its review status (with the reason when it was not accepted), the details, the
/// file (opened through the authenticated endpoint), **Replace file**, **Edit details** and **Delete**.
class CandidateCredentialDetailScreen extends StatefulWidget {
  const CandidateCredentialDetailScreen({super.key, required this.credentialId});

  final String credentialId;

  @override
  State<CandidateCredentialDetailScreen> createState() => _CandidateCredentialDetailScreenState();
}

class _CandidateCredentialDetailScreenState extends State<CandidateCredentialDetailScreen> {
  late final CredentialApi _api = context.read<CredentialApi>();
  late final LoadController<Credential> _controller = LoadController(() => _api.credential(widget.credentialId))..load();
  bool _opening = false;
  bool _deleting = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _viewFile(Credential c) async {
    if (_opening) return;
    setState(() => _opening = true);
    final viewer = context.read<DocumentViewer>();
    try {
      final bytes = await viewer.bytes(c);
      if (!mounted) return;
      if (c.canPreview) {
        await Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => _ImageViewer(title: c.typeName, bytes: bytes)));
      } else {
        await viewer.openExternally(c, bytes);
      }
    } catch (_) {
      if (mounted) showInfo(context, 'We could not open the file. Check your connection and try again.');
    } finally {
      if (mounted) setState(() => _opening = false);
    }
  }

  Future<void> _edit(Credential c, {required bool replace}) async {
    final saved = await context.push<Credential>(Routes.documentEdit(c.id, replace: replace));
    if (saved != null && mounted) {
      _controller.replace(saved);
      showInfo(context, 'Saved. Your agency will review it again.');
    }
  }

  Future<void> _delete(Credential c) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text('Delete ${c.typeName}?'),
        content: const Text('The document and its file are removed from your wallet. This cannot be undone.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Keep it')),
          TextButton(key: const Key('confirm-delete'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Delete')),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    setState(() => _deleting = true);
    try {
      await _api.delete(c.id);
      if (!mounted) return;
      context.pop();
    } catch (e) {
      if (!mounted) return;
      setState(() => _deleting = false);
      showRetry(context, errorText(e), () => _delete(c));
    }
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) {
        final c = _controller.data;
        return Scaffold(
          appBar: AppBar(title: Text(c?.typeName ?? 'Document')),
          body: switch (_controller.status) {
            LoadStatus.loading => const SkeletonList(count: 3),
            LoadStatus.error => _controller.errorStatus == 404
                ? const EmptyState(icon: Icons.badge_outlined, title: 'Document not found', message: 'This document is no longer in your wallet.')
                : ErrorState(message: _controller.error ?? 'We could not load this document.', onRetry: _controller.load),
            LoadStatus.ready => _body(c!),
          },
        );
      },
    );
  }

  Widget _body(Credential c) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final kind = c.chip;
    final rows = <(String, String)>[
      if ((c.number ?? '').isNotEmpty) ('Number', c.number!),
      if ((c.issuingState ?? '').isNotEmpty) ('Issued by', c.issuingState!),
      if (c.issuedOn != null) ('Issued', dateLabel(c.issuedOn!)),
      ('Expires', c.expiresOn == null ? 'No expiry date' : dateLabel(c.expiresOn!)),
      ('File', '${c.fileName}  ·  ${_size(c.sizeBytes)}'),
      ('Added', dateLabel(c.createdAt)),
    ];
    return RefreshIndicator(
      onRefresh: _controller.load,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
        children: [
          if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
          Row(children: [CredentialStatusChip(kind: kind)]),
          const SizedBox(height: AppSpacing.md),
          if (kind == CredentialChipKind.rejected)
            NoticeCard(
              key: const Key('credential-rejected'),
              icon: Icons.cancel_outlined,
              tone: StatusTone.danger,
              title: 'Not accepted',
              message: (c.rejectionReason ?? '').isEmpty ? 'Your agency could not accept this document. Replace the file to send it for review again.' : '${c.rejectionReason!.trim().replaceAll(RegExp(r'[.!]+$'), '')}. Replace the file to send it for review again.',
            )
          else if (kind == CredentialChipKind.expired)
            NoticeCard(key: const Key('credential-expired'), icon: Icons.event_busy_rounded, tone: StatusTone.danger, title: 'This document has expired', message: '${expiryLine(c)}. Upload the renewed one.')
          else if (kind == CredentialChipKind.expiring)
            NoticeCard(key: const Key('credential-expiring'), icon: Icons.schedule_rounded, tone: StatusTone.warning, title: 'Expiring soon', message: '${expiryLine(c)}. Upload the renewed one when you have it.')
          else if (kind == CredentialChipKind.verified)
            const NoticeCard(icon: Icons.verified_outlined, tone: StatusTone.success, title: 'Verified', message: 'Your agency has checked this document.')
          else
            const NoticeCard(icon: Icons.hourglass_top_rounded, title: 'Waiting for review', message: 'Your agency has it and will check it soon. Changing it sends it back to the start of the review.'),
          const SizedBox(height: AppSpacing.lg),
          Card(
            margin: EdgeInsets.zero,
            child: Padding(
              padding: const EdgeInsets.all(AppSpacing.lg),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Semantics(header: true, child: Text(c.typeName, style: text.titleMedium)),
                  const SizedBox(height: AppSpacing.md),
                  for (final (label, value) in rows)
                    Padding(
                      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          SizedBox(width: 92, child: Text(label, style: text.bodyMedium?.copyWith(color: t.textMuted))),
                          Expanded(child: Text(value, style: text.bodyMedium)),
                        ],
                      ),
                    ),
                ],
              ),
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          LoadingButton(key: const Key('view-file'), label: 'View file', icon: Icons.visibility_outlined, loading: _opening, onPressed: () => _viewFile(c)),
          const SizedBox(height: AppSpacing.sm),
          OutlinedButton.icon(
            key: const Key('replace-file'),
            onPressed: _deleting ? null : () => _edit(c, replace: true),
            icon: const Icon(Icons.upload_file_rounded),
            label: const Text('Replace file'),
          ),
          const SizedBox(height: AppSpacing.sm),
          OutlinedButton.icon(
            key: const Key('edit-details'),
            onPressed: _deleting ? null : () => _edit(c, replace: false),
            icon: const Icon(Icons.edit_outlined),
            label: const Text('Edit details'),
          ),
          const SizedBox(height: AppSpacing.sm),
          TextButton.icon(
            key: const Key('delete-document'),
            onPressed: _deleting ? null : () => _delete(c),
            style: TextButton.styleFrom(foregroundColor: t.danger),
            icon: const Icon(Icons.delete_outline_rounded),
            label: const Text('Delete'),
          ),
        ],
      ),
    );
  }

  static String _size(int bytes) => bytes >= 1024 * 1024 ? '${(bytes / (1024 * 1024)).toStringAsFixed(1)} MB' : '${(bytes / 1024).ceil().clamp(1, 1 << 30)} KB';
}

/// A full-screen, zoomable view of an image document. The bytes live in memory only.
class _ImageViewer extends StatelessWidget {
  const _ImageViewer({required this.title, required this.bytes});

  final String title;
  final Uint8List bytes;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(title)),
      body: InteractiveViewer(
        maxScale: 6,
        child: Center(
          child: Image.memory(
            bytes,
            semanticLabel: title,
            errorBuilder: (_, _, _) => const EmptyState(icon: Icons.image_not_supported_outlined, title: 'Cannot show this image', message: 'Your phone cannot display this file type here.'),
          ),
        ),
      ),
    );
  }
}
