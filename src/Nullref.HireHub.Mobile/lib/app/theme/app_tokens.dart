import 'package:flutter/material.dart';

/// Radii shared with the website's brand layer (`--radius-sm/md/lg` on `app-marketing-layout`).
abstract final class AppRadius {
  static const double sm = 10;
  static const double md = 12;
  static const double lg = 18;
  static const double pill = 999;

  static BorderRadius get smAll => BorderRadius.circular(sm);
  static BorderRadius get mdAll => BorderRadius.circular(md);
  static BorderRadius get lgAll => BorderRadius.circular(lg);
}

/// Spacing scale (4pt grid). Screens use these instead of raw numbers.
abstract final class AppSpacing {
  static const double xs = 4;
  static const double sm = 8;
  static const double md = 12;
  static const double lg = 16;
  static const double xl = 24;
  static const double xxl = 32;
  static const double xxxl = 48;

  /// Side gutter of every screen (the website uses 16px on phones too).
  static const double gutter = 16;

  /// Minimum tappable size (Material and HIG both ask for 44 to 48).
  static const double touchTarget = 48;
}

/// Brand constants that do not change with the theme (the mark never recolours).
abstract final class BrandColors {
  static const Color violet = Color(0xFF6252F0);
  static const Color violetLight = Color(0xFFA89EFF);
  static const Color mint = Color(0xFF3EE0A1);
  static const Color amber = Color(0xFFFFB547);
  static const Color ink = Color(0xFF0B0D12);
}

/// The eight board-card colour keys of the web app (`--board-color-*`), used for stage chips.
enum BoardColor { violet, cyan, blue, slate, amber, teal, rose, green }

/// Semantic colour tokens of the HireHub brand, extracted from the website (`styles.scss` and the
/// `app-marketing-layout` block of `styles/_marketing.scss`), one set per brightness.
///
/// Widgets read these through `context.tokens` and never use raw hex values, so light and dark
/// share one set of component code (the same rule the website follows with its CSS variables).
@immutable
class AppTokens extends ThemeExtension<AppTokens> {
  const AppTokens({
    required this.brightness,
    required this.bg,
    required this.bgElevated,
    required this.surface,
    required this.surfaceHover,
    required this.border,
    required this.borderStrong,
    required this.text,
    required this.textMuted,
    required this.textFaint,
    required this.primary,
    required this.primaryHover,
    required this.primarySoft,
    required this.onPrimary,
    required this.accent,
    required this.mint,
    required this.onMint,
    required this.success,
    required this.successSoft,
    required this.warning,
    required this.warningSoft,
    required this.danger,
    required this.dangerSoft,
    required this.band,
    required this.onBand,
    required this.onBandMuted,
    required this.shadowSm,
    required this.shadowMd,
    required this.shadowLg,
    required this.board,
  });

  final Brightness brightness;

  // Canvas and surfaces. Canvas and cards differ in value so cards read as cards.
  final Color bg;
  final Color bgElevated;
  final Color surface;
  final Color surfaceHover;
  final Color border;
  final Color borderStrong;

  // Text.
  final Color text;
  final Color textMuted;
  final Color textFaint;

  // Brand.
  final Color primary;
  final Color primaryHover;
  final Color primarySoft;
  final Color onPrimary;

  /// Link, eyebrow and focus colour (violet-dark on light, light violet on dark).
  final Color accent;
  final Color mint;
  final Color onMint;

  // Status.
  final Color success;
  final Color successSoft;
  final Color warning;
  final Color warningSoft;
  final Color danger;
  final Color dangerSoft;

  /// The deep violet "band" the website uses for call-to-action blocks.
  final Color band;
  final Color onBand;
  final Color onBandMuted;

  final List<BoxShadow> shadowSm;
  final List<BoxShadow> shadowMd;
  final List<BoxShadow> shadowLg;

  /// Board palette by key (stage and job colours).
  final Map<BoardColor, Color> board;

  bool get isDark => brightness == Brightness.dark;

  static const AppTokens light = AppTokens(
    brightness: Brightness.light,
    bg: Color(0xFFF7F7FB),
    bgElevated: Color(0xFFEFEFF7),
    surface: Color(0xFFFFFFFF),
    surfaceHover: Color(0xFFF9F9FD),
    border: Color(0xFFE2E3EE),
    borderStrong: Color(0xFFCDD0E2),
    text: Color(0xFF0B0D12),
    textMuted: Color(0xFF545A6E),
    textFaint: Color(0xFF7F86A0),
    primary: Color(0xFF6252F0),
    primaryHover: Color(0xFF5243DE),
    primarySoft: Color(0xFFEEECFE),
    onPrimary: Color(0xFFFFFFFF),
    accent: Color(0xFF5040D8),
    mint: Color(0xFF3EE0A1),
    onMint: Color(0xFF0B0D12),
    // The website uses #08885B; a touch darker here so 12px chip text reaches 4.5:1 on the soft green.
    success: Color(0xFF07795A),
    successSoft: Color(0xFFDDF6EA),
    warning: Color(0xFF9A5A00),
    warningSoft: Color(0xFFFFF0D6),
    danger: Color(0xFFC0303C),
    dangerSoft: Color(0xFFFDE6E8),
    band: Color(0xFF1B1640),
    onBand: Color(0xFFFFFFFF),
    onBandMuted: Color(0xB8FFFFFF),
    shadowSm: [BoxShadow(color: Color(0x0D14143C), blurRadius: 2, offset: Offset(0, 1))],
    shadowMd: [BoxShadow(color: Color(0x1A281E78), blurRadius: 24, offset: Offset(0, 8))],
    shadowLg: [BoxShadow(color: Color(0x24281E78), blurRadius: 60, offset: Offset(0, 24))],
    board: {
      BoardColor.violet: Color(0xFF7C3AED),
      BoardColor.cyan: Color(0xFF0891B2),
      BoardColor.blue: Color(0xFF2563EB),
      BoardColor.slate: Color(0xFF64748B),
      BoardColor.amber: Color(0xFFD97706),
      BoardColor.teal: Color(0xFF0D9488),
      BoardColor.rose: Color(0xFFE11D48),
      BoardColor.green: Color(0xFF16A34A),
    },
  );

