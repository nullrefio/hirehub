import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/state_views.dart';
import '../models/credential_models.dart';
import '../services/credential_api.dart';
import '../services/credentials_controller.dart';
import '../services/load_controller.dart';
import '../widgets/candidate_widgets.dart';
import '../widgets/credential_widgets.dart';

/// Candidate "Documents" tab: the wallet of licences, certifications and health records, with the
/// ones that need the person first (rejected, expired, expiring) and a button to add one.
class CandidateDocumentsScreen extends StatefulWidget {
  const CandidateDocumentsScreen({super.key});

  @override
  State<CandidateDocumentsScreen> createState() => _CandidateDocumentsScreenState();
}

class _CandidateDocumentsScreenState extends State<CandidateDocumentsScreen> {
  late final LoadController<List<Credential>> _controller = LoadController(context.read<CredentialApi>().credentials)..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _add() async {
    final saved = await context.push<Credential>(Routes.documentNew);
    if (!mounted) return;
    await _controller.load();
    if (saved != null && mounted) showInfo(context, 'Added ${saved.typeName}. We will tell you when it has been reviewed.');
  }

  Future<void> _open(Credential c) async {
    await context.push<void>(Routes.document(c.id));
    if (mounted) await _controller.load();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: const HireHubAppBar(title: 'Documents'),
      floatingActionButton: FloatingActionButton.extended(
        key: const Key('add-document'),
        // Flat and bordered like the cards, so it reads the same with or without shadows.
        elevation: 0,
        focusElevation: 0,
        hoverElevation: 0,
        highlightElevation: 0,
        shape: StadiumBorder(side: BorderSide(color: context.tokens.borderStrong)),
        onPressed: _add,
        icon: const Icon(Icons.add_rounded),
        label: const Text('Add document'),
      ),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const SkeletonList(count: 4);
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not load your documents.', onRetry: _controller.load);
            case LoadStatus.ready:
              final items = orderedCredentials(_controller.data!);
              if (items.isEmpty) {
                return RefreshIndicator(
                  onRefresh: _controller.load,
                  child: ListView(
                    physics: const AlwaysScrollableScrollPhysics(),
                    children: [
                      SizedBox(
                        height: 460,
                        child: EmptyState(
                          icon: Icons.badge_outlined,
                          title: 'Keep your documents in one place',
                          message: 'Add your licence, certifications and health records once. Your agency reviews them and we remind you before they expire.',
                          actionLabel: 'Add your first document',
                          onAction: _add,
                        ),
                      ),
                    ],
                  ),
                );
              }
              final attention = items.where((c) => c.needsAttention).toList();
              final rest = items.where((c) => !c.needsAttention).toList();
              return RefreshIndicator(
                onRefresh: _controller.load,
                child: ListView(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, 96),
                  children: [
                    if (_controller.refreshError != null) ...[const RefreshFailedHint(), const SizedBox(height: AppSpacing.sm)],
                    if (attention.isNotEmpty) ...[
                      SectionTitle('Needs your attention (${attention.length})'),
                      for (final c in attention) ...[CredentialCard(credential: c, onTap: () => _open(c)), const SizedBox(height: AppSpacing.sm)],
                    ],
                    if (rest.isNotEmpty) ...[
                      SectionTitle(attention.isEmpty ? 'Your documents' : 'Other documents'),
                      for (final c in rest) ...[CredentialCard(credential: c, onTap: () => _open(c)), const SizedBox(height: AppSpacing.sm)],
                    ],
                  ],
                ),
              );
          }
        },
      ),
    );
  }
}
