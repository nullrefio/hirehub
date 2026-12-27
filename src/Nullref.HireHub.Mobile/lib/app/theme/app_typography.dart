import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';

/// The brand type system: Bricolage Grotesque for display and the wordmark, Geist for body text
/// and Geist Mono for small uppercase labels (website: `--mk-font-display`, `--mk-font-body`,
/// `--mk-font-mono`).
///
/// [useGoogleFonts] is switched off by tests (no network); the platform font is used with the
/// same weights and sizes so layouts stay comparable.
class AppFonts {
  const AppFonts();

  /// Global switch; tests set it to false.
  static bool useGoogleFonts = true;

  static const String display = 'Bricolage Grotesque';
  static const String body = 'Geist';
  static const String mono = 'Geist Mono';

  TextStyle _font(String family, TextStyle base) {
    if (!useGoogleFonts) return base.copyWith(fontFamily: family);
    return GoogleFonts.getFont(family, textStyle: base);
  }

  TextStyle displayStyle(TextStyle base) => _font(display, base);
  TextStyle bodyStyle(TextStyle base) => _font(body, base);
  TextStyle monoStyle(TextStyle base) => _font(mono, base);

  /// Material text theme: display and headline roles use the display face, everything else Geist.
  TextTheme textTheme(Color text, Color muted) {
    TextStyle d(double size, FontWeight w, double height, double ls) =>
        displayStyle(TextStyle(fontSize: size, fontWeight: w, height: height, letterSpacing: ls, color: text));
    TextStyle b(double size, FontWeight w, double height, [double ls = 0, Color? color]) =>
        bodyStyle(TextStyle(fontSize: size, fontWeight: w, height: height, letterSpacing: ls, color: color ?? text));
    return TextTheme(
      displayLarge: d(44, FontWeight.w800, 1.04, -1.6),
      displayMedium: d(36, FontWeight.w800, 1.06, -1.2),
      displaySmall: d(30, FontWeight.w800, 1.1, -0.9),
      headlineLarge: d(28, FontWeight.w700, 1.14, -0.7),
      headlineMedium: d(24, FontWeight.w700, 1.18, -0.5),
      headlineSmall: d(20, FontWeight.w700, 1.22, -0.3),
      titleLarge: d(18, FontWeight.w700, 1.25, -0.2),
      titleMedium: b(16, FontWeight.w600, 1.3),
      titleSmall: b(14, FontWeight.w600, 1.3),
      bodyLarge: b(16, FontWeight.w400, 1.5),
      bodyMedium: b(14, FontWeight.w400, 1.5),
      bodySmall: b(12.5, FontWeight.w400, 1.45, 0, muted),
      labelLarge: b(15, FontWeight.w600, 1.2, 0.1),
      labelMedium: b(12.5, FontWeight.w600, 1.2, 0.1),
      labelSmall: b(11, FontWeight.w600, 1.2, 0.2),
    );
  }

  /// The small uppercase mono label used for eyebrows and stage names on the website.
  TextStyle eyebrow(Color color) => monoStyle(
        TextStyle(fontSize: 12, fontWeight: FontWeight.w500, letterSpacing: 1.6, color: color, height: 1.2),
      );
}
