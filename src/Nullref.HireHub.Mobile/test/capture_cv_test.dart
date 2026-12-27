// M15: event CV capture (recruiter): capture a paper CV, review what the parser read, create the
// candidate. Plus the shared pieces that moved to core/ (CV preparation, pages strip).
import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import 'package:hirehub_mobile/recruiter/models/capture_models.dart';
import 'package:http/http.dart' as http;

import 'helpers/credential_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

Map<String, dynamic> draftJson({
  bool parsed = true,
  String? first = 'Maya',
  String? last = 'Okafor',
  String? email = 'maya@example.com',
  String? phone = '+1 214 555 0100',
  String? specialty = 'ICU',
  int? years = 7,
  Map<String, dynamic>? duplicate,
}) =>
    {
      'captureKey': 'cap-1',
      'fileName': 'CV scan.pdf',
      'parsed': parsed,
      'firstName': first,
      'lastName': last,
      'email': email,
      'phone': phone,
      'specialty': specialty,
      'yearsExperience': years,
      'duplicate': duplicate,
    };

/// The recruiter server plus the two capture endpoints.
class CaptureServer {
  Map<String, dynamic> draft = draftJson();
  int captureStatus = 200;
  String captureDetail = 'The scan could not be read.';

  /// What confirm answers with: a 409 duplicate, a 422, or success.
  int confirmStatus = 200;
  Map<String, dynamic> confirmProblem = {};
  final List<ParsedForm> uploads = [];
  final List<Map<String, dynamic>> confirms = [];
  final RequestLog log = RequestLog();
  List<Map<String, dynamic>> jobs = [jobJson(), {...jobJson(id: 'job2'), 'title': 'Travel RN'}];

  Future<http.Response?> call(http.Request r) async {
    final p = r.url.path;
    if (p.endsWith('recruiter/candidates/capture') && r.method == 'POST') {
      log.requests.add(r);
      if (captureStatus != 200) return json({'title': 'Problem', 'status': captureStatus, 'detail': captureDetail, 'code': 'file_unreadable'}, captureStatus);
      uploads.add(parseMultipart(r));
      return json(draft);
    }
    if (p.endsWith('recruiter/candidates/capture/confirm')) {
      log.requests.add(r);
      final body = bodyOf(r);
      confirms.add(body);
      if (confirmStatus != 200) return json({'title': 'Problem', 'status': confirmStatus, ...confirmProblem}, confirmStatus);
      final existing = body['existingCandidateId'] as String?;
      return json({
        'candidateId': existing ?? 'new1',
        'fullName': existing == null ? '${body['firstName']} ${body['lastName']}' : 'Maya Already',
        'candidateCreated': existing == null,
        'applicationId': body['jobId'] == null ? null : 'app1',
        'alreadyApplied': false,
      });
    }
    if (p.endsWith('recruiter/jobs')) return json({'items': jobs});
    if (RegExp(r'recruiter/candidates/[^/]+$').hasMatch(p)) return json(candidateCardJson());
    return null;
  }
}

Future<FakeCapture> _pumpWithFile(WidgetTester tester, CaptureServer s, {List<String>? permissions}) async {
  final capture = FakeCapture(cameraAvailable: true)
    ..photo = CapturedFile(name: 'cv.jpg', bytes: jpegBytes(), mimeType: 'image/jpeg')
    ..file = CapturedFile(name: 'maya-cv.pdf', bytes: pdfStub(), mimeType: 'application/pdf');
  await pumpRecruiterApp(tester, handler: s.call, permissions: permissions ?? ['ViewCandidates', 'EditCandidates', 'ViewKanbanBoard', 'MoveTicketStage'], documentCapture: capture, physicalHeight: 3600);
  await tester.tap(find.text('Candidates'));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('capture-cv')));
  await tester.pumpAndSettle();
  return capture;
}

