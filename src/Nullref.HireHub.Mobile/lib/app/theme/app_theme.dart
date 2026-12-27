import 'package:flutter/material.dart';

import 'app_tokens.dart';
import 'app_typography.dart';

/// Builds the Material 3 [ThemeData] of both brightnesses from [AppTokens].
abstract final class AppTheme {
  static ThemeData light({bool useGoogleFonts = true}) =>
      _build(AppTokens.light, AppFonts());

  static ThemeData dark({bool useGoogleFonts = true}) =>
      _build(AppTokens.dark, AppFonts());

  static ColorScheme colorScheme(AppTokens t) {
    return ColorScheme(
      brightness: t.brightness,
      primary: t.primary,
      onPrimary: t.onPrimary,
      primaryContainer: t.primarySoft,
      onPrimaryContainer: t.accent,
      secondary: t.mint,
      onSecondary: t.onMint,
      secondaryContainer: t.successSoft,
      onSecondaryContainer: t.success,
      tertiary: BrandColors.amber,
      onTertiary: BrandColors.ink,
      tertiaryContainer: t.warningSoft,
      onTertiaryContainer: t.warning,
      error: t.danger,
      onError: t.isDark ? BrandColors.ink : Colors.white,
      errorContainer: t.dangerSoft,
      onErrorContainer: t.danger,
      surface: t.surface,
      onSurface: t.text,
      onSurfaceVariant: t.textMuted,
      surfaceDim: t.bg,
      surfaceBright: t.surface,
      surfaceContainerLowest: t.bg,
      surfaceContainerLow: t.bgElevated,
      surfaceContainer: t.surface,
      surfaceContainerHigh: t.surfaceHover,
      surfaceContainerHighest: t.bgElevated,
      outline: t.borderStrong,
      outlineVariant: t.border,
      shadow: Colors.black,
      scrim: Colors.black,
      inverseSurface: t.isDark ? t.text : BrandColors.ink,
      onInverseSurface: t.isDark ? BrandColors.ink : Colors.white,
      inversePrimary: t.accent,
      surfaceTint: Colors.transparent,
    );
  }

