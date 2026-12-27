import 'package:flutter/material.dart';
import 'package:flutter_svg/flutter_svg.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/app_typography.dart';

/// The HireHub "Pipeline H" mark: the website's real SVG (`assets/brand/hirehub-mark.svg`, copied
/// from `Nullref.HireHub.Website/public/brand`). Fixed brand colours in both themes.
class BrandMark extends StatelessWidget {
  const BrandMark({super.key, this.size = 32});

  final double size;

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: SvgPicture.asset('assets/brand/hirehub-mark.svg', width: size, height: size),
    );
  }
}

/// Mark plus the "HireHub" wordmark in Bricolage Grotesque, as in the website header.
class BrandLogo extends StatelessWidget {
  const BrandLogo({super.key, this.markSize = 36, this.fontSize});

  final double markSize;
  final double? fontSize;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final style = AppFonts().displayStyle(
      TextStyle(
        fontSize: fontSize ?? markSize * 0.72,
        fontWeight: FontWeight.w800,
        letterSpacing: -0.6,
        color: t.text,
        height: 1,
      ),
    );
    return Semantics(
      label: 'HireHub',
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          BrandMark(size: markSize),
          SizedBox(width: markSize * 0.3),
          ExcludeSemantics(child: Text('HireHub', style: style)),
        ],
      ),
    );
  }
}
