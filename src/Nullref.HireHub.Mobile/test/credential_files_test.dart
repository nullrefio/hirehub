// M13: the pieces under the wallet that do not need a screen: file sniffing, compression, PDF
// building, the multipart body and its progress, the 401 retry for uploads, and the models.
import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/candidate/models/credential_models.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import 'package:hirehub_mobile/core/api/api_client.dart';
import 'package:hirehub_mobile/core/api/form_payload.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:image/image.dart' as img;

import 'helpers/candidate_fakes.dart' show problem;
import 'helpers/credential_fakes.dart';
import 'helpers/fakes.dart';

void main() {
  group('sniffContentType', () {
    test('recognises PDF, JPEG, PNG and HEIC by their first bytes, whatever the name says', () {
      expect(sniffContentType(pdfStub(), 'x.jpg'), 'application/pdf');
      expect(sniffContentType(jpegBytes(), 'x.pdf'), 'image/jpeg');
      expect(sniffContentType(pngBytes()), 'image/png');
      final heic = Uint8List.fromList([0, 0, 0, 24, ...ascii.encode('ftypheic'), 0, 0, 0, 0]);
      expect(sniffContentType(heic), 'image/heic');
    });

    test('refuses anything else, including a short or empty file', () {
      expect(sniffContentType(Uint8List.fromList(ascii.encode('hello world'))), isNull);
      expect(sniffContentType(Uint8List(0)), isNull);
      expect(sniffContentType(Uint8List.fromList([0xFF, 0xD8])), isNull);
    });
  });

  group('names', () {
    test('a readable file name from the type', () {
      expect(documentFileName('BLS', 'application/pdf'), 'BLS.pdf');
      expect(documentFileName('State licence (RN, LPN)', 'image/jpeg'), 'State licence (RN LPN).jpg');
      expect(documentFileName('   ', 'image/png'), 'Document.png');
      expect(documentFileName('x' * 200, 'image/jpeg').length, lessThanOrEqualTo(64));
    });
  });

  group('compression', () {
    test('shrinks the long edge to 1600 px and keeps the proportions', () {
      final out = compressImageBytes(jpegBytes(width: 4000, height: 3000));
      final decoded = img.decodeJpg(out)!;
      expect(decoded.width, 1600);
      expect(decoded.height, 1200);
      expect(sniffContentType(out), 'image/jpeg');
    });

    test('a portrait photo is limited on its height', () {
      final decoded = img.decodeJpg(compressImageBytes(jpegBytes(width: 2000, height: 3000)))!;
      expect(decoded.height, 1600);
      expect(decoded.width, 1067);
    });

    test('a small image is not enlarged, and a PNG becomes a JPEG', () {
      final small = img.decodeJpg(compressImageBytes(jpegBytes(width: 400, height: 300)))!;
      expect(small.width, 400);
      final fromPng = compressImageBytes(pngBytes());
      expect(sniffContentType(fromPng), 'image/jpeg');
    });

    test('bytes that are not an image are refused', () {
      expect(() => compressImageBytes(Uint8List.fromList(List.filled(50, 1))), throwsA(isA<DocumentFileException>()));
    });
  });

  group('DocumentPreparer', () {
    final preparer = DocumentPreparer(runner: inlineRunner);

    test('one photo becomes one compressed JPEG named after the type', () async {
      final file = await preparer.prepare([CapturedFile(name: 'IMG_4.heic.jpg', bytes: jpegBytes(width: 3000, height: 2000))], typeName: 'BLS');
      expect(file.contentType, 'image/jpeg');
      expect(file.fileName, 'BLS.jpg');
      expect(img.decodeJpg(file.bytes)!.width, 1600);
    });

    test('several pages become one PDF', () async {
      final file = await preparer.prepare([
        CapturedFile(name: 'a.jpg', bytes: jpegBytes()),
        CapturedFile(name: 'b.jpg', bytes: jpegBytes(width: 300, height: 500)),
        CapturedFile(name: 'c.jpg', bytes: jpegBytes()),
      ], typeName: 'Influenza vaccination');
      expect(file.contentType, 'application/pdf');
      expect(file.fileName, 'Influenza vaccination.pdf');
      expect(sniffContentType(file.bytes), 'application/pdf');
      expect(RegExp('/Type */Page[^s]').allMatches(latin1.decode(file.bytes)).length, 3);
    });

    test('a PDF goes as it is', () async {
      final pdf = pdfStub(1000);
      final file = await preparer.prepare([CapturedFile(name: 'x.pdf', bytes: pdf)], typeName: 'BLS');
      expect(file.bytes, pdf);
      expect(file.contentType, 'application/pdf');
    });

    test('HEIC goes as it is when the decoder does not know it', () async {
      final heic = Uint8List.fromList([0, 0, 0, 24, ...ascii.encode('ftypheic'), ...List.filled(40, 0)]);
      final file = await preparer.prepare([CapturedFile(name: 'IMG.HEIC', bytes: heic)], typeName: 'BLS');
      expect(file.contentType, 'image/heic');
      expect(file.bytes, heic);
    });

    test('a file over 15 MB is refused', () async {
      final big = Uint8List(maxUploadBytes + 10);
      big.setRange(0, 5, ascii.encode('%PDF-'));
      expect(preparer.prepare([CapturedFile(name: 'big.pdf', bytes: big)], typeName: 'BLS'), throwsA(isA<DocumentFileException>()));
    });

    test('nothing in, nothing out', () async {
      expect(preparer.prepare(const [], typeName: 'BLS'), throwsA(anything));
    });
  });

  group('FormPayload', () {
    test('encodes fields and one file between the boundaries', () {
      final payload = FormPayload(
        fields: {'number': 'RN 1', 'note': 'say "hi"'},
        file: FormFile(field: 'file', fileName: 'a"b.pdf', contentType: 'application/pdf', bytes: pdfStub(20)),
      );
      final text = latin1.decode(payload.encode('XYZ'));
      expect(text, startsWith('--XYZ\r\n'));
      expect(text, endsWith('--XYZ--\r\n'));
      expect(text, contains('name="number"\r\n\r\nRN 1\r\n'));
      expect(text, contains('filename="a%22b.pdf"'));
      expect(text, contains('Content-Type: application/pdf\r\n\r\n%PDF-1.7'));
    });

    test('a payload without a file is fields only', () {
      final text = latin1.decode(const FormPayload(fields: {'a': '1'}).encode('B'));
      expect(text, isNot(contains('filename')));
    });
  });

  group('ProgressRequest', () {
    test('streams the body in 32 KB chunks and reports a rising fraction ending at 1', () async {
      final body = Uint8List.fromList(List.generate(100 * 1024, (i) => i % 251));
      final seen = <double>[];
      final request = ProgressRequest('POST', Uri.parse('https://x.test/up'), body, seen.add);
      expect(request.contentLength, body.length);
      final chunks = await request.finalize().toList();
      expect(chunks.length, 4);
      expect(chunks.first.length, ProgressRequest.chunkSize);
      expect(chunks.expand((c) => c).toList(), body);
      expect(seen.first, 0);
      expect(seen.last, 1);
      for (var i = 1; i < seen.length; i++) {
        expect(seen[i], greaterThan(seen[i - 1]));
      }
    });

    test('an empty body still finishes', () async {
      final seen = <double>[];
      final request = ProgressRequest('PUT', Uri.parse('https://x.test/up'), Uint8List(0), seen.add);
      expect(await request.finalize().toList(), isEmpty);
      expect(seen, [0]);
    });
  });

  group('ApiClient forms', () {
    late String access;
    late int refreshCalls;
    late List<http.Request> seen;

    ApiClient build(Future<http.Response> Function(http.Request r, int call) handler) {
      access = 'old';
      refreshCalls = 0;
      seen = [];
      final api = ApiClient(
        baseUrl: baseUrl,
        httpClient: MockClient((r) async {
          seen.add(r);
          return handler(r, seen.length);
        }),
      );
      api.accessTokenReader = () => access;
      api.tokenRefresher = () async {
        refreshCalls++;
        access = 'new';
        return access;
      };
      return api;
    }

    FormPayload form() => FormPayload(
          fields: {'credentialTypeId': 't1'},
          file: FormFile(field: 'file', fileName: 'x.pdf', contentType: 'application/pdf', bytes: pdfStub(70000)),
        );

    test('postForm sends multipart with the bearer token and reports progress', () async {
      final api = build((r, _) async => json({'id': 'k1'}, 201));
      final progress = <double>[];
      final result = await api.postForm('candidate/credentials', form(), onProgress: progress.add);
      expect(result, {'id': 'k1'});
      expect(seen.single.method, 'POST');
      expect(seen.single.headers['content-type'], startsWith('multipart/form-data; boundary='));
      expect(seen.single.headers['Authorization'], 'Bearer old');
      final parsed = parseMultipart(seen.single);
      expect(parsed.fields['credentialTypeId'], 't1');
      expect(parsed.fileBytes, pdfStub(70000));
      expect(progress.last, 1);
    });

    test('a 401 refreshes once and resends the very same form', () async {
      final api = build((r, call) async => call == 1 ? json(problem('Expired', 401), 401) : json({'id': 'k2'}, 201));
      final result = await api.postForm('candidate/credentials', form());
      expect(result, {'id': 'k2'});
      expect(refreshCalls, 1);
      expect(seen, hasLength(2));
      expect(seen.last.headers['Authorization'], 'Bearer new');
      expect(parseMultipart(seen.last).fileBytes, pdfStub(70000));
    });

    test('putForm uses PUT', () async {
      final api = build((r, _) async => json({'id': 'k1'}));
      await api.putForm('candidate/credentials/k1', form());
      expect(seen.single.method, 'PUT');
    });
  });

  group('Credential model', () {
    Credential parse({String status = 'Submitted', String expiry = 'Valid', String? reason}) =>
        Credential.fromJson(credentialJson('c', status: status, expiryState: expiry, reason: reason));

    test('the chip puts rejected before expired before expiring before verified', () {
      expect(parse(status: 'Rejected', expiry: 'Expired').chip, CredentialChipKind.rejected);
      expect(parse(status: 'Verified', expiry: 'Expired').chip, CredentialChipKind.expired);
      expect(parse(status: 'Submitted', expiry: 'Expired').chip, CredentialChipKind.expired);
      expect(parse(status: 'Verified', expiry: 'Expiring').chip, CredentialChipKind.expiring);
      expect(parse(status: 'Verified').chip, CredentialChipKind.verified);
      expect(parse().chip, CredentialChipKind.submitted);
    });

    test('attention covers rejected, expired and expiring only', () {
      expect(parse(status: 'Rejected').needsAttention, isTrue);
      expect(parse(expiry: 'Expired').needsAttention, isTrue);
      expect(parse(expiry: 'Expiring').needsAttention, isTrue);
      expect(parse(status: 'Verified').needsAttention, isFalse);
      expect(parse().needsAttention, isFalse);
    });

    test('image and preview support follow the content type', () {
      final jpeg = Credential.fromJson(credentialJson('a'));
      final pdf = Credential.fromJson(credentialJson('b', contentType: 'application/pdf', fileName: 'x.pdf'));
      final heic = Credential.fromJson(credentialJson('c', contentType: 'image/heic', fileName: 'x.heic'));
      expect([jpeg.isImage, jpeg.canPreview], [true, true]);
      expect([pdf.isImage, pdf.canPreview], [false, false]);
      expect([heic.isImage, heic.canPreview], [true, false]);
    });

    test('unknown wire values fall back instead of throwing', () {
      expect(CredentialStatus.parse('Odd'), CredentialStatus.submitted);
      expect(CredentialExpiryState.parse(null), CredentialExpiryState.noExpiry);
      expect(CredentialCategory.parse('Whatever'), CredentialCategory.other);
    });

    test('a type reads its flags and reminder days', () {
      final t = CredentialType.fromJson(typeJson('t', 'BLS', expiry: true, number: true));
      expect([t.requiresExpiry, t.requiresNumber, t.requiresIssuingState], [true, true, false]);
    });
  });
}
