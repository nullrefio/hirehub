import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:hirehub_mobile/core/documents/document_capture.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import 'package:http/http.dart' as http;
import 'package:image/image.dart' as img;

import 'candidate_fakes.dart';
import 'fakes.dart';

/// Runs the compression inline (a background isolate does not mix with fake async in widget tests).
Future<R> inlineRunner<A, R>(FutureOr<R> Function(A) fn, A argument) async => await fn(argument);

/// A real JPEG of [width] x [height] pixels.
Uint8List jpegBytes({int width = 400, int height = 300}) {
  final image = img.Image(width: width, height: height);
  img.fill(image, color: img.ColorRgb8(30, 120, 200));
  img.drawLine(image, x1: 0, y1: 0, x2: width, y2: height, color: img.ColorRgb8(255, 255, 255), thickness: 6);
  return Uint8List.fromList(img.encodeJpg(image, quality: 95));
}

Uint8List pngBytes({int width = 40, int height = 30}) {
  final image = img.Image(width: width, height: height);
  img.fill(image, color: img.ColorRgb8(200, 60, 60));
  return Uint8List.fromList(img.encodePng(image));
}

/// The smallest thing that sniffs as a PDF.
Uint8List pdfStub([int size = 300]) {
  final bytes = Uint8List(size);
  bytes.setRange(0, 8, ascii.encode('%PDF-1.7'));
  return bytes;
}

/// A capture stand-in: what each way of adding a document returns, and what was asked.
class FakeCapture implements DocumentCapture {
  FakeCapture({this.scanAvailable = false, this.cameraAvailable = false});

  final bool scanAvailable;
  final bool cameraAvailable;

  List<CapturedFile> scanPages = [];
  CapturedFile? photo;
  CapturedFile? library;
  CapturedFile? file;
  Object? failWith;
  final List<String> calls = [];

  @override
  bool get canScan => scanAvailable;

  @override
  bool get canUseCamera => cameraAvailable;

  Future<T> _answer<T>(String name, T value) async {
    calls.add(name);
    if (failWith != null) throw failWith!;
    return value;
  }

  @override
  Future<List<CapturedFile>> scan() => _answer('scan', scanPages);

  @override
  Future<CapturedFile?> takePhoto() => _answer('photo', photo);

  @override
  Future<CapturedFile?> chooseImage() => _answer('library', library);

  @override
  Future<CapturedFile?> chooseFile() => _answer('file', file);
}

Map<String, dynamic> typeJson(
  String id,
  String name, {
  String category = 'License',
  bool expiry = false,
  bool number = false,
  bool state = false,
  String? description,
}) =>
    {
      'id': id,
      'name': name,
      'description': description,
      'category': category,
      'requiresExpiry': expiry,
      'requiresNumber': number,
      'requiresIssuingState': state,
      'reminderDays': [60, 30, 14, 7, 0],
      'isActive': true,
    };

List<Map<String, dynamic>> defaultTypes() => [
      typeJson('t-lic', 'State licence (RN, LPN)', number: true, state: true, expiry: true, description: 'Your nursing licence'),
      typeJson('t-bls', 'BLS', category: 'Certification', expiry: true, description: 'Basic life support card'),
      typeJson('t-flu', 'Influenza vaccination', category: 'Health', expiry: true),
      typeJson('t-mmr', 'MMR immunisation', category: 'Health'),
      typeJson('t-other', 'Other', category: 'Other'),
    ];

Map<String, dynamic> credentialJson(
  String id, {
  String typeId = 't-bls',
  String typeName = 'BLS',
  String category = 'Certification',
  String status = 'Submitted',
  String expiryState = 'Valid',
  String? expiresOn = '2027-04-20',
  int? days = 200,
  String? number,
  String? state,
  String? issuedOn,
  String? reason,
  String fileName = 'BLS.jpg',
  String contentType = 'image/jpeg',
  int size = 48000,
  String created = '2026-09-20T09:00:00Z',
}) =>
    {
      'id': id,
      'credentialTypeId': typeId,
      'typeName': typeName,
      'category': category,
      'number': number,
      'issuingState': state,
      'issuedOn': issuedOn,
      'expiresOn': expiresOn,
      'status': status,
      'expiryState': expiryState,
      'daysUntilExpiry': days,
      'rejectionReason': reason,
      'reviewedAt': status == 'Submitted' ? null : '2026-09-25T09:00:00Z',
      'fileName': fileName,
      'contentType': contentType,
      'sizeBytes': size,
      'uploadedVia': 'Mobile',
      'createdAt': created,
      'updatedAt': created,
    };

/// A multipart body taken apart.
class ParsedForm {
  ParsedForm(this.fields, this.fileName, this.fileType, this.fileBytes);

  final Map<String, String> fields;
  final String? fileName;
  final String? fileType;
  final Uint8List? fileBytes;
}

