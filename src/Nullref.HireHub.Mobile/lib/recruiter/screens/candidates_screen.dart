import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/session/session_service.dart';
import '../../core/version/version_gate.dart';
import '../../core/widgets/app_bar.dart';
import '../../core/widgets/state_views.dart';
import '../../core/widgets/status_chip.dart';
import '../models/recruiter_models.dart';
import '../services/candidates_controller.dart';
import '../services/load_status.dart';
import '../services/permissions.dart';
import '../services/recently_viewed.dart';
import '../services/recruiter_api.dart';

/// Recruiter "Candidates" tab: search by name, email, phone or tag (debounced), 25 a page, with
/// "recently viewed" candidates above the list while the search box is empty.
class RecruiterCandidatesScreen extends StatefulWidget {
  const RecruiterCandidatesScreen({super.key});

  @override
  State<RecruiterCandidatesScreen> createState() => _RecruiterCandidatesScreenState();
}

class _RecruiterCandidatesScreenState extends State<RecruiterCandidatesScreen> {
  late final CandidatesController _controller = CandidatesController(api: context.read<RecruiterApi>())..load();
  final _search = TextEditingController();

  @override
  void dispose() {
    _controller.dispose();
    _search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: HireHubAppBar(
        title: 'Candidates',
        actions: [
          if (canScanBadges(context.read<SessionService>().staff?.profile) && context.select<VersionGate, bool>((g) => g.featureEnabled('BadgeScan')))
            IconButton(
              key: const Key('scan-badge'),
              tooltip: 'Scan badge',
              style: IconButton.styleFrom(foregroundColor: Theme.of(context).colorScheme.primary),
              onPressed: () async {
                await context.push<void>(Routes.scanBadge());
                if (mounted) await _controller.load();
              },
              icon: const Icon(Icons.qr_code_scanner_rounded),
            ),
          if (canCaptureCandidates(context.read<SessionService>().staff?.profile) && context.select<VersionGate, bool>((g) => g.featureEnabled('EventCapture')))
            TextButton.icon(
              key: const Key('capture-cv'),
              onPressed: () async {
                await context.push<void>(Routes.captureCv);
                if (mounted) await _controller.load();
              },
              icon: const Icon(Icons.document_scanner_outlined, size: 18),
              label: const Text('Capture CV'),
            ),
          const SizedBox(width: AppSpacing.sm),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.xs, AppSpacing.gutter, AppSpacing.sm),
            child: TextField(
              key: const Key('candidate-search'),
              controller: _search,
              textInputAction: TextInputAction.search,
              onChanged: (v) {
                _controller.onQueryChanged(v);
                setState(() {});
              },
              onSubmitted: (v) {
                _controller.onQueryChanged(v);
                _controller.load();
              },
              decoration: InputDecoration(
                hintText: 'Name, email, phone or tag',
                prefixIcon: const Icon(Icons.search_rounded),
                suffixIcon: _search.text.isEmpty
                    ? null
                    : IconButton(
                        tooltip: 'Clear search',
                        icon: const Icon(Icons.close_rounded),
                        onPressed: () {
                          _search.clear();
                          _controller.onQueryChanged('');
                          setState(() {});
                        },
                      ),
              ),
            ),
          ),
          Expanded(child: _Results(controller: _controller)),
        ],
      ),
    );
  }
}

class _Results extends StatelessWidget {
  const _Results({required this.controller});

  final CandidatesController controller;

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: Listenable.merge([controller, context.watch<RecentlyViewedCandidates>()]),
      builder: (context, _) {
        final recents = context.read<RecentlyViewedCandidates>().items;
        if (controller.status == LoadStatus.loading && controller.items.isEmpty) return const SkeletonList(count: 6);
        if (controller.status == LoadStatus.error && controller.items.isEmpty) {
          return ErrorState(message: controller.error ?? 'We could not search candidates.', onRetry: controller.load);
        }
        final showRecents = !controller.isSearching && recents.isNotEmpty;
        if (controller.items.isEmpty && !showRecents) {
          return EmptyState(
            icon: Icons.groups_rounded,
            title: controller.isSearching ? 'No candidates found' : 'No candidates yet',
            message: controller.isSearching
                ? 'Nobody matches "${controller.query}". Try a name, an email, a phone number or a tag.'
                : 'Candidates who apply or that you add will show up here.',
          );
        }
        return RefreshIndicator(
          onRefresh: controller.load,
          child: ListView(
            key: const Key('candidate-list'),
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, 0, AppSpacing.gutter, AppSpacing.xxl),
            children: [
              if (showRecents) ...[
                const _SectionLabel('Recently viewed'),
                SizedBox(
                  height: 56,
                  child: ListView.separated(
                    key: const Key('recent-list'),
                    scrollDirection: Axis.horizontal,
                    itemCount: recents.length,
                    separatorBuilder: (_, _) => const SizedBox(width: AppSpacing.sm),
                    itemBuilder: (context, i) => ActionChip(
                      key: Key('recent-${recents[i].id}'),
                      avatar: Avatar(name: recents[i].name, size: 28),
                      label: Text(recents[i].name),
                      onPressed: () => context.push(Routes.candidateCard(recents[i].id)),
                    ),
                  ),
                ),
                const _SectionLabel('All candidates'),
              ],
              for (final c in controller.items) ...[
                _CandidateTile(item: c),
                const SizedBox(height: AppSpacing.sm),
              ],
              if (controller.hasMore)
                Builder(builder: (context) {
                  WidgetsBinding.instance.addPostFrameCallback((_) => controller.loadMore());
                  return const Padding(padding: EdgeInsets.all(AppSpacing.lg), child: Center(child: CircularProgressIndicator()));
                }),
            ],
          ),
        );
      },
    );
  }
}

class _SectionLabel extends StatelessWidget {
  const _SectionLabel(this.label);

  final String label;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Padding(
      padding: const EdgeInsets.only(top: AppSpacing.sm, bottom: AppSpacing.sm),
      child: Semantics(header: true, child: Text(label.toUpperCase(), style: Theme.of(context).textTheme.labelSmall?.copyWith(color: t.textFaint, letterSpacing: 1.2))),
    );
  }
}

class _CandidateTile extends StatelessWidget {
  const _CandidateTile({required this.item});

  final CandidateListItem item;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        key: Key('candidate-${item.id}'),
        onTap: () => context.push(Routes.candidateCard(item.id)),
        child: Semantics(
          button: true,
          label: '${item.fullName}${item.applications.isEmpty ? '' : ', ${item.applications.first.jobTitle}, ${item.applications.first.stageName}'}',
          excludeSemantics: true,
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Row(
              children: [
                Avatar(name: item.fullName, size: 44),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(item.fullName, style: text.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis),
                      if (item.email != null) Text(item.email!, style: text.bodySmall?.copyWith(color: t.textMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                      if (item.applications.isNotEmpty || item.tags.isNotEmpty) ...[
                        const SizedBox(height: 6),
                        Wrap(
                          spacing: 6,
                          runSpacing: 4,
                          children: [
                            for (final a in item.applications.take(2)) StatusChip(label: '${a.jobTitle} · ${a.stageName}', tone: a.stageKind == StageKind.hired ? StatusTone.hired : StatusTone.brand),
                            for (final tag in item.tags.take(2)) StatusChip(label: tag, tone: StatusTone.neutral),
                          ],
                        ),
                      ],
                    ],
                  ),
                ),
                Icon(Icons.chevron_right_rounded, color: t.textFaint),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
