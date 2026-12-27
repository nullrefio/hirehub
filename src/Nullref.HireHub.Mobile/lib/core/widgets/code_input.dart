import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/app_typography.dart';

/// Keeps digits only and cuts to [length]; a pasted "123 456" or "123-456" becomes "123456".
class DigitsOnlyFormatter extends TextInputFormatter {
  const DigitsOnlyFormatter(this.length);

  final int length;

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    var digits = newValue.text.replaceAll(RegExp(r'\D'), '');
    if (digits.length > length) digits = digits.substring(0, length);
    return TextEditingValue(text: digits, selection: TextSelection.collapsed(offset: digits.length));
  }
}

/// Six-box one-time code field. One invisible text field sits on top of the boxes, so typing,
/// pasting (long press) and the iOS/Android one-time-code autofill all land in the same place.
class CodeInput extends StatefulWidget {
  const CodeInput({
    super.key,
    required this.onCompleted,
    this.length = 6,
    this.enabled = true,
    this.hasError = false,
    this.controller,
  });

  final int length;
  final bool enabled;
  final bool hasError;
  final TextEditingController? controller;

  /// Called once all boxes are filled.
  final ValueChanged<String> onCompleted;

  @override
  State<CodeInput> createState() => _CodeInputState();
}

class _CodeInputState extends State<CodeInput> {
  late final TextEditingController _controller = widget.controller ?? TextEditingController();
  final FocusNode _focus = FocusNode();

  @override
  void initState() {
    super.initState();
    _controller.addListener(_changed);
    _focus.addListener(() => setState(() {}));
  }

  @override
  void dispose() {
    _controller.removeListener(_changed);
    if (widget.controller == null) _controller.dispose();
    _focus.dispose();
    super.dispose();
  }

  String _last = '';

  void _changed() {
    setState(() {});
    final value = _controller.text;
    if (value != _last && value.length == widget.length) {
      _last = value;
      widget.onCompleted(value);
    } else {
      _last = value;
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final fonts = AppFonts();
    final digits = _controller.text;
    final active = _focus.hasFocus ? digits.length.clamp(0, widget.length - 1) : -1;
    return Semantics(
      label: 'Sign-in code, ${widget.length} digits',
      textField: true,
      child: Stack(
        alignment: Alignment.center,
        children: [
          ExcludeSemantics(
            child: Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                for (var i = 0; i < widget.length; i++)
                  Expanded(
                    child: Padding(
                      padding: EdgeInsets.only(left: i == 0 ? 0 : 8),
                      child: AnimatedContainer(
                        duration: const Duration(milliseconds: 120),
                        height: 60,
                        alignment: Alignment.center,
                        decoration: BoxDecoration(
                          color: t.surface,
                          borderRadius: AppRadius.mdAll,
                          border: Border.all(
                            color: widget.hasError
                                ? t.danger
                                : i == active
                                    ? t.primary
                                    : t.borderStrong,
                            width: i == active || widget.hasError ? 2 : 1,
                          ),
                        ),
                        child: Text(
                          i < digits.length ? digits[i] : '',
                          style: fonts.monoStyle(TextStyle(fontSize: 26, fontWeight: FontWeight.w500, color: t.text)),
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
          // The real field: transparent but hit-testable, so long-press paste and autofill work.
          Positioned.fill(
            child: Opacity(
              opacity: 0.0,
              child: TextField(
                controller: _controller,
                focusNode: _focus,
                enabled: widget.enabled,
                autofocus: true,
                keyboardType: TextInputType.number,
                textInputAction: TextInputAction.done,
                autofillHints: const [AutofillHints.oneTimeCode],
                inputFormatters: [DigitsOnlyFormatter(widget.length)],
                showCursor: false,
                enableSuggestions: false,
                autocorrect: false,
                maxLength: widget.length,
                buildCounter: (_, {required currentLength, required isFocused, maxLength}) => null,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
