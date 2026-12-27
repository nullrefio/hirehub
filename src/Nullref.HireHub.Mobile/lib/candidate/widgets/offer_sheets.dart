import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../models/candidate_models.dart';

Future<T?> _showSheet<T>(BuildContext context, WidgetBuilder builder) => showModalBottomSheet<T>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (ctx) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(ctx).bottom),
        child: SafeArea(child: SingleChildScrollView(child: builder(ctx))),
      ),
    );

/// The typed-name e-signature: returns the name to sign with, or null when dismissed.
Future<String?> showAcceptOfferSheet(BuildContext context, {required CandidateOffer offer}) =>
    _showSheet<String>(context, (ctx) => _AcceptSheet(offer: offer));

class _AcceptSheet extends StatefulWidget {
  const _AcceptSheet({required this.offer});

  final CandidateOffer offer;

  @override
  State<_AcceptSheet> createState() => _AcceptSheetState();
}

class _AcceptSheetState extends State<_AcceptSheet> {
  final _name = TextEditingController();

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.fromLTRB(AppSpacing.xl, 0, AppSpacing.xl, AppSpacing.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        mainAxisSize: MainAxisSize.min,
        children: [
          Text('Accept this offer', style: text.headlineSmall),
          const SizedBox(height: AppSpacing.sm),
          Text(
            'Type your full legal name to sign. This is your electronic signature on the offer for ${widget.offer.jobTitle} at ${widget.offer.companyName}.',
            style: text.bodyMedium?.copyWith(color: t.textMuted),
          ),
          const SizedBox(height: AppSpacing.lg),
          TextField(
            key: const Key('sign-name'),
            controller: _name,
            autofocus: true,
            textCapitalization: TextCapitalization.words,
            textInputAction: TextInputAction.done,
            autofillHints: const [AutofillHints.name],
            decoration: const InputDecoration(labelText: 'Full legal name'),
            onChanged: (_) => setState(() {}),
            onSubmitted: (_) => _submit(),
          ),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('sign-accept'),
            onPressed: _name.text.trim().length < 2 ? null : _submit,
            child: const Text('Sign and accept'),
          ),
          const SizedBox(height: AppSpacing.xs),
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('Cancel')),
        ],
      ),
    );
  }

  void _submit() {
    final name = _name.text.trim();
    if (name.length >= 2) Navigator.pop(context, name);
  }
}

/// What the person chose in the decline sheet.
class DeclineChoice {
  const DeclineChoice({this.reasonId});

  /// Null when no reason was picked (it is optional).
  final String? reasonId;
}

/// "Decline this offer" with an optional reason; null when dismissed.
Future<DeclineChoice?> showDeclineOfferSheet(BuildContext context, {required CandidateOffer offer}) =>
    _showSheet<DeclineChoice>(context, (ctx) => _DeclineSheet(offer: offer));

class _DeclineSheet extends StatefulWidget {
  const _DeclineSheet({required this.offer});

  final CandidateOffer offer;

  @override
  State<_DeclineSheet> createState() => _DeclineSheetState();
}

class _DeclineSheetState extends State<_DeclineSheet> {
  String? _reason;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.fromLTRB(AppSpacing.xl, 0, AppSpacing.xl, AppSpacing.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        mainAxisSize: MainAxisSize.min,
        children: [
          Text('Decline this offer?', style: text.headlineSmall),
          const SizedBox(height: AppSpacing.sm),
          Text('This tells ${widget.offer.companyName} you are not taking the job. You cannot undo it here.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
          if (widget.offer.declineReasons.isNotEmpty) ...[
            const SizedBox(height: AppSpacing.lg),
            Text('Why? (optional)', style: text.titleSmall),
            RadioGroup<String?>(
              groupValue: _reason,
              onChanged: (v) => setState(() => _reason = v),
              child: Column(
                children: [
                  for (final r in widget.offer.declineReasons)
                    RadioListTile<String?>(
                      key: Key('reason-${r.id}'),
                      contentPadding: EdgeInsets.zero,
                      title: Text(r.name),
                      value: r.id,
                    ),
                ],
              ),
            ),
          ],
          const SizedBox(height: AppSpacing.lg),
          FilledButton(
            key: const Key('decline-confirm'),
            style: FilledButton.styleFrom(backgroundColor: t.danger, foregroundColor: Colors.white),
            onPressed: () => Navigator.pop(context, DeclineChoice(reasonId: _reason)),
            child: const Text('Decline offer'),
          ),
          const SizedBox(height: AppSpacing.xs),
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('Keep my offer')),
        ],
      ),
    );
  }
}
