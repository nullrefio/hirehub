// M13: the credential wallet (list, add flow, detail, replace, delete) against an in-memory server.
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/credential_fakes.dart';
import 'helpers/fakes.dart';

class DocumentSharerSpy {
  final List<(String, String, Uint8List)> shared = [];
  Future<void> call(String name, String type, Uint8List bytes) async => shared.add((name, type, bytes));
}

Future<CredentialServer> openWallet(
  WidgetTester tester, {
  CredentialServer? server,
  FakeCapture? capture,
  DocumentSharerSpy? sharer,
  double textScale = 1,
  double physicalHeight = 2532,
}) async {
  final s = server ?? CredentialServer();
  await pumpCandidateApp(
    tester,
    handler: s.call,
    documentCapture: capture ?? FakeCapture(),
    documentSharer: sharer?.call,
    textScale: textScale,
    physicalHeight: physicalHeight,
  );
  await tapTab(tester, 'Documents');
  return s;
}

Future<void> pickType(WidgetTester tester, String id) async {
  await tester.tap(find.byKey(const Key('add-document')));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(Key('type-$id')));
  await tester.pumpAndSettle();
}

Future<void> pickExpiryToday(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('field-expires')));
  await tester.pumpAndSettle();
  await tester.tap(find.text('OK'));
  await tester.pumpAndSettle();
}

/// Scrolls the screen on top until [finder] is on screen (lists build lazily at large text sizes).
Future<void> reveal(WidgetTester tester, Finder finder) async {
  if (finder.evaluate().isEmpty) {
    await tester.scrollUntilVisible(finder, 200, scrollable: find.byType(Scrollable).last);
  } else {
    await tester.ensureVisible(finder);
  }
  await tester.pumpAndSettle();
}

Future<void> toDetails(WidgetTester tester, String captureKey) async {
  await reveal(tester, find.byKey(Key(captureKey)));
  await tester.tap(find.byKey(Key(captureKey)));
  await tester.pumpAndSettle();
  await reveal(tester, find.byKey(const Key('capture-next')));
  await tester.tap(find.byKey(const Key('capture-next')));
  await tester.pumpAndSettle();
}

CapturedFile photoFile([String name = 'a.jpg']) => CapturedFile(name: name, bytes: jpegBytes(), mimeType: 'image/jpeg');

