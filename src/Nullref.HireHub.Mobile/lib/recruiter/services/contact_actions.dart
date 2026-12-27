import 'dart:io';

import 'package:share_plus/share_plus.dart';
import 'package:url_launcher/url_launcher.dart';

import '../models/recruiter_models.dart';
import 'recruiter_api.dart';

/// Opens a URL in another app (tests pass a fake).
typedef UrlOpener = Future<bool> Function(Uri uri);

/// Launches the phone, messages and mail apps (`tel:`, `sms:`, `mailto:`).
class ContactLauncher {
  ContactLauncher({UrlOpener? opener}) : _open = opener ?? ((uri) => launchUrl(uri, mode: LaunchMode.externalApplication));

  final UrlOpener _open;

  /// Keeps digits and a leading plus; formatting characters would only confuse the dialer.
  static String dialable(String phone) => phone.replaceAll(RegExp(r'[^0-9+]'), '');

  Future<bool> call(String phone) => _guard(Uri(scheme: 'tel', path: dialable(phone)));
  Future<bool> text(String phone) => _guard(Uri(scheme: 'sms', path: dialable(phone)));
  Future<bool> email(String address) => _guard(Uri(scheme: 'mailto', path: address.trim()));

  /// Opens an interview join link (http or https only) in the browser or the meeting app.
  Future<bool> openLink(String url) {
    final uri = Uri.tryParse(url.trim());
    if (uri == null || !(uri.scheme == 'https' || uri.scheme == 'http')) return Future.value(false);
    return _guard(uri);
  }

  Future<bool> _guard(Uri uri) async {
    try {
      return await _open(uri);
    } catch (_) {
      return false;
    }
  }
}

/// Hands a file to the system so the person can read it (tests pass a fake).
typedef FileOpener = Future<void> Function(String path, String? mimeType);

Future<void> _shareFile(String path, String? mimeType) async {
  await SharePlus.instance.share(ShareParams(files: [XFile(path, mimeType: mimeType)]));
}

/// Downloads a resume to a temporary file, hands it to the system to open, and deletes it again
/// when that returns (the resume of a candidate is never left on the device).
class ResumeViewer {
  ResumeViewer({required this.api, FileOpener? opener, this._tempRoot}) : _opener = opener ?? _shareFile;

  final RecruiterApi api;
  final FileOpener _opener;
  final Directory? _tempRoot;

  /// The files this viewer wrote and has not deleted yet; empty when nothing is on disk.
  final List<String> openFiles = [];

  Future<void> view(String candidateId, ResumeInfo info) async {
    final bytes = await api.resumeBytes(candidateId);
    final dir = await (_tempRoot ?? Directory.systemTemp).createTemp('hirehub-resume-');
    final name = _safeName(info.fileName);
    final file = File('${dir.path}${Platform.pathSeparator}$name');
    try {
      await file.writeAsBytes(bytes, flush: true);
      openFiles.add(file.path);
      await _opener(file.path, info.contentType);
    } finally {
      openFiles.remove(file.path);
      try {
        await dir.delete(recursive: true);
      } catch (_) {
        // The OS clears its temp folder anyway.
      }
    }
  }

  static String _safeName(String? fileName) {
    final cleaned = (fileName ?? 'resume.pdf').replaceAll(RegExp(r'[^A-Za-z0-9._ -]'), '_').replaceFirst(RegExp(r'^\.+'), '').trim();
    return cleaned.isEmpty ? 'resume.pdf' : cleaned;
  }
}