ParsedForm parseMultipart(http.Request r) {
  final contentType = r.headers['content-type'] ?? '';
  final boundary = RegExp(r'boundary=(.+)$').firstMatch(contentType)!.group(1)!;
  final bytes = r.bodyBytes;
  final text = latin1.decode(bytes);
  final fields = <String, String>{};
  String? fileName;
  String? fileType;
  Uint8List? fileBytes;
  for (final part in text.split('--$boundary')) {
    if (part.trim().isEmpty || part.trim() == '--') continue;
    final headerEnd = part.indexOf('\r\n\r\n');
    final header = part.substring(0, headerEnd);
    final name = RegExp(r'name="([^"]+)"').firstMatch(header)!.group(1)!;
    final bodyStart = text.indexOf(part) + headerEnd + 4;
    final bodyEnd = text.indexOf(part) + part.length - 2; // the CRLF before the next boundary
    if (header.contains('filename="')) {
      fileName = RegExp(r'filename="([^"]*)"').firstMatch(header)!.group(1);
      fileType = RegExp(r'Content-Type: ([^\r\n]+)').firstMatch(header)?.group(1);
      fileBytes = Uint8List.fromList(bytes.sublist(bodyStart, bodyEnd));
    } else {
      fields[name] = text.substring(bodyStart, bodyEnd);
    }
  }
  return ParsedForm(fields, fileName, fileType, fileBytes);
}

/// The candidate server plus the credential wallet endpoints, in memory.
class CredentialServer {
  CredentialServer({List<Map<String, dynamic>>? types, List<Map<String, dynamic>>? credentials, this.features = const {}})
      : types = types ?? defaultTypes(),
        credentials = credentials ?? [];

  final CandidateServer candidate = CandidateServer();
  List<Map<String, dynamic>> types;
  List<Map<String, dynamic>> credentials;
  Map<String, bool> features;

  /// A failure to answer the next create or update with.
  int? saveStatus;
  String saveDetail = 'The file is not what its type says it is.';
  final Map<String, Uint8List> files = {};
  final List<ParsedForm> uploads = [];
  int _n = 0;

  RequestLog get log => candidate.log;

  Future<http.Response?> call(http.Request r) async {
    final p = r.url.path;
    final m = r.method;
    if (p.endsWith('meta/app-config')) {
      candidate.log.requests.add(r);
      return json({'minSupportedVersion': '1.0.0', 'features': features, 'supportEmail': 'support@hirehub.cc'});
    }
    if (!p.contains('candidate/credential')) return candidate.call(r);
    log.requests.add(r);
    if (p.endsWith('candidate/credential-types')) return json({'items': types});
    if (p.endsWith('candidate/credentials') && m == 'GET') return json({'items': credentials});
    if (p.endsWith('candidate/credentials') && m == 'POST') {
      final form = parseMultipart(r);
      if (saveStatus != null) return json(problem(saveDetail, saveStatus!), saveStatus!);
      uploads.add(form);
      final type = types.firstWhere((t) => t['id'] == form.fields['credentialTypeId']);
      final id = 'k${++_n}';
      files[id] = form.fileBytes!;
      final expires = form.fields['expiresOn'];
      final created = credentialJson(
        id,
        typeId: type['id'] as String,
        typeName: type['name'] as String,
        category: type['category'] as String,
        number: form.fields['number'],
        state: form.fields['issuingState'],
        issuedOn: form.fields['issuedOn'],
        expiresOn: expires,
        days: expires == null ? null : 200,
        fileName: form.fileName!,
        contentType: form.fileType!,
        size: form.fileBytes!.length,
        created: '2026-10-01T09:00:00Z',
      );
      credentials = [created, ...credentials];
      return json(created, 201);
    }
    final id = RegExp(r'candidate/credentials/([^/]+)').firstMatch(p)?.group(1);
    final index = credentials.indexWhere((c) => c['id'] == id);
    if (index < 0) return json(problem('Not found', 404), 404);
    if (p.endsWith('/file')) {
      final stored = files[id] ?? pdfStub();
      return http.Response.bytes(stored, 200, headers: {'content-type': credentials[index]['contentType'] as String});
    }
    if (m == 'GET') return json(credentials[index]);
    if (m == 'DELETE') {
      credentials = [...credentials]..removeAt(index);
      files.remove(id);
      return http.Response('', 204);
    }
    if (m == 'PUT') {
      final form = parseMultipart(r);
      if (saveStatus != null) return json(problem(saveDetail, saveStatus!), saveStatus!);
      uploads.add(form);
      final current = credentials[index];
      final expires = form.fields['expiresOn'];
      final updated = {
        ...current,
        'number': form.fields['number'],
        'issuingState': form.fields['issuingState'],
        'issuedOn': form.fields['issuedOn'],
        'expiresOn': expires,
        'status': 'Submitted',
        'rejectionReason': null,
        'expiryState': 'Valid',
        if (form.fileBytes != null) ...{'fileName': form.fileName, 'contentType': form.fileType, 'sizeBytes': form.fileBytes!.length},
      };
      if (form.fileBytes != null) files[id!] = form.fileBytes!;
      credentials = [...credentials]..[index] = updated;
      return json(updated);
    }
    return null;
  }
}
