import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/theme/app_theme.dart';
import 'package:hirehub_mobile/app/theme/app_tokens.dart';
import 'package:hirehub_mobile/app/theme/status_tones.dart';

import 'helpers/fakes.dart';

double _contrast(Color a, Color b) {
  final la = a.computeLuminance();
  final lb = b.computeLuminance();
  final hi = la > lb ? la : lb;
  final lo = la > lb ? lb : la;
  return (hi + 0.05) / (lo + 0.05);
}

void main() {
  setUpAll(useTestFonts);

  test('light and dark define the same tokens', () {
    expect(AppTokens.light.colors.keys, AppTokens.dark.colors.keys);
    expect(AppTokens.light.board.keys, AppTokens.dark.board.keys);
    expect(AppTokens.light.brightness, Brightness.light);
    expect(AppTokens.dark.brightness, Brightness.dark);
  });

  test('tokens match the website brand (styles.scss marketing layer)', () {
    expect(AppTokens.light.primary, const Color(0xFF6252F0));
    expect(AppTokens.light.mint, const Color(0xFF3EE0A1));
    expect(AppTokens.light.bg, const Color(0xFFF7F7FB));
    expect(AppTokens.light.text, const Color(0xFF0B0D12));
    expect(AppTokens.dark.bg, const Color(0xFF1E222B));
    expect(AppTokens.dark.surface, const Color(0xFF292E3A));
    expect(AppTokens.dark.accent, const Color(0xFFB8AFFF));
    expect(AppTokens.dark.warning, const Color(0xFFFFB547));
  });

  test('every token is a real colour and light differs from dark where it should', () {
    for (final t in [AppTokens.light, AppTokens.dark]) {
      for (final e in t.colors.entries) {
        expect(e.value.a, greaterThan(0), reason: '${e.key} must not be transparent');
      }
    }
    expect(AppTokens.light.bg, isNot(AppTokens.dark.bg));
    expect(AppTokens.light.text, isNot(AppTokens.dark.text));
  });

  test('canvas and cards are different values in both themes', () {
    for (final t in [AppTokens.light, AppTokens.dark]) {
      expect(t.bg, isNot(t.surface));
    }
  });

  test('text and key pairs are readable (WCAG AA 4.5:1) in both themes', () {
    for (final t in [AppTokens.light, AppTokens.dark]) {
      expect(_contrast(t.text, t.bg), greaterThanOrEqualTo(4.5), reason: 'text on bg ${t.brightness}');
      expect(_contrast(t.text, t.surface), greaterThanOrEqualTo(4.5), reason: 'text on surface ${t.brightness}');
      expect(_contrast(t.textMuted, t.surface), greaterThanOrEqualTo(4.5), reason: 'muted on surface ${t.brightness}');
      expect(_contrast(t.onPrimary, t.primary), greaterThanOrEqualTo(4.5), reason: 'onPrimary ${t.brightness}');
      expect(_contrast(t.onMint, t.mint), greaterThanOrEqualTo(4.5), reason: 'onMint ${t.brightness}');
      expect(_contrast(t.onBand, t.band), greaterThanOrEqualTo(4.5), reason: 'onBand ${t.brightness}');
      for (final tone in [StatusTone.brand, StatusTone.success, StatusTone.warning, StatusTone.danger]) {
        final c = tone.colors(t);
        final bg = Color.alphaBlend(c.background, t.surface);
        expect(_contrast(c.foreground, bg), greaterThanOrEqualTo(4.5), reason: '$tone chip ${t.brightness}');
      }
    }
  });

  test('ThemeData is built for both brightnesses from the tokens and is not the Flutter default', () {
    final light = AppTheme.light();
    final dark = AppTheme.dark();
    expect(light.brightness, Brightness.light);
    expect(dark.brightness, Brightness.dark);
    expect(light.useMaterial3, isTrue);
    expect(light.colorScheme.primary, AppTokens.light.primary);
    expect(dark.colorScheme.primary, AppTokens.dark.primary);
    expect(light.scaffoldBackgroundColor, AppTokens.light.bg);
    expect(dark.scaffoldBackgroundColor, AppTokens.dark.bg);
    expect(light.extension<AppTokens>(), same(AppTokens.light));
    expect(dark.extension<AppTokens>(), same(AppTokens.dark));
    // Never the default Flutter seed (blue) or Material purple.
    for (final t in [light, dark]) {
      expect(t.colorScheme.primary, isNot(const Color(0xFF6750A4)));
      expect(t.colorScheme.primary, isNot(Colors.blue));
    }
  });

  test('component themes are set (not left at the Material defaults)', () {
    for (final t in [AppTheme.light(), AppTheme.dark()]) {
      expect(t.navigationBarTheme.indicatorColor, isNotNull);
      expect(t.inputDecorationTheme.filled, isTrue);
      expect(t.cardTheme.shape, isA<RoundedRectangleBorder>());
      expect(t.dialogTheme.shape, isA<RoundedRectangleBorder>());
      expect(t.bottomSheetTheme.shape, isA<RoundedRectangleBorder>());
      expect(t.chipTheme.shape, isA<StadiumBorder>());
      expect(t.appBarTheme.backgroundColor, isNotNull);
    }
  });

  test('status tones resolve to distinct colours', () {
    final t = AppTokens.light;
    final fg = StatusTone.values.map((s) => s.colors(t).foreground).toSet();
    expect(fg.length, greaterThan(4));
    expect(stageColors(t, BoardColor.teal).foreground, t.board[BoardColor.teal]);
  });
}
