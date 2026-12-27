// Renders the credential wallet screens to PNG files for design review (light and dark).
//
// Skipped unless HIREHUB_SHOTS_DIR is set:
//   HIREHUB_SHOTS_DIR=$HOME/shots HIREHUB_GEIST_TTF=/path/font.ttf flutter test test/tools/credential_shots_test.dart
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';

import '../helpers/candidate_fakes.dart';
import '../helpers/credential_fakes.dart';
import '../helpers/fakes.dart';

Future<void> _loadFont(String family, String path) async {
  final bytes = await File(path).readAsBytes();
  final loader = FontLoader(family)..addFont(Future.value(ByteData.sublistView(Uint8List.fromList(bytes))));
  await loader.load();
}

Future<void> _shot(WidgetTester tester, String dir, String name) async {
  await tester.runAsync(() async {
    final boundary = tester.renderObject<RenderRepaintBoundary>(find.byType(RepaintBoundary).first);
    final image = await boundary.toImage(pixelRatio: 1);
    final data = await image.toByteData(format: ui.ImageByteFormat.png);
    await File('$dir/$name.png').writeAsBytes(data!.buffer.asUint8List());
  });
}

void main() {
  final dir = Platform.environment['HIREHUB_SHOTS_DIR'];
  final font = Platform.environment['HIREHUB_GEIST_TTF'];
  final skip = dir == null ? 'set HIREHUB_SHOTS_DIR to render screenshots' : false;

  setUpAll(() async {
    useTestFonts();
    if (dir == null) return;
    Directory(dir).createSync(recursive: true);
    if (font != null && File(font).existsSync()) {
      for (final family in ['Geist', 'Geist Mono', 'Bricolage Grotesque']) {
        await _loadFont(family, font);
      }
    }
    final sdk = Platform.environment['FLUTTER_ROOT'] ?? '${Platform.environment['HOME']}/flutter';
    final icons = '$sdk/bin/cache/artifacts/material_fonts/MaterialIcons-Regular.otf';
    if (File(icons).existsSync()) await _loadFont('MaterialIcons', icons);
  });

  for (final dark in [false, true]) {
    final mode = dark ? 'dark' : 'light';

    CredentialServer server({bool empty = false}) => CredentialServer(
          credentials: empty
              ? []
              : [
                  credentialJson('c1', typeId: 't-lic', typeName: 'State licence (RN, LPN)', category: 'License', status: 'Verified', number: 'RN 482913', state: 'TX', expiresOn: '2027-08-31', days: 334, fileName: 'State licence.jpg'),
                  credentialJson('c2', typeName: 'BLS', status: 'Rejected', reason: 'The photo is blurry, please upload it again in better light', expiresOn: '2027-03-14', days: 164),
                  credentialJson('c3', typeId: 't-flu', typeName: 'Influenza vaccination', category: 'Health', status: 'Verified', expiryState: 'Expiring', days: 12, expiresOn: '2026-10-13', fileName: 'Flu.pdf', contentType: 'application/pdf'),
                  credentialJson('c4', typeId: 't-mmr', typeName: 'MMR immunisation', category: 'Health', status: 'Verified', expiresOn: null, days: null, expiryState: 'NoExpiry'),
                  credentialJson('c5', typeId: 't-other', typeName: 'Other', category: 'Other', status: 'Submitted', expiresOn: null, days: null, expiryState: 'NoExpiry'),
                  credentialJson('c6', typeId: 't-lic', typeName: 'Compact licence', category: 'License', status: 'Verified', expiryState: 'Expired', days: -9, expiresOn: '2026-09-22'),
                ],
        );

    Future<CredentialServer> pump(WidgetTester tester, {CredentialServer? s, FakeCapture? capture, double height = 2532}) async {
      tester.platformDispatcher.platformBrightnessTestValue = dark ? Brightness.dark : Brightness.light;
      addTearDown(tester.platformDispatcher.clearAllTestValues);
      final srv = s ?? server();
      await pumpCandidateApp(tester, handler: srv.call, documentCapture: capture ?? FakeCapture(), physicalHeight: height);
      await tapTab(tester, 'Documents');
      return srv;
    }

    testWidgets('wallet $mode', (tester) async {
      await pump(tester, height: 3200);
      await _shot(tester, dir!, 'documents-wallet-$mode');
    }, skip: skip != false);

    testWidgets('wallet empty $mode', (tester) async {
      await pump(tester, s: server(empty: true));
      await _shot(tester, dir!, 'documents-empty-$mode');
    }, skip: skip != false);

    testWidgets('add flow $mode', (tester) async {
      final capture = FakeCapture(scanAvailable: true, cameraAvailable: true)
        ..scanPages = [
          CapturedFile(name: 's1.jpg', bytes: jpegBytes(), mimeType: 'image/jpeg'),
          CapturedFile(name: 's2.jpg', bytes: jpegBytes(width: 300, height: 420), mimeType: 'image/jpeg'),
        ];
      await pump(tester, capture: capture, height: 2800);
      await tester.tap(find.byKey(const Key('add-document')));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'documents-add-type-$mode');
      await tester.tap(find.byKey(const Key('type-t-lic')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'documents-add-capture-$mode');
      await tester.tap(find.byKey(const Key('capture-scan')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'documents-add-captured-$mode');
      await tester.tap(find.byKey(const Key('capture-next')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('submit-document')));
      await tester.pumpAndSettle();
      await _shot(tester, dir, 'documents-add-details-errors-$mode');
    }, skip: skip != false);

    testWidgets('detail rejected $mode', (tester) async {
      await pump(tester, height: 3000);
      await tester.tap(find.text('BLS'));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'documents-detail-rejected-$mode');
    }, skip: skip != false);

    testWidgets('detail expiring $mode', (tester) async {
      await pump(tester, height: 3000);
      await tester.tap(find.text('Influenza vaccination'));
      await tester.pumpAndSettle();
      await _shot(tester, dir!, 'documents-detail-expiring-$mode');
    }, skip: skip != false);
  }
}
