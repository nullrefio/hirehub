import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/session/session_service.dart';

/// Keys its child by the active agency, so every tab loads its data again (and forgets the other
/// agency's data) when the candidate switches agency. A screen that is not under this keeps no
/// state of an agency it should not show: switching also returns to Home and closes details.
class AgencyScope extends StatelessWidget {
  const AgencyScope({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final slug = context.select<SessionService, String?>((s) => s.candidate?.tenantSlug);
    return KeyedSubtree(key: ValueKey<String?>(slug), child: child);
  }
}