void main() {
  setUpAll(useTestFonts);

  group('Wallet list', () {
    testWidgets('shows the empty state with a way to add the first document', (tester) async {
      await openWallet(tester);
      expect(find.text('Keep your documents in one place'), findsOneWidget);
      expect(find.text('Add your first document'), findsOneWidget);
      expect(find.byKey(const Key('add-document')), findsOneWidget);
    });

    testWidgets('puts documents that need attention first, with chips', (tester) async {
      final s = CredentialServer(credentials: [
        credentialJson('c1', typeName: 'MMR immunisation', category: 'Health', status: 'Verified', expiresOn: null, days: null),
        credentialJson('c2', typeName: 'BLS', status: 'Rejected', reason: 'The photo is blurry'),
        credentialJson('c3', typeName: 'State licence (RN, LPN)', category: 'License', status: 'Verified', expiryState: 'Expired', days: -4, expiresOn: '2026-09-27'),
        credentialJson('c4', typeName: 'Influenza vaccination', category: 'Health', status: 'Verified', expiryState: 'Expiring', days: 12, expiresOn: '2026-10-13'),
        credentialJson('c5', typeName: 'Other', category: 'Other', status: 'Submitted', expiresOn: null, days: null),
      ]);
      await openWallet(tester, server: s, physicalHeight: 4200);
      expect(find.text('NEEDS YOUR ATTENTION (3)'), findsOneWidget);
      expect(find.text('OTHER DOCUMENTS'), findsOneWidget);
      expect(find.text('Rejected'), findsOneWidget);
      expect(find.text('Expired'), findsOneWidget);
      expect(find.text('Expiring'), findsOneWidget);
      expect(find.text('Verified'), findsOneWidget);
      expect(find.text('Submitted'), findsOneWidget);
      double y(String t) => tester.getTopLeft(find.text(t).first).dy;
      expect(y('BLS') < y('MMR immunisation'), isTrue, reason: 'attention items come before the rest');
      expect(y('NEEDS YOUR ATTENTION (3)') < y('OTHER DOCUMENTS'), isTrue);
    });

    testWidgets('a failed load offers a retry', (tester) async {
      var fail = true;
      final s = CredentialServer();
      await pumpCandidateApp(
        tester,
        handler: (r) async {
          if (fail && r.url.path.endsWith('candidate/credentials') && r.method == 'GET') return json(problem('Down', 500), 500);
          return s.call(r);
        },
        documentCapture: FakeCapture(),
      );
      await tapTab(tester, 'Documents');
      expect(find.text('Try again'), findsOneWidget);
      fail = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Keep your documents in one place'), findsOneWidget);
    });

    testWidgets('the Documents tab is hidden when the server switches the wallet off', (tester) async {
      final s = CredentialServer(features: {'CredentialWallet': false});
      await pumpCandidateApp(tester, handler: s.call, documentCapture: FakeCapture());
      expect(find.descendant(of: find.byType(NavigationBar), matching: find.text('Documents')), findsNothing);
      expect(find.descendant(of: find.byType(NavigationBar), matching: find.text('Messages')), findsOneWidget);
    });
  });

  group('Add flow', () {
    testWidgets('uploads a photo with the details and lands back on the list', (tester) async {
      final capture = FakeCapture()..library = CapturedFile(name: 'IMG_1.jpg', bytes: jpegBytes(width: 3200, height: 2400), mimeType: 'image/jpeg');
      final s = await openWallet(tester, capture: capture);
      await pickType(tester, 't-lic');
      expect(find.byKey(const Key('capture-scan')), findsNothing, reason: 'no scanner here');
      expect(find.byKey(const Key('capture-library')), findsOneWidget);
      await tester.tap(find.byKey(const Key('capture-library')));
      await tester.pumpAndSettle();
      expect(find.text('READY'), findsOneWidget);
      await tester.tap(find.byKey(const Key('capture-next')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('field-number')), 'RN 123456');
      await tester.enterText(find.byKey(const Key('field-state')), 'TX');
      await pickExpiryToday(tester);
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();

      expect(s.uploads, hasLength(1));
      final up = s.uploads.single;
      expect(up.fields['credentialTypeId'], 't-lic');
      expect(up.fields['number'], 'RN 123456');
      expect(up.fields['issuingState'], 'TX');
      expect(up.fields['expiresOn'], matches(RegExp(r'^\d{4}-\d{2}-\d{2}$')));
      expect(up.fileType, 'image/jpeg');
      expect(sniffContentType(up.fileBytes!), 'image/jpeg');
      expect(up.fileBytes!.length, lessThan(3200 * 2400), reason: 'compressed on the device');
      expect(find.text('State licence (RN, LPN)'), findsWidgets);
      expect(find.textContaining('Added State licence'), findsOneWidget);
    });

    testWidgets('required details block the upload with messages', (tester) async {
      final capture = FakeCapture()..library = photoFile();
      final s = await openWallet(tester, capture: capture);
      await pickType(tester, 't-lic');
      await toDetails(tester, 'capture-library');
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(find.text('Enter the number on the document.'), findsOneWidget);
      expect(find.text('Enter the state that issued it.'), findsOneWidget);
      expect(find.text('Choose the expiry date.'), findsOneWidget);
      expect(s.uploads, isEmpty);
    });

    testWidgets('optional types only ask for what they need', (tester) async {
      final capture = FakeCapture()..library = photoFile();
      final s = await openWallet(tester, capture: capture);
      await pickType(tester, 't-mmr');
      await toDetails(tester, 'capture-library');
      expect(find.text('Number (optional)'), findsOneWidget);
      expect(find.text('Expiry date (optional)'), findsOneWidget);
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(s.uploads, hasLength(1));
      expect(s.uploads.single.fields.containsKey('expiresOn'), isFalse);
    });

    testWidgets('a scan of several pages is uploaded as one PDF', (tester) async {
      final capture = FakeCapture(scanAvailable: true)
        ..scanPages = [
          CapturedFile(name: 'scan1.jpg', bytes: jpegBytes(), mimeType: 'image/jpeg'),
          CapturedFile(name: 'scan2.jpg', bytes: jpegBytes(width: 300, height: 400), mimeType: 'image/jpeg'),
        ];
      final s = await openWallet(tester, capture: capture);
      await pickType(tester, 't-mmr');
      await tester.tap(find.byKey(const Key('capture-scan')));
      await tester.pumpAndSettle();
      expect(find.text('2 PAGES READY'), findsOneWidget);
      await tester.tap(find.byKey(const Key('capture-next')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('submit-document')));
      for (var i = 0; i < 20 && s.uploads.isEmpty; i++) {
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 50)));
        await tester.pump(const Duration(milliseconds: 50));
      }
      await tester.pumpAndSettle();
      expect(s.uploads, hasLength(1));
      expect(s.uploads.single.fileType, 'application/pdf');
      expect(sniffContentType(s.uploads.single.fileBytes!), 'application/pdf');
      expect(capture.calls, ['scan']);
    });

    testWidgets('a page can be removed before continuing', (tester) async {
      final capture = FakeCapture(cameraAvailable: true)..photo = photoFile('p.jpg');
      await openWallet(tester, capture: capture);
      await pickType(tester, 't-mmr');
      await tester.tap(find.byKey(const Key('capture-photo')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('capture-photo')));
      await tester.pumpAndSettle();
      expect(find.text('2 PAGES READY'), findsOneWidget);
      await tester.tap(find.byKey(const Key('remove-page-1')));
      await tester.pumpAndSettle();
      expect(find.text('READY'), findsOneWidget);
    });

    testWidgets('a PDF is sent as it is', (tester) async {
      final stub = pdfStub(2000);
      final capture = FakeCapture()..file = CapturedFile(name: 'card.pdf', bytes: stub, mimeType: 'application/pdf');
      final s = await openWallet(tester, capture: capture);
      await pickType(tester, 't-mmr');
      await toDetails(tester, 'capture-file');
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(s.uploads.single.fileType, 'application/pdf');
      expect(s.uploads.single.fileBytes, stub);
    });

    testWidgets('a file that is not a document is refused with a message', (tester) async {
      final capture = FakeCapture()..file = CapturedFile(name: 'notes.txt', bytes: Uint8List.fromList(List.filled(100, 65)), mimeType: 'text/plain');
      await openWallet(tester, capture: capture);
      await pickType(tester, 't-mmr');
      await tester.tap(find.byKey(const Key('capture-file')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('capture-error')), findsOneWidget);
      expect(find.byKey(const Key('capture-next')), findsNothing);
    });

    testWidgets('a capture that throws shows a message and the choices stay', (tester) async {
      final capture = FakeCapture()..failWith = StateError('boom');
      await openWallet(tester, capture: capture);
      await pickType(tester, 't-mmr');
      await tester.tap(find.byKey(const Key('capture-library')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('capture-error')), findsOneWidget);
      expect(find.byKey(const Key('capture-file')), findsOneWidget);
    });

    testWidgets('a rejected upload keeps the form and says why', (tester) async {
      final capture = FakeCapture()..library = photoFile();
      final s = CredentialServer()
        ..saveStatus = 422
        ..saveDetail = 'The file is not what its type says it is.';
      await openWallet(tester, server: s, capture: capture);
      await pickType(tester, 't-mmr');
      await toDetails(tester, 'capture-library');
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('save-error')), findsOneWidget);
      expect(find.text('The file is not what its type says it is.'), findsOneWidget);
      expect(find.byKey(const Key('submit-document')), findsOneWidget);
      s.saveStatus = null;
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(s.uploads, hasLength(1));
    });

    testWidgets('type search narrows the list', (tester) async {
      await openWallet(tester);
      await tester.tap(find.byKey(const Key('add-document')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('type-search')), 'flu');
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('type-t-flu')), findsOneWidget);
      expect(find.byKey(const Key('type-t-bls')), findsNothing);
      await tester.enterText(find.byKey(const Key('type-search')), 'zzz');
      await tester.pumpAndSettle();
      expect(find.text('No matching document type'), findsOneWidget);
    });
  });

  group('Detail', () {
    testWidgets('a rejected document shows the reason and offers a new upload', (tester) async {
      final s = CredentialServer(credentials: [credentialJson('c2', status: 'Rejected', reason: 'The photo is blurry')]);
      await openWallet(tester, server: s);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('credential-rejected')), findsOneWidget);
      expect(find.textContaining('The photo is blurry'), findsWidgets);
      expect(find.byKey(const Key('replace-file')), findsOneWidget);
    });

    testWidgets('expired and expiring documents carry a notice', (tester) async {
      final s = CredentialServer(credentials: [
        credentialJson('c3', status: 'Verified', expiryState: 'Expired', days: -4, expiresOn: '2026-09-27'),
        credentialJson('c4', typeName: 'Influenza vaccination', category: 'Health', status: 'Verified', expiryState: 'Expiring', days: 12, expiresOn: '2026-10-13'),
      ]);
      await openWallet(tester, server: s);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('credential-expired')), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.tap(find.text('Influenza vaccination'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('credential-expiring')), findsOneWidget);
    });

    testWidgets('a PDF opens through the share sheet', (tester) async {
      final sharer = DocumentSharerSpy();
      final s = CredentialServer(credentials: [credentialJson('c1', fileName: 'BLS.pdf', contentType: 'application/pdf')])..files['c1'] = pdfStub(500);
      await openWallet(tester, server: s, sharer: sharer);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('view-file')));
      await tester.pumpAndSettle();
      expect(sharer.shared, hasLength(1));
      expect(sharer.shared.single.$1, 'BLS.pdf');
      expect(sharer.shared.single.$2, 'application/pdf');
      expect(s.log.where('GET', 'candidate/credentials/c1/file'), hasLength(1));
    });

    testWidgets('a JPEG opens in the in-app viewer', (tester) async {
      final sharer = DocumentSharerSpy();
      final s = CredentialServer(credentials: [credentialJson('c1')])..files['c1'] = jpegBytes();
      await openWallet(tester, server: s, sharer: sharer);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('view-file')));
      await tester.pumpAndSettle();
      expect(find.byType(InteractiveViewer), findsOneWidget);
      expect(sharer.shared, isEmpty);
    });

    testWidgets('replacing the file sends a PUT with the new file', (tester) async {
      final capture = FakeCapture()..library = photoFile('new.jpg');
      final s = CredentialServer(credentials: [credentialJson('c2', status: 'Rejected', reason: 'Blurry')]);
      await openWallet(tester, server: s, capture: capture);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('replace-file')));
      await tester.pumpAndSettle();
      await toDetails(tester, 'capture-library');
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(s.log.where('PUT', 'candidate/credentials/c2'), hasLength(1));
      expect(s.uploads.single.fileBytes, isNotNull);
      expect(find.byKey(const Key('credential-rejected')), findsNothing);
      expect(find.text('Waiting for review'), findsOneWidget);
    });

    testWidgets('editing the details sends a PUT without a file', (tester) async {
      final s = CredentialServer(credentials: [credentialJson('c1', typeId: 't-lic', typeName: 'State licence (RN, LPN)', category: 'License', number: 'RN 1', state: 'TX', status: 'Verified')]);
      await openWallet(tester, server: s);
      await tester.tap(find.text('State licence (RN, LPN)'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('edit-details')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('field-number')), 'RN 999');
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      expect(s.uploads.single.fileBytes, isNull);
      expect(s.uploads.single.fields['number'], 'RN 999');
      expect(find.text('RN 999'), findsOneWidget);
    });

    testWidgets('deleting asks first and removes the document', (tester) async {
      final s = CredentialServer(credentials: [credentialJson('c1')]);
      await openWallet(tester, server: s);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byKey(const Key('delete-document')));
      await tester.tap(find.byKey(const Key('delete-document')));
      await tester.pumpAndSettle();
      expect(find.text('Delete BLS?'), findsOneWidget);
      await tester.tap(find.text('Keep it'));
      await tester.pumpAndSettle();
      expect(s.log.where('DELETE', 'candidate/credentials/c1'), isEmpty);
      await tester.tap(find.byKey(const Key('delete-document')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('confirm-delete')));
      await tester.pumpAndSettle();
      expect(s.log.where('DELETE', 'candidate/credentials/c1'), hasLength(1));
      expect(find.text('Keep your documents in one place'), findsOneWidget);
    });
  });

  group('Accessibility', () {
    testWidgets('the add button and the type rows meet 48 dp', (tester) async {
      await openWallet(tester);
      expect(tester.getSize(find.byKey(const Key('add-document'))).height, greaterThanOrEqualTo(48));
      await tester.tap(find.byKey(const Key('add-document')));
      await tester.pumpAndSettle();
      for (final k in ['type-t-lic', 'type-t-bls']) {
        expect(tester.getSize(find.byKey(Key(k))).height, greaterThanOrEqualTo(48));
      }
    });

    testWidgets('the wallet and the details form survive text scale 2', (tester) async {
      final capture = FakeCapture()..library = photoFile();
      final s = CredentialServer(credentials: [credentialJson('c2', status: 'Rejected', reason: 'The photo is blurry, please retake it in better light')]);
      await openWallet(tester, server: s, capture: capture, textScale: 2, physicalHeight: 3200);
      expect(tester.takeException(), isNull);
      await pickType(tester, 't-lic');
      await toDetails(tester, 'capture-library');
      expect(tester.takeException(), isNull);
    });

    testWidgets('a card reads as one button with status and expiry', (tester) async {
      final s = CredentialServer(credentials: [credentialJson('c2', status: 'Rejected', reason: 'Blurry')]);
      await openWallet(tester, server: s);
      final handle = tester.ensureSemantics();
      expect(find.bySemanticsLabel(RegExp(r'BLS\. Rejected\..*Not accepted: Blurry')), findsOneWidget);
      handle.dispose();
    });
  });
}
