import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:image/image.dart' as img;
import 'package:pdf/pdf.dart';
import 'package:pdf/widgets.dart' as pw;

import 'upload_file.dart';

/// What the server accepts (the same limits as `CredentialFileRules` on the backend).
const int maxUploadBytes = 15 * 1024 * 1024;

/// What the capture endpoint accepts for a scanned CV.
const int maxCvBytes = 10 * 1024 * 1024;

/// The longest side of a photographed document after compression, and the JPEG quality: sharp
/// enough to read a licence number, small enough for a mobile connection.
const int maxImageEdge = 1600;
const int jpegQuality = 80;

/// One photographed or scanned page (or a picked image) as the capture step hands it over.
class CapturedFile {
  const CapturedFile({required this.name, required this.bytes, this.mimeType});

  final String name;
  final Uint8List bytes;
  final String? mimeType;
}

/// A problem with the file the person picked, in words they can act on.
class DocumentFileException implements Exception {
  const DocumentFileException(this.message);

  final String message;

  @override
  String toString() => message;
}

/// The content type a file name or its first bytes say it has, or null when it is not a type the
/// wallet accepts (PDF, JPEG, PNG, HEIC/HEIF).
String? sniffContentType(Uint8List bytes, [String? fileName]) {
  bool starts(List<int> sig, [int offset = 0]) {
    if (bytes.length < offset + sig.length) return false;
    for (var i = 0; i < sig.length; i++) {
      if (bytes[offset + i] != sig[i]) return false;
    }
    return true;
  }

  if (starts([0x25, 0x50, 0x44, 0x46])) return 'application/pdf';
  if (starts([0xFF, 0xD8, 0xFF])) return 'image/jpeg';
  if (starts([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return 'image/png';
  if (starts([0x66, 0x74, 0x79, 0x70], 4) && bytes.length >= 12) {
    final brand = String.fromCharCodes(bytes.sublist(8, 12)).toLowerCase();
    if (brand.startsWith('hei') || brand.startsWith('mif') || brand.startsWith('msf')) return brand.startsWith('hei') ? 'image/heic' : 'image/heif';
  }
  return null;
}

/// The extension that goes with [contentType].
String extensionFor(String contentType) => switch (contentType) {
      'application/pdf' => 'pdf',
      'image/png' => 'png',
      'image/heic' => 'heic',
      'image/heif' => 'heif',
      _ => 'jpg',
    };

/// A readable file name for the stored document: "BLS card.pdf" instead of "IMG_20261001_1043.jpg".
String documentFileName(String typeName, String contentType) {
  final cleaned = typeName.replaceAll(RegExp(r'[^A-Za-z0-9 ._()-]'), ' ').replaceAll(RegExp(r'\s+'), ' ').trim();
  final base = cleaned.isEmpty ? 'Document' : (cleaned.length > 60 ? cleaned.substring(0, 60).trim() : cleaned);
  return '$base.${extensionFor(contentType)}';
}

/// Decodes, orients, shrinks to [maxImageEdge] and re-encodes as JPEG at [jpegQuality]. A
/// top-level function so it can run in a background isolate. Throws when the bytes are not a
/// decodable image.
Uint8List compressImageBytes(Uint8List bytes) {
  final decoded = img.decodeImage(bytes);
  if (decoded == null) throw const DocumentFileException('That image could not be read.');
  var image = img.bakeOrientation(decoded);
  final longest = image.width > image.height ? image.width : image.height;
  if (longest > maxImageEdge) {
    image = image.width >= image.height ? img.copyResize(image, width: maxImageEdge, interpolation: img.Interpolation.average) : img.copyResize(image, height: maxImageEdge, interpolation: img.Interpolation.average);
  }
  return Uint8List.fromList(img.encodeJpg(image, quality: jpegQuality));
}

/// Builds one PDF with a page per JPEG, each page the shape of its image (no margins). A top-level
/// function so it can run in a background isolate.
Future<Uint8List> buildPdfFromJpegs(List<Uint8List> pages) async {
  final doc = pw.Document(compress: true);
  for (final jpeg in pages) {
    final image = pw.MemoryImage(jpeg);
    final w = (image.width ?? 1).toDouble();
    final h = (image.height ?? 1).toDouble();
    // A4 width in points, height from the image's own proportions.
    final width = PdfPageFormat.a4.width;
    final height = width * h / w;
    doc.addPage(pw.Page(
      pageFormat: PdfPageFormat(width, height, marginAll: 0),
      build: (_) => pw.Image(image, fit: pw.BoxFit.fill),
    ));
  }
  return doc.save();
}

/// Runs a function off the UI thread (tests pass one that runs inline).
typedef BackgroundRunner = Future<R> Function<A, R>(FutureOr<R> Function(A) fn, A argument);

Future<R> _computeRunner<A, R>(FutureOr<R> Function(A) fn, A argument) => compute<A, R>(fn, argument);

/// Turns what the capture step produced into the one file that gets uploaded: photos are
/// compressed, several pages become one PDF, a PDF or an image that cannot be decoded (HEIC) goes
/// as it is when it is small enough.
class DocumentPreparer {
  DocumentPreparer({BackgroundRunner? runner}) : _run = runner ?? _computeRunner;

  final BackgroundRunner _run;

  Future<UploadFile> prepare(List<CapturedFile> pages, {required String typeName}) async {
    if (pages.isEmpty) throw const DocumentFileException('Nothing was captured.');
    if (pages.length > 1) {
      final jpegs = <Uint8List>[];
      for (final p in pages) {
        jpegs.add(await _compressOrThrow(p.bytes));
      }
      final pdf = await _run<List<Uint8List>, Uint8List>(buildPdfFromJpegs, jpegs);
      return _checked(UploadFile(fileName: documentFileName(typeName, 'application/pdf'), contentType: 'application/pdf', bytes: pdf));
    }
    return _single(pages.single, typeName);
  }

  /// A CV for the parsing engine, which reads PDF, DOC and DOCX but no images: photos and scans are
  /// always sent as one PDF (a page per image); a PDF goes as it is.
  Future<UploadFile> prepareCv(List<CapturedFile> pages, {String fileName = 'CV scan.pdf'}) async {
    if (pages.isEmpty) throw const DocumentFileException('Nothing was captured.');
    if (pages.length == 1 && sniffContentType(pages.single.bytes, pages.single.name) == 'application/pdf') {
      return _checkedCv(UploadFile(fileName: pages.single.name, contentType: 'application/pdf', bytes: pages.single.bytes));
    }
    final jpegs = <Uint8List>[];
    for (final p in pages) {
      if (sniffContentType(p.bytes, p.name) == 'application/pdf') {
        throw const DocumentFileException('Add either one PDF or pictures of the pages, not both.');
      }
      jpegs.add(await _compressOrThrow(p.bytes));
    }
    final pdf = await _run<List<Uint8List>, Uint8List>(buildPdfFromJpegs, jpegs);
    return _checkedCv(UploadFile(fileName: fileName, contentType: 'application/pdf', bytes: pdf));
  }

  UploadFile _checkedCv(UploadFile file) {
    if (file.bytes.length > maxCvBytes) {
      throw const DocumentFileException('That CV is larger than 10 MB. Scan fewer pages or use a lower quality.');
    }
    return file;
  }

  Future<UploadFile> _single(CapturedFile file, String typeName) async {
    final type = sniffContentType(file.bytes, file.name);
    if (type == null) throw const DocumentFileException('Only PDF, JPEG, PNG and HEIC files can be added.');
    if (type == 'application/pdf') {
      return _checked(UploadFile(fileName: documentFileName(typeName, type), contentType: type, bytes: file.bytes));
    }
    try {
      final jpeg = await _run<Uint8List, Uint8List>(compressImageBytes, file.bytes);
      return _checked(UploadFile(fileName: documentFileName(typeName, 'image/jpeg'), contentType: 'image/jpeg', bytes: jpeg));
    } catch (_) {
      // HEIC and other formats the decoder does not know: the server accepts them as they are.
      return _checked(UploadFile(fileName: documentFileName(typeName, type), contentType: type, bytes: file.bytes));
    }
  }

  Future<Uint8List> _compressOrThrow(Uint8List bytes) async {
    try {
      return await _run<Uint8List, Uint8List>(compressImageBytes, bytes);
    } catch (_) {
      throw const DocumentFileException('One of the pages could not be read. Scan it again.');
    }
  }

  UploadFile _checked(UploadFile file) {
    if (file.bytes.length > maxUploadBytes) {
      throw const DocumentFileException('That file is larger than 15 MB. Photograph or scan it instead of attaching the original.');
    }
    return file;
  }
}
