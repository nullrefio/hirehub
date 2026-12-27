import 'package:flutter/material.dart';

import '../core/widgets/brand_backdrop.dart';
import '../core/widgets/brand_logo.dart';

/// Shown for the moment between launch and the first route decision (it matches the native
/// splash: brand mark on the brand canvas).
class SplashScreen extends StatelessWidget {
  const SplashScreen({super.key});

  @override
  Widget build(BuildContext context) {
    return const Scaffold(
      body: BrandBackdrop(child: Center(child: BrandMark(size: 96))),
    );
  }
}
