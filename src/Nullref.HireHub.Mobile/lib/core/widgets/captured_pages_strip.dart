import 'package:flutter/material.dart';

import '../../app/theme/app_tokens.dart';
import '../documents/document_files.dart';

/// The page thumbnails (or the PDF) the person captured, each removable.
class CapturedPagesStrip extends StatelessWidget {
  const CapturedPagesStrip({super.key, required this.pages, required this.onRemove});

  final List<CapturedFile> pages;
  final void Function(int index) onRemove;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return SizedBox(
      height: 132,
      child: ListView.separated(
        scrollDirection: Axis.horizontal,
        itemCount: pages.length,
        separatorBuilder: (_, _) => const SizedBox(width: AppSpacing.sm),
        itemBuilder: (context, i) {
          final p = pages[i];
          final isPdf = sniffContentType(p.bytes, p.name) == 'application/pdf';
          return Stack(
            children: [
              Semantics(
                label: isPdf ? 'PDF ${p.name}' : 'Page ${i + 1}',
                image: true,
                child: Container(
                  width: 96,
                  height: 124,
                  margin: const EdgeInsets.only(top: 8, right: 8),
                  decoration: BoxDecoration(color: t.bgElevated, borderRadius: BorderRadius.circular(AppRadius.sm), border: Border.all(color: t.border)),
                  clipBehavior: Clip.antiAlias,
                  child: isPdf
                      ? Center(child: Column(mainAxisSize: MainAxisSize.min, children: [Icon(Icons.picture_as_pdf_outlined, color: t.accent, size: 32), const SizedBox(height: 4), Padding(padding: const EdgeInsets.symmetric(horizontal: 6), child: Text(p.name, maxLines: 2, overflow: TextOverflow.ellipsis, textAlign: TextAlign.center, style: Theme.of(context).textTheme.labelSmall))]))
                      : Image.memory(p.bytes, fit: BoxFit.cover, cacheWidth: 300, errorBuilder: (_, _, _) => Center(child: Icon(Icons.image_outlined, color: t.textMuted))),
                ),
              ),
              Positioned(
                top: 0,
                right: 0,
                child: Semantics(
                  button: true,
                  label: 'Remove page ${i + 1}',
                  excludeSemantics: true,
                  child: InkResponse(
                    key: Key('remove-page-$i'),
                    onTap: () => onRemove(i),
                    radius: 24,
                    child: Container(
                      width: 28,
                      height: 28,
                      decoration: BoxDecoration(color: t.text, shape: BoxShape.circle),
                      child: Icon(Icons.close_rounded, size: 16, color: t.bg),
                    ),
                  ),
                ),
              ),
            ],
          );
        },
      ),
    );
  }
}