  static const AppTokens dark = AppTokens(
    brightness: Brightness.dark,
    bg: Color(0xFF1E222B),
    bgElevated: Color(0xFF252A35),
    surface: Color(0xFF292E3A),
    surfaceHover: Color(0xFF323848),
    border: Color(0xFF3E4556),
    borderStrong: Color(0xFF515A70),
    text: Color(0xFFF7F8FC),
    textMuted: Color(0xFFBAC0D0),
    textFaint: Color(0xFF9BA2B6),
    primary: Color(0xFF6556F7),
    primaryHover: Color(0xFF7A6CFF),
    primarySoft: Color(0xFF383273),
    onPrimary: Color(0xFFFFFFFF),
    accent: Color(0xFFB8AFFF),
    mint: Color(0xFF4DEBAF),
    onMint: Color(0xFF0B0D12),
    success: Color(0xFF4DEBAF),
    successSoft: Color(0x244DEBAF),
    warning: Color(0xFFFFB547),
    warningSoft: Color(0x1FFFB547),
    danger: Color(0xFFFF8A94),
    dangerSoft: Color(0x1FFF8A94),
    band: Color(0xFF2A2470),
    onBand: Color(0xFFFFFFFF),
    onBandMuted: Color(0xD1FFFFFF),
    shadowSm: [BoxShadow(color: Color(0x66000000), blurRadius: 2, offset: Offset(0, 1))],
    shadowMd: [BoxShadow(color: Color(0x73000000), blurRadius: 30, offset: Offset(0, 10))],
    shadowLg: [BoxShadow(color: Color(0x80000000), blurRadius: 80, offset: Offset(0, 40))],
    board: {
      BoardColor.violet: Color(0xFFA78BFA),
      BoardColor.cyan: Color(0xFF22D3EE),
      BoardColor.blue: Color(0xFF60A5FA),
      BoardColor.slate: Color(0xFF94A3B8),
      BoardColor.amber: Color(0xFFFBBF24),
      BoardColor.teal: Color(0xFF2DD4BF),
      BoardColor.rose: Color(0xFFFB7185),
      BoardColor.green: Color(0xFF4ADE80),
    },
  );

  /// Every colour token by name, so a test can assert both themes define the same set.
  Map<String, Color> get colors => {
        'bg': bg,
        'bgElevated': bgElevated,
        'surface': surface,
        'surfaceHover': surfaceHover,
        'border': border,
        'borderStrong': borderStrong,
        'text': text,
        'textMuted': textMuted,
        'textFaint': textFaint,
        'primary': primary,
        'primaryHover': primaryHover,
        'primarySoft': primarySoft,
        'onPrimary': onPrimary,
        'accent': accent,
        'mint': mint,
        'onMint': onMint,
        'success': success,
        'successSoft': successSoft,
        'warning': warning,
        'warningSoft': warningSoft,
        'danger': danger,
        'dangerSoft': dangerSoft,
        'band': band,
        'onBand': onBand,
        'onBandMuted': onBandMuted,
      };

  @override
  AppTokens copyWith({Brightness? brightness}) => AppTokens(
        brightness: brightness ?? this.brightness,
        bg: bg,
        bgElevated: bgElevated,
        surface: surface,
        surfaceHover: surfaceHover,
        border: border,
        borderStrong: borderStrong,
        text: text,
        textMuted: textMuted,
        textFaint: textFaint,
        primary: primary,
        primaryHover: primaryHover,
        primarySoft: primarySoft,
        onPrimary: onPrimary,
        accent: accent,
        mint: mint,
        onMint: onMint,
        success: success,
        successSoft: successSoft,
        warning: warning,
        warningSoft: warningSoft,
        danger: danger,
        dangerSoft: dangerSoft,
        band: band,
        onBand: onBand,
        onBandMuted: onBandMuted,
        shadowSm: shadowSm,
        shadowMd: shadowMd,
        shadowLg: shadowLg,
        board: board,
      );

  @override
  AppTokens lerp(ThemeExtension<AppTokens>? other, double t) {
    if (other is! AppTokens) return this;
    // The two sets are only ever switched, not tweened token by token; snapping at the midpoint
    // keeps the animation cheap and the colours always valid.
    return t < 0.5 ? this : other;
  }
}

extension AppTokensContext on BuildContext {
  /// The brand tokens of the active theme.
  AppTokens get tokens => Theme.of(this).extension<AppTokens>() ?? AppTokens.light;
}
