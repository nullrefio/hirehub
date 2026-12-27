import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';

/// Turns a server-rendered letter or job description (plain text, or simple HTML such as
/// `<p>`, `<br>` and lists) into readable plain text: tags are dropped, block ends become line
/// breaks, list items get a bullet and entities are decoded. Nothing is ever executed or fetched.
String plainFromHtml(String source) {
  var s = source.replaceAll('\r\n', '\n');
  s = s.replaceAll(RegExp(r'<\s*br\s*/?\s*>', caseSensitive: false), '\n');
  s = s.replaceAll(RegExp(r'<\s*li[^>]*>', caseSensitive: false), '\n• ');
  s = s.replaceAll(RegExp(r'<\s*/\s*(p|div|h[1-6]|ul|ol|tr|table)\s*>', caseSensitive: false), '\n\n');
  s = s.replaceAll(RegExp(r'<[^>]*>'), '');
  s = s
      .replaceAll('&nbsp;', ' ')
      .replaceAll('&lt;', '<')
      .replaceAll('&gt;', '>')
      .replaceAll('&quot;', '"')
      .replaceAll('&#39;', "'")
      .replaceAll('&apos;', "'")
      .replaceAll('&amp;', '&');
  s = s.split('\n').map((l) => l.trimRight()).join('\n');
  s = s.replaceAll(RegExp(r'\n{3,}'), '\n\n');
  return s.trim();
}

/// A letter on a paper-like card: the subject as the headline, then the body.
class LetterCard extends StatelessWidget {
  const LetterCard({super.key, required this.subject, required this.body});

  final String subject;
  final String body;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final plainSubject = plainFromHtml(subject);
    return Container(
      key: const Key('offer-letter'),
      width: double.infinity,
      padding: const EdgeInsets.all(AppSpacing.xl),
      decoration: BoxDecoration(
        color: t.surface,
        borderRadius: AppRadius.lgAll,
        border: Border.all(color: t.border),
        boxShadow: t.shadowSm,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (plainSubject.isNotEmpty) ...[
            Semantics(header: true, child: Text(plainSubject, style: text.titleLarge)),
            const SizedBox(height: AppSpacing.md),
            Divider(color: t.border, height: 1),
            const SizedBox(height: AppSpacing.md),
          ],
          SelectableText(plainFromHtml(body), style: text.bodyLarge?.copyWith(height: 1.6)),
        ],
      ),
    );
  }
}
