import 'package:flutter/foundation.dart';
import 'package:share_plus/share_plus.dart';

import '../../core/api/api_exception.dart';
import '../../core/util/load_status.dart';
import '../models/credential_models.dart';
import 'credential_api.dart';
import '../../core/documents/document_files.dart';

/// Rejected, expired and expiring documents first (they need the person), then submitted, then
/// verified; inside a group the earliest expiry first, then the newest upload.
List<Credential> orderedCredentials(List<Credential> items) {
  int rank(Credential c) => switch (c.chip) {
        CredentialChipKind.rejected => 0,
        CredentialChipKind.expired => 1,
        CredentialChipKind.expiring => 2,
        CredentialChipKind.submitted => 3,
        CredentialChipKind.verified => 4,
      };
  final sorted = [...items]..sort((a, b) {
      final byRank = rank(a).compareTo(rank(b));
      if (byRank != 0) return byRank;
      final ea = a.expiresOn;
      final eb = b.expiresOn;
      if (ea != null && eb != null && ea != eb) return ea.compareTo(eb);
      if (ea != null && eb == null) return -1;
      if (ea == null && eb != null) return 1;
      return b.createdAt.compareTo(a.createdAt);
    });
  return sorted;
}

/// How far an upload has got.
enum SavePhase { idle, preparing, uploading, failed, done }

/// Saves a document: compresses what was captured, then uploads it with progress. One instance per
/// form screen; [create] and [update] return the saved document, or null with [error] set (the
/// form keeps everything the person typed so they can retry).
class CredentialSaveController extends ChangeNotifier {
  CredentialSaveController({required this.api, required this.preparer});

  final CredentialApi api;
  final DocumentPreparer preparer;

  SavePhase phase = SavePhase.idle;

  /// 0 to 1 while [phase] is [SavePhase.uploading].
  double progress = 0;
  String? error;
  bool _disposed = false;

  bool get busy => phase == SavePhase.preparing || phase == SavePhase.uploading;

  void _set(SavePhase value, {String? message}) {
    phase = value;
    error = message;
    if (!_disposed) notifyListeners();
  }

  void _onProgress(double fraction) {
    progress = fraction;
    if (!_disposed) notifyListeners();
  }

  Future<Credential?> create({required CredentialType type, required CredentialDetails details, required List<CapturedFile> pages}) =>
      _run(() async {
        final file = await preparer.prepare(pages, typeName: type.name);
        _set(SavePhase.uploading);
        return api.create(typeId: type.id, details: details, file: file, onProgress: _onProgress);
      });

  Future<Credential?> update({required Credential credential, required CredentialDetails details, List<CapturedFile>? pages}) => _run(() async {
        final file = (pages == null || pages.isEmpty) ? null : await preparer.prepare(pages, typeName: credential.typeName);
        _set(SavePhase.uploading);
        return api.update(credential.id, details: details, file: file, onProgress: _onProgress);
      });

  Future<Credential?> _run(Future<Credential> Function() job) async {
    if (busy) return null;
    progress = 0;
    _set(SavePhase.preparing);
    try {
      final saved = await job();
      _set(SavePhase.done);
      return saved;
    } on DocumentFileException catch (e) {
      _set(SavePhase.failed, message: e.message);
    } on ApiException catch (e) {
      _set(SavePhase.failed, message: e.status == 413 ? 'That file is too large. Photograph or scan it instead.' : errorText(e));
    } catch (_) {
      _set(SavePhase.failed, message: 'We could not save that document. Try again.');
    }
    return null;
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}

/// Hands a stored document to the system so the person can read it (tests pass a fake). Nothing is
/// written to disk: the bytes go straight to the share sheet.
typedef DocumentSharer = Future<void> Function(String fileName, String contentType, Uint8List bytes);

Future<void> _shareDocument(String fileName, String contentType, Uint8List bytes) async {
  await SharePlus.instance.share(ShareParams(files: [XFile.fromData(bytes, mimeType: contentType, name: fileName)], fileNameOverrides: [fileName]));
}

/// Fetches the file of a document through the authenticated endpoint and opens it.
class DocumentViewer {
  DocumentViewer({required this.api, DocumentSharer? sharer}) : _share = sharer ?? _shareDocument;

  final CredentialApi api;
  final DocumentSharer _share;

  /// The bytes of the file (shown in the app for images).
  Future<Uint8List> bytes(Credential credential) => api.file(credential.id);

  /// Opens a PDF (or any other file) with another app.
  Future<void> openExternally(Credential credential, Uint8List bytes) => _share(credential.fileName, credential.contentType, bytes);
}

