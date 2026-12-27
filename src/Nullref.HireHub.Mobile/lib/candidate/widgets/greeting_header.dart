import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../../core/widgets/state_views.dart';

/// Top card of the candidate Home tab: a greeting with the agency's name and logo.
class CandidateGreeting extends StatelessWidget {
  const CandidateGreeting({super.key, required this.firstName, required this.agencyName, this.logoUrl, this.now});

  final String firstName;
  final String agencyName;
  final String? logoUrl;

  /// For tests and screenshots: the clock the time-of-day greeting reads.
  final DateTime? now;

  String get _hello {
    final hour = (now ?? DateTime.now()).hour;
    final part = hour < 12 ? 'Good morning' : (hour < 18 ? 'Good afternoon' : 'Good evening');
    return firstName.trim().isEmpty ? part : '$part, ${firstName.trim()}';
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    return Semantics(
      container: true,
      label: '$_hello. $agencyName',
      excludeSemantics: true,
      child: Container(
        padding: const EdgeInsets.all(18),
        decoration: BoxDecoration(color: t.band, borderRadius: AppRadius.lgAll, boxShadow: t.shadowMd),
        child: Row(
          children: [
            Avatar(name: agencyName.isEmpty ? 'HireHub' : agencyName, imageUrl: logoUrl, size: 52),
            const SizedBox(width: 14),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(_hello, style: text.titleLarge?.copyWith(color: t.onBand)),
                  const SizedBox(height: 2),
                  Text(agencyName, style: text.bodyMedium?.copyWith(color: t.onBandMuted), maxLines: 1, overflow: TextOverflow.ellipsis),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