  static ThemeData _build(AppTokens t, AppFonts fonts) {
    final scheme = colorScheme(t);
    final text = fonts.textTheme(t.text, t.textMuted);
    final inputBorder = OutlineInputBorder(
      borderRadius: AppRadius.mdAll,
      borderSide: BorderSide(color: t.borderStrong),
    );

    return ThemeData(
      useMaterial3: true,
      brightness: t.brightness,
      colorScheme: scheme,
      extensions: [t],
      scaffoldBackgroundColor: t.bg,
      canvasColor: t.bg,
      textTheme: text,
      primaryTextTheme: text,
      splashFactory: InkSparkle.splashFactory,
      visualDensity: VisualDensity.standard,
      dividerTheme: DividerThemeData(color: t.border, thickness: 1, space: 1),
      appBarTheme: AppBarTheme(
        backgroundColor: t.bg,
        foregroundColor: t.text,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        scrolledUnderElevation: 0,
        centerTitle: false,
        titleTextStyle: text.titleLarge,
        iconTheme: IconThemeData(color: t.text),
      ),
      cardTheme: CardThemeData(
        color: t.surface,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: AppRadius.lgAll,
          side: BorderSide(color: t.border),
        ),
      ),
      listTileTheme: ListTileThemeData(
        iconColor: t.textMuted,
        textColor: t.text,
        minVerticalPadding: 10,
        contentPadding: const EdgeInsets.symmetric(horizontal: AppSpacing.lg),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: t.primary,
          foregroundColor: t.onPrimary,
          disabledBackgroundColor: t.border,
          disabledForegroundColor: t.textFaint,
          minimumSize: const Size(64, AppSpacing.touchTarget + 4),
          padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 14),
          shape: RoundedRectangleBorder(borderRadius: AppRadius.mdAll),
          textStyle: text.labelLarge,
          elevation: 0,
        ),
      ),
      elevatedButtonTheme: ElevatedButtonThemeData(
        style: ElevatedButton.styleFrom(
          backgroundColor: t.mint,
          foregroundColor: t.onMint,
          minimumSize: const Size(64, AppSpacing.touchTarget + 4),
          shape: RoundedRectangleBorder(borderRadius: AppRadius.mdAll),
          textStyle: text.labelLarge,
          elevation: 0,
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          foregroundColor: t.text,
          minimumSize: const Size(64, AppSpacing.touchTarget + 4),
          padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 14),
          side: BorderSide(color: t.borderStrong),
          shape: RoundedRectangleBorder(borderRadius: AppRadius.mdAll),
          textStyle: text.labelLarge,
        ),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(
          foregroundColor: t.accent,
          minimumSize: const Size(64, AppSpacing.touchTarget),
          shape: RoundedRectangleBorder(borderRadius: AppRadius.mdAll),
          textStyle: text.labelLarge,
        ),
      ),
      iconButtonTheme: IconButtonThemeData(
        style: IconButton.styleFrom(
          foregroundColor: t.text,
          minimumSize: const Size(AppSpacing.touchTarget, AppSpacing.touchTarget),
        ),
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: t.surface,
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 16),
        border: inputBorder,
        enabledBorder: inputBorder,
        focusedBorder: inputBorder.copyWith(borderSide: BorderSide(color: t.isDark ? t.accent : t.primary, width: 2)),
        errorBorder: inputBorder.copyWith(borderSide: BorderSide(color: t.danger)),
        focusedErrorBorder: inputBorder.copyWith(borderSide: BorderSide(color: t.danger, width: 2)),
        labelStyle: text.bodyMedium?.copyWith(color: t.textMuted),
        hintStyle: text.bodyMedium?.copyWith(color: t.textFaint),
        errorStyle: text.bodySmall?.copyWith(color: t.danger),
        prefixIconColor: t.textMuted,
        suffixIconColor: t.textMuted,
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: t.surface,
        surfaceTintColor: Colors.transparent,
        indicatorColor: t.primarySoft,
        elevation: 0,
        height: 68,
        labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
        iconTheme: WidgetStateProperty.resolveWith(
          (s) => IconThemeData(
            size: 24,
            color: s.contains(WidgetState.selected) ? t.accent : t.textMuted,
          ),
        ),
        labelTextStyle: WidgetStateProperty.resolveWith(
          (s) => text.labelSmall?.copyWith(
            color: s.contains(WidgetState.selected) ? t.accent : t.textMuted,
            fontWeight: s.contains(WidgetState.selected) ? FontWeight.w700 : FontWeight.w600,
          ),
        ),
      ),
      chipTheme: ChipThemeData(
        backgroundColor: t.bgElevated,
        selectedColor: t.primarySoft,
        side: BorderSide(color: t.border),
        shape: const StadiumBorder(),
        labelStyle: text.labelMedium?.copyWith(color: t.textMuted),
        secondaryLabelStyle: text.labelMedium?.copyWith(color: t.accent),
        padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: t.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: AppRadius.lgAll),
        titleTextStyle: text.titleLarge,
        contentTextStyle: text.bodyMedium?.copyWith(color: t.textMuted),
      ),
      bottomSheetTheme: BottomSheetThemeData(
        backgroundColor: t.surface,
        surfaceTintColor: Colors.transparent,
        modalBackgroundColor: t.surface,
        showDragHandle: true,
        dragHandleColor: t.borderStrong,
        shape: const RoundedRectangleBorder(
          borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadius.lg + 6)),
        ),
      ),
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        backgroundColor: t.isDark ? t.surfaceHover : BrandColors.ink,
        contentTextStyle: text.bodyMedium?.copyWith(color: Colors.white),
        shape: RoundedRectangleBorder(borderRadius: AppRadius.mdAll),
      ),
      switchTheme: SwitchThemeData(
        thumbColor: WidgetStateProperty.resolveWith(
          (s) => s.contains(WidgetState.selected) ? (t.isDark ? t.onMint : t.onPrimary) : t.textFaint,
        ),
        trackColor: WidgetStateProperty.resolveWith(
          (s) => s.contains(WidgetState.selected) ? (t.isDark ? t.mint : t.primary) : t.border,
        ),
        trackOutlineColor: WidgetStateProperty.all(Colors.transparent),
      ),
      progressIndicatorTheme: ProgressIndicatorThemeData(color: t.isDark ? t.mint : t.primary, linearTrackColor: t.border),
      segmentedButtonTheme: SegmentedButtonThemeData(
        style: SegmentedButton.styleFrom(
          selectedBackgroundColor: t.primarySoft,
          selectedForegroundColor: t.accent,
          foregroundColor: t.textMuted,
          side: BorderSide(color: t.borderStrong),
          textStyle: text.labelMedium,
        ),
      ),
      textSelectionTheme: TextSelectionThemeData(
        cursorColor: t.primary,
        selectionColor: t.primary.withValues(alpha: 0.28),
        selectionHandleColor: t.primary,
      ),
    );
  }
}
