import 'dart:io' show File;

import 'package:file_picker/file_picker.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart' show PlatformException;
import 'package:google_mlkit_document_scanner/google_mlkit_document_scanner.dart';
import 'package:image_picker/image_picker.dart';

import 'document_files.dart';

/// Where a document comes from. The screens depend on this interface only, so test builds
/// (no camera, no scanner) swap in a fake or fall back to the file picker.
abstract class DocumentCapture {
  /// The ML Kit document scanner (edge detection, perspective fix, several pages): Android only.
  bool get canScan;

  /// The device camera through the system camera app.
  bool get canUseCamera;

  /// Scans one or more pages; empty when the person cancels.
  Future<List<CapturedFile>> scan();

  /// One photo from the camera, or null when cancelled.
  Future<CapturedFile?> takePhoto();

  /// One image from the photo library, or null when cancelled.
  Future<CapturedFile?> chooseImage();

  /// One PDF or image from the files app, or null when cancelled.
  Future<CapturedFile?> chooseFile();
}

/// The real thing: ML Kit on Android, image_picker for the camera and library, file_picker for
/// files. Every call is guarded, so a missing plugin or a denied permission becomes an error the
/// screen can explain instead of a crash.
class PlatformDocumentCapture implements DocumentCapture {
  const PlatformDocumentCapture();

  static const _maxPages = 10;
  static const _pickEdge = 2400.0;

  @override
  bool get canScan => defaultTargetPlatform == TargetPlatform.android;

  @override
  bool get canUseCamera => defaultTargetPlatform == TargetPlatform.android || defaultTargetPlatform == TargetPlatform.iOS;

  @override
  Future<List<CapturedFile>> scan() async {
    if (!canScan) throw const DocumentFileException('Scanning is not available on this device. Take a photo instead.');
    final scanner = DocumentScanner(
      options: DocumentScannerOptions(documentFormats: {DocumentFormat.jpeg}, pageLimit: _maxPages, mode: ScannerMode.full, isGalleryImport: true),
    );
    try {
      final result = await scanner.scanDocument();
      final pages = <CapturedFile>[];
      var n = 1;
      for (final path in result.images ?? const <String>[]) {
        pages.add(CapturedFile(name: 'scan-${n++}.jpg', bytes: await File(path.replaceFirst('file://', '')).readAsBytes(), mimeType: 'image/jpeg'));
      }
      return pages;
    } on PlatformException catch (e) {
      // The scanner reports a cancelled session as an error on some versions.
      if ((e.message ?? '').toLowerCase().contains('cancel') || (e.code).toLowerCase().contains('cancel')) return const [];
      throw const DocumentFileException('The scanner could not be opened. Take a photo instead.');
    } finally {
      try {
        await scanner.close();
      } catch (_) {}
    }
  }

  Future<CapturedFile?> _pick(ImageSource source) async {
    try {
      final file = await ImagePicker().pickImage(source: source, maxWidth: _pickEdge, maxHeight: _pickEdge, imageQuality: 92);
      if (file == null) return null;
      return CapturedFile(name: file.name, bytes: await file.readAsBytes(), mimeType: file.mimeType);
    } on PlatformException {
      throw DocumentFileException(source == ImageSource.camera
          ? 'The camera could not be opened. Allow camera access in Settings, or choose a file instead.'
          : 'Your photos could not be opened. Allow photo access in Settings, or choose a file instead.');
    }
  }

  @override
  Future<CapturedFile?> takePhoto() => _pick(ImageSource.camera);

  @override
  Future<CapturedFile?> chooseImage() => _pick(ImageSource.gallery);

  @override
  Future<CapturedFile?> chooseFile() async {
    try {
      final file = await FilePicker.pickFile(type: FileType.custom, allowedExtensions: const ['pdf', 'jpg', 'jpeg', 'png', 'heic', 'heif']);
      if (file == null) return null;
      return CapturedFile(name: file.name, bytes: await file.readAsBytes());
    } on PlatformException {
      throw const DocumentFileException('Your files could not be opened. Allow access in Settings and try again.');
    }
  }
}
