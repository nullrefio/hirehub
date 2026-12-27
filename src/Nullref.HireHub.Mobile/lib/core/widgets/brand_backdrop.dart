import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';

/// The website hero's backdrop: a soft violet glow in the top corner over a faint dot grid
/// (`--mk-hero-glow`, `--mk-dot`). Purely decorative.
class BrandBackdrop extends StatelessWidget {
  const BrandBackdrop({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Stack(
      fit: StackFit.expand,
      children: [
        ColoredBox(color: t.bg),
        ExcludeSemantics(
          child: CustomPaint(
            painter: _BackdropPainter(
              glow: t.primary.withValues(alpha: t.isDark ? 0.16 : 0.12),
              dot: t.isDark ? const Color(0xFF2B303C) : const Color(0xFFD9DBE8),
            ),
          ),
        ),
        child,
      ],
    );
  }
}

class _BackdropPainter extends CustomPainter {
  const _BackdropPainter({required this.glow, required this.dot});

  final Color glow;
  final Color dot;

  @override
  void paint(Canvas canvas, Size size) {
    final dots = Paint()..color = dot;
    for (var y = 14.0; y < size.height; y += 28) {
      for (var x = 14.0; x < size.width; x += 28) {
        canvas.drawCircle(Offset(x, y), 1, dots);
      }
    }
    final center = Offset(size.width * 0.12, -size.height * 0.02);
    final radius = size.shortestSide * 1.1;
    canvas.drawCircle(
      center,
      radius,
      Paint()
        ..shader = RadialGradient(colors: [glow, glow.withValues(alpha: 0)]).createShader(Rect.fromCircle(center: center, radius: radius)),
    );
  }

  @override
  bool shouldRepaint(_BackdropPainter old) => old.glow != glow || old.dot != dot;
}
