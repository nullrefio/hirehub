import 'dart:async';

import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../app/routing/routes.dart';
import '../app/theme/app_tokens.dart';
import '../core/api/api_exception.dart';
import '../core/models/auth_models.dart';
import '../core/services/auth_api.dart';
import '../core/session/session_service.dart';
import '../core/widgets/auth_scaffold.dart';
import '../core/widgets/state_views.dart';

/// Candidate sign-in, step 1: find the agency (candidates are scoped to an agency and email).
///
/// With [add] (from the signed-in candidate shell: "Add another agency") the same search runs
/// without signing the current agency out; an agency this phone is already signed in to is marked
/// and opens instead of asking for another email.
class CandidateAgencyScreen extends StatefulWidget {
  const CandidateAgencyScreen({super.key, this.add = false});

  final bool add;

  @override
  State<CandidateAgencyScreen> createState() => _CandidateAgencyScreenState();
}

class _CandidateAgencyScreenState extends State<CandidateAgencyScreen> {
  final _query = TextEditingController();
  Timer? _debounce;
  List<Agency> _results = const [];
  bool _loading = false;
  String? _error;
  int _requestId = 0;

  @override
  void dispose() {
    _debounce?.cancel();
    _query.dispose();
    super.dispose();
  }

  void _onChanged(String value) {
    _debounce?.cancel();
    if (value.trim().length < 2) {
      setState(() {
        _results = const [];
        _error = null;
        _loading = false;
      });
      return;
    }
    _debounce = Timer(const Duration(milliseconds: 300), () => _search(value.trim()));
  }

  Future<void> _search(String q) async {
    final id = ++_requestId;
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final found = await context.read<AuthApi>().searchAgencies(q);
      if (!mounted || id != _requestId) return;
      setState(() => _results = found);
    } on ApiException catch (e) {
      if (!mounted || id != _requestId) return;
      setState(() => _error = e.isNetwork ? e.message : 'Could not search right now. Please try again.');
    } finally {
      if (mounted && id == _requestId) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final typed = _query.text.trim().length >= 2;
    final session = context.watch<SessionService>();
    return AuthScaffold(
      showBack: widget.add,
      showSwitch: !widget.add,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const SizedBox(height: 12),
          Text(widget.add ? 'Add another agency' : 'Find your agency', style: text.headlineMedium),
          const SizedBox(height: 8),
          Text(
            widget.add
                ? 'You stay signed in to your other agencies. Search for the agency or hospital, and we will email you a sign-in link.'
                : 'Search for the agency or hospital that is hiring you. We will email you a sign-in link.',
            style: text.bodyLarge?.copyWith(color: t.textMuted),
          ),
          const SizedBox(height: 24),
          TextField(
            key: const Key('agency-search'),
            controller: _query,
            onChanged: _onChanged,
            textInputAction: TextInputAction.search,
            decoration: InputDecoration(
              labelText: 'Agency name',
              prefixIcon: const Icon(Icons.search_rounded),
              suffixIcon: _loading
                  ? const Padding(
                      padding: EdgeInsets.all(14),
                      child: SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.4)),
                    )
                  : null,
            ),
          ),
          const SizedBox(height: 16),
          if (_error != null)
            Text(_error!, style: text.bodyMedium?.copyWith(color: t.danger))
          else if (!typed)
            Text('Type at least two letters.', style: text.bodySmall?.copyWith(color: t.textFaint))
          else if (!_loading && _results.isEmpty)
            Text('No agency found. Check the spelling, or ask your recruiter for the link.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
          for (final agency in _results) ...[
            _AgencyTile(
              agency: agency,
              signedIn: widget.add && session.hasCandidateFor(agency.slug),
              onTap: () async {
                if (widget.add && session.hasCandidateFor(agency.slug)) {
                  await session.switchCandidateAgency(agency.slug);
                  if (context.mounted) context.go(Routes.home);
                  return;
                }
                context.push(Routes.candidateEmailFor(slug: agency.slug, name: agency.name, add: widget.add));
              },
            ),
            const SizedBox(height: 10),
          ],
        ],
      ),
    );
  }
}

class _AgencyTile extends StatelessWidget {
  const _AgencyTile({required this.agency, required this.onTap, this.signedIn = false});

  final Agency agency;
  final VoidCallback onTap;
  final bool signedIn;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Material(
      color: t.surface,
      borderRadius: AppRadius.lgAll,
      child: InkWell(
        borderRadius: AppRadius.lgAll,
        onTap: onTap,
        child: Container(
          constraints: const BoxConstraints(minHeight: 68),
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
          decoration: BoxDecoration(borderRadius: AppRadius.lgAll, border: Border.all(color: t.border)),
          child: Row(
            children: [
              Avatar(name: agency.name, imageUrl: agency.logoUrl),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(agency.name, style: Theme.of(context).textTheme.titleMedium),
                    if (signedIn) Text('Already signed in. Tap to switch.', style: Theme.of(context).textTheme.bodySmall?.copyWith(color: t.textMuted)),
                  ],
                ),
              ),
              Icon(signedIn ? Icons.check_circle_rounded : Icons.chevron_right_rounded, color: signedIn ? t.success : t.textFaint),
            ],
          ),
        ),
      ),
    );
  }
}
