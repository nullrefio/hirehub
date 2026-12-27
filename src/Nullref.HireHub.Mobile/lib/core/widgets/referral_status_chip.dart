import 'package:flutter/material.dart';

import '../../app/theme/status_tones.dart';
import '../models/referral_models.dart';
import 'status_chip.dart';

/// The colour of a referral status: brand while it is moving, mint once hired, quiet when nothing happened.
StatusTone referralTone(ReferralStatus status) => switch (status) {
      ReferralStatus.created => StatusTone.neutral,
      ReferralStatus.opened => StatusTone.brand,
      ReferralStatus.applied => StatusTone.warning,
      ReferralStatus.hired => StatusTone.hired,
      ReferralStatus.expired => StatusTone.neutral,
      ReferralStatus.unknown => StatusTone.neutral,
    };

IconData referralIcon(ReferralStatus status) => switch (status) {
      ReferralStatus.created => Icons.link_rounded,
      ReferralStatus.opened => Icons.visibility_outlined,
      ReferralStatus.applied => Icons.how_to_reg_outlined,
      ReferralStatus.hired => Icons.verified_outlined,
      ReferralStatus.expired => Icons.timer_off_outlined,
      ReferralStatus.unknown => Icons.help_outline_rounded,
    };

/// A status chip for a referral (an icon as well as colour, so it never relies on colour alone).
class ReferralStatusChip extends StatelessWidget {
  const ReferralStatusChip({super.key, required this.status});

  final ReferralStatus status;

  @override
  Widget build(BuildContext context) => StatusChip(label: status.label, tone: referralTone(status), icon: referralIcon(status));
}
