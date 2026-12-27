import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../app/routing/routes.dart';
import 'brand_backdrop.dart';
import 'brand_logo.dart';

/// Frame of every pre-sign-in screen: brand backdrop, logo, an optional back arrow and the small
/// "Switch" link back to the welcome screen (MOBILE-APP-PLAN.md 3.1).
class AuthScaffold extends StatelessWidget {
  const AuthScaffold({super.key, required this.child, this.showSwitch = true, this.showBack = false});

  final Widget child;
  final bool showSwitch;
  final bool showBack;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: BrandBackdrop(
        child: SafeArea(
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 480),
              child: Column(
                children: [
                  Padding(
                    padding: const EdgeInsets.fromLTRB(8, 8, 8, 0),
                    child: Row(
                      children: [
                        if (showBack)
                          IconButton(
                            tooltip: 'Back',
                            icon: const Icon(Icons.arrow_back_rounded),
                            onPressed: () => context.canPop() ? context.pop() : context.go(Routes.welcome),
                          )
                        else
                          const SizedBox(width: 8),
                        Flexible(child: FittedBox(fit: BoxFit.scaleDown, alignment: Alignment.centerLeft, child: BrandLogo(markSize: 32))),
                        const Spacer(),
                        if (showSwitch)
                          TextButton.icon(
                            onPressed: () => context.go(Routes.welcome),
                            icon: const Icon(Icons.swap_horiz_rounded, size: 20),
                            label: const Text('Switch'),
                          ),
                      ],
                    ),
                  ),
                  Expanded(
                    child: SingleChildScrollView(
                      padding: const EdgeInsets.fromLTRB(AppGutter.value, 24, AppGutter.value, 24),
                      keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
                      child: child,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

abstract final class AppGutter {
  static const double value = 20;
}