Future<void> _readPhoto(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('capture-photo')));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('capture-read')));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('CV preparation', () {
    final preparer = DocumentPreparer(runner: inlineRunner);

    test('a photo becomes a one-page PDF', () async {
      final file = await preparer.prepareCv([CapturedFile(name: 'IMG_1.jpg', bytes: jpegBytes())]);
      expect(file.contentType, 'application/pdf');
      expect(file.fileName, 'CV scan.pdf');
      expect(sniffContentType(file.bytes), 'application/pdf');
    });

    test('several pages become one PDF and a picked PDF goes as it is', () async {
      final many = await preparer.prepareCv([CapturedFile(name: 'a.jpg', bytes: jpegBytes()), CapturedFile(name: 'b.jpg', bytes: jpegBytes(width: 300, height: 500))]);
      expect(sniffContentType(many.bytes), 'application/pdf');
      final pdf = pdfStub(500);
      final same = await preparer.prepareCv([CapturedFile(name: 'maya-cv.pdf', bytes: pdf)]);
      expect(same.fileName, 'maya-cv.pdf');
      expect(same.bytes, pdf);
    });

    test('nothing, a PDF mixed with pictures, an unreadable image and a CV over 10 MB are refused in plain words', () async {
      await expectLater(preparer.prepareCv([]), throwsA(isA<DocumentFileException>()));
      await expectLater(preparer.prepareCv([CapturedFile(name: 'a.pdf', bytes: pdfStub()), CapturedFile(name: 'b.jpg', bytes: jpegBytes())]), throwsA(isA<DocumentFileException>()));
      await expectLater(preparer.prepareCv([CapturedFile(name: 'a.jpg', bytes: Uint8List.fromList([1, 2, 3])), CapturedFile(name: 'b.jpg', bytes: jpegBytes())]), throwsA(isA<DocumentFileException>()));
      await expectLater(preparer.prepareCv([CapturedFile(name: 'big.pdf', bytes: pdfStub(maxCvBytes + 1))]), throwsA(isA<DocumentFileException>()));
    });
  });

  test('capture models parse and the confirm body drops blanks and trims', () {
    final d = CaptureDraft.fromJson(draftJson(duplicate: {'candidateId': 'c9', 'fullName': 'Maya Already'}));
    expect(d.duplicate!.fullName, 'Maya Already');
    expect(d.yearsExperience, 7);
    final empty = CaptureDraft.fromJson(draftJson(parsed: false, first: null, last: null, email: null, phone: null, specialty: null, years: null));
    expect(empty.parsed, isFalse);
    expect(empty.firstName, isNull);
    const c = CaptureConfirm(firstName: ' Maya ', lastName: 'Okafor', email: '  ', phone: ' 214 ', note: '', jobId: 'job1', captureKey: 'k');
    final j = c.toJson();
    expect(j['firstName'], 'Maya');
    expect(j['email'], isNull);
    expect(j['phone'], '214');
    expect(j['note'], isNull);
    expect(c.useExisting('c9').toJson()['existingCandidateId'], 'c9');
    final r = CaptureResult.fromJson({'candidateId': 'c1', 'fullName': 'A B', 'candidateCreated': false, 'applicationId': 'a1', 'alreadyApplied': true});
    expect(r.alreadyApplied, isTrue);
  });

  group('entry point', () {
    testWidgets('the Candidates tab offers Capture CV to someone who can edit candidates', (tester) async {
      await _pumpWithFile(tester, CaptureServer());
      expect(find.text('Scan a paper CV'), findsOneWidget);
    });

    testWidgets('without EditCandidates, or with the feature off, there is no Capture CV action', (tester) async {
      await pumpRecruiterApp(tester, handler: CaptureServer().call, permissions: ['ViewCandidates', 'ViewKanbanBoard', 'MoveTicketStage']);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('capture-cv')), findsNothing);
      await tester.pumpWidget(const SizedBox());

      final s = CaptureServer();
      await pumpRecruiterApp(tester, handler: (r) async {
        if (r.url.path.endsWith('meta/app-config')) return json({'minSupportedVersion': '1.0.0', 'features': {'EventCapture': false}, 'supportEmail': 'support@hirehub.cc'});
        return s.call(r);
      }, permissions: ['ViewCandidates', 'EditCandidates']);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('capture-cv')), findsNothing);
    });
  });

  group('capture and review', () {
    testWidgets('a photo is uploaded as a PDF, the draft fills the form and Create candidate sends the reviewed details', (tester) async {
      final s = CaptureServer();
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      expect(s.uploads, hasLength(1));
      expect(s.uploads.single.fileType, 'application/pdf');
      expect(sniffContentType(s.uploads.single.fileBytes!), 'application/pdf');
      expect(find.text('Check the details'), findsOneWidget);
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, 'Maya');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-email'))).controller!.text, 'maya@example.com');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-specialty'))).controller!.text, 'ICU');
      expect(find.textContaining('7 years of experience'), findsOneWidget);

      await tester.enterText(find.byKey(const Key('field-last')), 'Okafor-Smith');
      await tester.enterText(find.byKey(const Key('field-note')), 'Nurse expo, Dallas');
      await tester.tap(find.byKey(const Key('field-job')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Travel RN').last);
      await tester.pumpAndSettle();
      expect(find.text('Create and add to job'), findsOneWidget);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();

      expect(s.confirms.single, {
        'captureKey': 'cap-1',
        'fileName': 'CV scan.pdf',
        'firstName': 'Maya',
        'lastName': 'Okafor-Smith',
        'email': 'maya@example.com',
        'phone': '+1 214 555 0100',
        'specialty': 'ICU',
        'note': 'Nurse expo, Dallas',
        'jobId': 'job2',
        'existingCandidateId': null,
      });
      expect(find.byKey(const Key('capture-done')), findsOneWidget);
      expect(find.textContaining('Maya Okafor-Smith is now a candidate'), findsOneWidget);
      expect(find.textContaining('added to the job'), findsOneWidget);
    });

    testWidgets('Open candidate goes to the card and Capture another starts over', (tester) async {
      final s = CaptureServer();
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-another')));
      await tester.pumpAndSettle();
      expect(find.text('Scan a paper CV'), findsOneWidget);
      expect(find.byKey(const Key('capture-read')), findsNothing);
      await _readPhoto(tester);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-open')));
      await tester.pumpAndSettle();
      expect(find.text('Alice Nurse'), findsWidgets);
    });

    testWidgets('a PDF picked from files is sent as it is', (tester) async {
      final s = CaptureServer();
      await _pumpWithFile(tester, s);
      await tester.tap(find.byKey(const Key('capture-file')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-read')));
      await tester.pumpAndSettle();
      expect(s.uploads.single.fileName, 'maya-cv.pdf');
    });

    testWidgets('a CV the engine could not read gives an empty form and says so', (tester) async {
      final s = CaptureServer()..draft = draftJson(parsed: false, first: null, last: null, email: null, phone: null, specialty: null, years: null);
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      expect(find.byKey(const Key('capture-unparsed')), findsOneWidget);
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, '');
    });

    testWidgets('names are required and a bad email is caught before anything is sent', (tester) async {
      final s = CaptureServer()..draft = draftJson(first: null, last: null, email: 'nope');
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      expect(find.text('Enter a first name.'), findsOneWidget);
      expect(find.text('Enter a last name.'), findsOneWidget);
      expect(find.text('Enter a valid email.'), findsOneWidget);
      expect(s.confirms, isEmpty);
    });

    testWidgets('a failed scan upload stays on the capture step with the reason and Read CV to retry', (tester) async {
      final s = CaptureServer()..captureStatus = 422;
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      expect(find.byKey(const Key('capture-error')), findsOneWidget);
      expect(find.text('The scan could not be read.'), findsOneWidget);
      expect(find.byKey(const Key('capture-read')), findsOneWidget);
      s.captureStatus = 200;
      await tester.tap(find.byKey(const Key('capture-read')));
      await tester.pumpAndSettle();
      expect(find.text('Check the details'), findsOneWidget);
    });

    testWidgets('a rejected save keeps the form and shows the reason', (tester) async {
      final s = CaptureServer()
        ..confirmStatus = 422
        ..confirmProblem = {'detail': 'The job is not open.', 'code': 'job_closed'};
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('capture-save-error')), findsOneWidget);
      expect(find.text('The job is not open.'), findsOneWidget);
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, 'Maya');
    });

    testWidgets('Scan the CV again goes back to the capture step', (tester) async {
      await _pumpWithFile(tester, CaptureServer());
      await _readPhoto(tester);
      await tester.ensureVisible(find.byKey(const Key('capture-rescan')));
      await tester.tap(find.byKey(const Key('capture-rescan')));
      await tester.pumpAndSettle();
      expect(find.text('Scan a paper CV'), findsOneWidget);
    });
  });

  group('duplicates (same email as a candidate on file)', () {
    testWidgets('a duplicate in the draft is shown, and Use this candidate repeats with existingCandidateId', (tester) async {
      final s = CaptureServer()..draft = draftJson(duplicate: {'candidateId': 'c9', 'fullName': 'Maya Already'});
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      expect(find.byKey(const Key('capture-duplicate')), findsOneWidget);
      expect(find.text('Already a candidate'), findsOneWidget);
      await tester.ensureVisible(find.byKey(const Key('duplicate-use')));
      await tester.tap(find.byKey(const Key('duplicate-use')));
      await tester.pumpAndSettle();
      expect(find.text('Using Maya Already'), findsOneWidget);
      expect(find.text('Use Maya Already'), findsOneWidget);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      expect(s.confirms.single['existingCandidateId'], 'c9');
      expect(find.text('Candidate found'), findsOneWidget);
      expect(find.textContaining('Their details were not changed'), findsOneWidget);
    });

    testWidgets('Undo goes back to creating a new candidate', (tester) async {
      final s = CaptureServer()..draft = draftJson(duplicate: {'candidateId': 'c9', 'fullName': 'Maya Already'});
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      await tester.ensureVisible(find.byKey(const Key('duplicate-use')));
      await tester.tap(find.byKey(const Key('duplicate-use')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('duplicate-undo')));
      await tester.pumpAndSettle();
      expect(find.text('Already a candidate'), findsOneWidget);
      expect(find.text('Create candidate'), findsOneWidget);
    });

    testWidgets('a 409 on save (found since the scan) shows the duplicate and does not create anything', (tester) async {
      final s = CaptureServer()
        ..confirmStatus = 409
        ..confirmProblem = {'detail': 'Exists.', 'code': 'duplicate_candidate', 'existingCandidateId': 'c9', 'existingCandidateName': 'Maya Already'};
      await _pumpWithFile(tester, s);
      await _readPhoto(tester);
      expect(find.byKey(const Key('capture-duplicate')), findsNothing);
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('capture-duplicate')), findsOneWidget);
      expect(find.textContaining('Maya Already already has this email'), findsOneWidget);
      expect(find.byKey(const Key('capture-save-error')), findsNothing);
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, 'Maya');
    });
  });

  test('the confirm body is JSON the server can read', () {
    expect(() => jsonEncode(const CaptureConfirm(firstName: 'A', lastName: 'B').toJson()), returnsNormally);
  });
}
