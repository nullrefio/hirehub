import 'package:flutter/material.dart';

import 'brand_logo.dart';

/// App bar with the brand mark at the leading edge and the screen title (used by every tab).
class HireHubAppBar extends StatelessWidget implements PreferredSizeWidget {
  const HireHubAppBar({super.key, required this.title, this.actions});

  final String title;
  final List<Widget>? actions;

  @override
  Size get preferredSize => const Size.fromHeight(kToolbarHeight);

  @override
  Widget build(BuildContext context) {
    return AppBar(
      automaticallyImplyLeading: false,
      titleSpacing: 16,
      title: Row(
        children: [
          const BrandMark(size: 28),
          const SizedBox(width: 12),
          Expanded(child: Text(title, overflow: TextOverflow.ellipsis)),
        ],
      ),
      actions: actions,
    );
  }
}
