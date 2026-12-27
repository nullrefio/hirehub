import 'package:flutter/foundation.dart';

import '../../core/api/api_exception.dart';
import '../../core/documents/document_files.dart';
import '../../core/util/load_status.dart';
import '../models/capture_models.dart';
import 'recruiter_api.dart';

/// Where the event CV capture stands: choosing the pictures, reading them (compress, upload,
/// parse), the review form, saving, and the result.
enum CapturePhase { capture, preparing, uploading, review, saving, done }

/// Drives the two steps of event CV capture. The screen owns the pictures and the form; this holds
/// what the server answered and any problem to show.
class CaptureCvController extends ChangeNotifier {
  CaptureCvController({required this.api, required this.preparer});

  final RecruiterApi api;
  final DocumentPreparer preparer;

  CapturePhase phase = CapturePhase.capture;

  /// 0 to 1 while [phase] is [CapturePhase.uploading].
  double progress = 0;

  /// A problem with reading the CV (shown on the capture step) or with saving (on the review).
  String? error;
  CaptureDraft? draft;
  CaptureResult? result;

  /// The candidate already on file with the draft's email (from the draft or from a 409).
  CaptureDuplicate? duplicate;
  bool _disposed = false;

  bool get busy => phase == CapturePhase.preparing || phase == CapturePhase.uploading || phase == CapturePhase.saving;

  void _set(CapturePhase value, {String? message}) {
    phase = value;
    error = message;
    if (!_disposed) notifyListeners();
  }

  /// Compresses what was captured into one PDF, uploads it and takes the draft the parser read.
  Future<void> read(List<CapturedFile> pages) async {
    if (busy) return;
    progress = 0;
    _set(CapturePhase.preparing);
    try {
      final file = await preparer.prepareCv(pages);
      _set(CapturePhase.uploading);
      draft = await api.captureCv(file, onProgress: (f) {
        progress = f;
        if (!_disposed) notifyListeners();
      });
      duplicate = draft!.duplicate;
      _set(CapturePhase.review);
    } on DocumentFileException catch (e) {
      _set(CapturePhase.capture, message: e.message);
    } on ApiException catch (e) {
      _set(CapturePhase.capture, message: switch (e.status) {
        413 => 'That scan is too large. Scan fewer pages.',
        _ => errorText(e),
      });
    } catch (_) {
      _set(CapturePhase.capture, message: 'We could not read that CV. Try again.');
    }
  }

  /// Creates the candidate. Returns true when it worked; on a 409 the [duplicate] is set for the
  /// review screen to ask about, on anything else [error] says what happened.
  Future<bool> confirm(CaptureConfirm details) async {
    if (busy) return false;
    _set(CapturePhase.saving);
    try {
      result = await api.confirmCapture(details);
      _set(CapturePhase.done);
      return true;
    } on ApiException catch (e) {
      if (e.status == 409 && e.code == 'duplicate_candidate') {
        final id = e.extra['existingCandidateId'];
        duplicate = id is String ? CaptureDuplicate(candidateId: id, fullName: (e.extra['existingCandidateName'] as String?) ?? 'this candidate') : duplicate;
        _set(CapturePhase.review);
      } else {
        _set(CapturePhase.review, message: errorText(e));
      }
    } catch (_) {
      _set(CapturePhase.review, message: 'We could not save the candidate. Try again.');
    }
    return false;
  }

  /// Starts at the review form with the details a badge held (no file, so no capture key): the form is the same, the candidate is created
  /// without a resume.
  void startFromBadge(BadgePrefill prefill) {
    draft = CaptureDraft(
      captureKey: '',
      fileName: '',
      parsed: true,
      firstName: prefill.firstName,
      lastName: prefill.lastName,
      email: prefill.email,
      phone: prefill.phone,
    );
    duplicate = null;
    _set(CapturePhase.review);
  }

  /// Back to choosing pictures for another CV.
  void reset() {
    draft = null;
    result = null;
    duplicate = null;
    progress = 0;
    _set(CapturePhase.capture);
  }

  /// Back from the review to the capture step to scan the CV again.
  void rescan() {
    draft = null;
    duplicate = null;
    _set(CapturePhase.capture);
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
