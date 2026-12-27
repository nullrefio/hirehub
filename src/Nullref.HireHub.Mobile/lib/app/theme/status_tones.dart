import 'package:flutter/material.dart';

import 'app_tokens.dart';

/// Tones of a status or stage chip. Mirrors the website's `.badge`, `--warning`, `--danger`,
/// `--success`, `--primary-soft` families.
enum StatusTone { neutral, brand, success, warning, danger, hired }

/// Foreground and soft background colours of a chip.
@immutable
class ToneColors {
  const ToneColors({required this.foreground, required this.background});
  final Color foreground;
  final Color background;
}

extension StatusToneColors on StatusTone {
  ToneColors colors(AppTokens t) {
    switch (this) {
      case StatusTone.neutral:
        return ToneColors(foreground: t.textMuted, background: t.bgElevated);
      case StatusTone.brand:
        return ToneColors(foreground: t.accent, background: t.primarySoft);
      case StatusTone.success:
        return ToneColors(foreground: t.success, background: t.successSoft);
      case StatusTone.warning:
        return ToneColors(foreground: t.warning, background: t.warningSoft);
      case StatusTone.danger:
        return ToneColors(foreground: t.danger, background: t.dangerSoft);
      case StatusTone.hired:
        // Mint is the brand's "good / go" colour; used for hired and offer accepted.
        return ToneColors(foreground: t.onMint, background: t.mint);
    }
  }
}

/// Foreground and soft background of a stage chip in a board colour.
ToneColors stageColors(AppTokens t, BoardColor color) {
  final base = t.board[color]!;
  return ToneColors(foreground: base, background: base.withValues(alpha: t.isDark ? 0.16 : 0.12));
}
