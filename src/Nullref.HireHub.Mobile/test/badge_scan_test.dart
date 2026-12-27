// M18: badge scan at events. The payload scheme (HireHub code, vCard, MECARD, mailto, plain email), the candidate's My QR, the recruiter's
// Scan badge (a fake camera), the prefilled capture form and the deep link.
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hirehub_mobile/app/routing/navigation_coordinator.dart';
import 'package:hirehub_mobile/app/routing/routes.dart';
import 'package:hirehub_mobile/candidate/models/candidate_models.dart';
import 'package:hirehub_mobile/core/badge/badge_payload.dart';
import 'package:hirehub_mobile/core/badge/badge_scanner.dart';
import 'package:hirehub_mobile/core/deeplink/deep_link.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:qr_flutter/qr_flutter.dart';

import 'helpers/badge_fakes.dart';
import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

const _code = 'K7M2QX3TB4NC';

BadgeContactPayload _contact(String raw) => parseBadgePayload(raw) as BadgeContactPayload;

void main() {
  setUpAll(useTestFonts);

  group('payload scheme', () {
    test('the QR of a candidate is the app link, and every spelling of it gives the same code', () {
      expect(badgeLinkFor(_code), 'https://hirehub.cc/app/badge/$_code');
      for (final raw in [
        'https://hirehub.cc/app/badge/$_code',
        'https://www.hirehub.cc/app/badge/${_code.toLowerCase()}',
        'hirehub://badge/$_code',
        '  $_code  ',
        'k7m2-qx3t-b4nc',
        'K7M2 QX3T B4NC',
      ]) {
        final p = parseBadgePayload(raw);
        expect(p, isA<BadgeCodePayload>(), reason: raw);
        expect((p as BadgeCodePayload).code, _code, reason: raw);
      }
    });

    test('other links, wrong shapes and plain text are not badges', () {
      for (final raw in [
        '',
        '   ',
        'hello there',
        'https://example.com/app/badge/$_code',
        'https://hirehub.cc/app/acme',
        'https://hirehub.cc/app/badge/SHORT',
        'https://hirehub.cc/app/badge/$_code/extra',
        'https://hirehub.cc/careers/acme/my/verify#token=abc',
        'K7M2QX3TB4N',
        'K7M2QX3TB4N9',
        'BEGIN:VCARD\nEND:VCARD',
        'MECARD:;;',
        'mailto:not-an-email',
      ]) {
        expect(parseBadgePayload(raw), isNull, reason: raw);
      }
      expect(parseBadgePayload(null), isNull);
    });

    test('a vCard gives the name, the first email and the first phone, through folded lines and escapes', () {
      final c = _contact('BEGIN:VCARD\r\nVERSION:3.0\r\nN:Okafor;Maya;;Dr.;\r\nFN:Dr. Maya Okafor\r\nORG:Dallas Medical\r\n'
          'TEL;TYPE=CELL:+1 214 555 0100\r\nTEL;TYPE=WORK:555-0000\r\nitem1.EMAIL;TYPE=INTERNET;TYPE=WORK:maya.okafor@exam\r\n ple.com\r\nEMAIL:second@example.com\r\nEND:VCARD');
      expect((c.firstName, c.lastName, c.email, c.phone), ('Maya', 'Okafor', 'maya.okafor@example.com', '+1 214 555 0100'));
      expect(c.fullName, 'Maya Okafor');
      final escaped = _contact('begin:vcard\nN:O\\,Brien;Sean\\;Jr;;;\nEND:VCARD');
      expect((escaped.firstName, escaped.lastName), ('Sean;Jr', 'O,Brien'));
    });

    test('a vCard with only a display name is split, one with only an email keeps the email, an empty one is nothing', () {
      final fn = _contact('BEGIN:VCARD\nFN:Maria de la Cruz\nEND:VCARD');
      expect((fn.firstName, fn.lastName), ('Maria de la', 'Cruz'));
      final single = _contact('BEGIN:VCARD\nFN:Cher\nEMAIL:cher@example.com\nEND:VCARD');
      expect((single.firstName, single.lastName, single.email), ('Cher', null, 'cher@example.com'));
      expect(parseBadgePayload('BEGIN:VCARD\nVERSION:3.0\nORG:Acme\nEND:VCARD'), isNull);
      expect(_contact('BEGIN:VCARD\nN:;;;;\nEMAIL:not an email\nTEL:555\nEND:VCARD').email, isNull);
    });

    test('a MECARD gives last,first or a display name, the email and the phone', () {
      final c = _contact('MECARD:N:Okafor,Maya;TEL:+12145550100;EMAIL:maya@example.com;ORG:Dallas;;');
      expect((c.firstName, c.lastName, c.email, c.phone), ('Maya', 'Okafor', 'maya@example.com', '+12145550100'));
      final plain = _contact('mecard:N:Maya Okafor;EMAIL:maya@example.com;;');
      expect((plain.firstName, plain.lastName), ('Maya', 'Okafor'));
      final escaped = _contact(r'MECARD:N:O\;Brien,Sean;EMAIL:s@example.com;;');
      expect((escaped.firstName, escaped.lastName), ('Sean', 'O;Brien'));
    });

    test('a mailto link and a plain email are email-only contacts', () {
      expect(_contact('mailto:maya@example.com').email, 'maya@example.com');
      expect(_contact('MAILTO:maya%2Btag@example.com?subject=Hi').email, 'maya+tag@example.com');
      final plain = _contact('  maya@example.com ');
      expect((plain.email, plain.firstName, plain.lastName, plain.phone), ('maya@example.com', null, null, null));
    });

    test('codes normalise the way the server stores them', () {
      expect(normalizeBadgeCode(' k7m2-qx3t b4nc '), _code);
      expect(normalizeBadgeCode('K7M2QX3TB4N'), isNull);
      expect(normalizeBadgeCode('K7M2QX3TB4N1'), isNull);
      expect(normalizeBadgeCode(null), isNull);
    });

    test('the model groups the code in fours and parses the expiry', () {
      final qr = CandidateQr.fromJson({'code': _code, 'expiresAt': '2026-10-03T15:30:00Z'});
      expect(qr.grouped, 'K7M2-QX3T-B4NC');
      expect(qr.expiresAt, DateTime.utc(2026, 10, 3, 15, 30));
    });
  });

  group('deep link', () {
    test('both forms of the badge link parse, and the agency link still does', () {
      expect((parseDeepLink(Uri.parse('https://hirehub.cc/app/badge/$_code')) as BadgeLink).code, _code);
      expect((parseDeepLink(Uri.parse('hirehub://badge/${_code.toLowerCase()}')) as BadgeLink).code, _code);
      expect(parseDeepLink(Uri.parse('https://hirehub.cc/app/acme')), isA<AgencyPrefillLink>());
      expect(parseDeepLink(Uri.parse('https://hirehub.cc/app/badge/nope')), isA<AgencyPrefillLink>());
      expect(parseDeepLink(Uri.parse('https://example.com/app/badge/$_code')), isNull);
    });

    group('coordinator', () {
      late Harness h;
      late List<String> went;

      Future<void> setUpWith(Map<String, String> stored) async {
        h = Harness(handler: (r) async => json({}, 404), store: MemoryKeyValueStore(stored), biometrics: FakeBiometrics(available: false));
        went = [];
        NavigationCoordinator(session: h.session, goTo: went.add, navigatorKey: GlobalKey<NavigatorState>());
        await h.session.restore();
      }

      test('a recruiter at work opens the scan with the code', () async {
        await setUpWith({'staff_refresh': 'acme.s', 'biometric_enabled': '0'});
        final c = NavigationCoordinator(session: h.session, goTo: went.add, navigatorKey: GlobalKey<NavigatorState>());
        c.handleUri(Uri.parse('https://hirehub.cc/app/badge/$_code'));
        expect(went.single, Routes.scanBadge(code: _code));
        expect(Routes.isDetail(went.single), isTrue);
      });

      test('a candidate, or nobody, has nothing to do with it', () async {
        await setUpWith({'candidate_refresh': 'acme.c', 'candidate_meta': '{"tenantSlug":"acme","tenantName":"A","email":"e@e.c"}', 'biometric_enabled': '0'});
        NavigationCoordinator(session: h.session, goTo: went.add, navigatorKey: GlobalKey<NavigatorState>()).handleUri(Uri.parse('hirehub://badge/$_code'));
        await setUpWith({});
        NavigationCoordinator(session: h.session, goTo: went.add, navigatorKey: GlobalKey<NavigatorState>()).handleUri(Uri.parse('hirehub://badge/$_code'));
        expect(went, isEmpty);
      });
    });
  });

  group('My QR (candidate)', () {
    Future<void> openMyQr(WidgetTester tester) async {
      await tapTab(tester, 'Profile');
      await tester.scrollUntilVisible(find.byKey(const Key('open-my-qr')), 200, scrollable: find.byType(Scrollable).first);
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('open-my-qr')));
      await tester.pumpAndSettle();
    }

    testWidgets('the Profile opens My QR: a QR of the app link with the code, its expiry and what a recruiter sees', (tester) async {
      final s = QrServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await openMyQr(tester);

      expect(s.requests, 1);
      final data = 'https://hirehub.cc/app/badge/$_code';
      expect(tester.widget<QrImageView>(find.byKey(ValueKey('qr:$data'))).backgroundColor, Colors.white);
      expect(find.text('K7M2-QX3T-B4NC'), findsOneWidget);
      expect(find.byKey(const Key('my-qr-expiry')), findsOneWidget);
      expect(find.textContaining('Valid until'), findsOneWidget);
      expect(find.textContaining('name and email, nothing else'), findsOneWidget);
      expect(find.textContaining('stops working after 24 hours'), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('QR code for a recruiter to scan')), findsOneWidget);
      // The QR holds the code and nothing else about the person.
      expect(data.contains('nora'), isFalse);
      expect(data.contains('@'), isFalse);
    });

    testWidgets('copying the code puts it on the clipboard and says so', (tester) async {
      final copied = <String>[];
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
        if (call.method == 'Clipboard.setData') copied.add((call.arguments as Map)['text'] as String);
        return null;
      });
      addTearDown(() => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, null));
      await pumpCandidateApp(tester, handler: QrServer().call, physicalHeight: 3000);
      await openMyQr(tester);
      await tester.tap(find.byKey(const Key('my-qr-copy')));
      await tester.pump();
      expect(copied, [_code]);
      expect(find.text('Code copied.'), findsOneWidget);
    });

    testWidgets('the code is asked for again before it expires, so a QR left on screen keeps working', (tester) async {
      final s = QrServer()..expiresAt = DateTime.now().toUtc().add(const Duration(hours: 3));
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await openMyQr(tester);
      expect(s.requests, 1);

      await tester.pump(const Duration(minutes: 100));
      expect(s.requests, 1);
      await tester.pump(const Duration(minutes: 15));
      await tester.pump();
      expect(s.requests, 2);
    });

    testWidgets('a failure offers Try again, which loads it', (tester) async {
      final s = QrServer()..status = 500;
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await openMyQr(tester);
      expect(find.text('Try again'), findsOneWidget);
      expect(find.byType(QrImageView), findsNothing);
      s.status = 200;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.byType(QrImageView), findsOneWidget);
    });

    testWidgets('with the feature off there is no My QR row', (tester) async {
      final s = QrServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (r.url.path.endsWith('meta/app-config')) return json({'minSupportedVersion': '1.0.0', 'features': {'BadgeScan': false}, 'supportEmail': 'support@hirehub.cc'});
        return s.call(r);
      }, physicalHeight: 3000);
      await tapTab(tester, 'Profile');
      expect(find.byKey(const Key('open-my-qr')), findsNothing);
    });

    testWidgets('at text scale 2 everything is still reachable', (tester) async {
      await pumpCandidateApp(tester, handler: QrServer().call, textScale: 2, physicalHeight: 3000);
      await openMyQr(tester);
      await tester.scrollUntilVisible(find.textContaining('read them the code'), 200, scrollable: find.byType(Scrollable).last);
      expect(tester.takeException(), isNull);
    });
  });

  group('Scan badge (recruiter)', () {
    const perms = ['ViewCandidates', 'EditCandidates', 'ViewKanbanBoard', 'MoveTicketStage'];

    Future<(FakeBadgeScanner, BadgeServer)> openScan(WidgetTester tester, {List<String>? permissions, ScannerIssue? issue}) async {
      final s = BadgeServer();
      final scanner = FakeBadgeScanner(issue: issue);
      await pumpRecruiterApp(tester, handler: s.call, permissions: permissions ?? perms, badgeScanner: scanner, physicalHeight: 3600);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('scan-badge')));
      await tester.pumpAndSettle();
      return (scanner, s);
    }

    Future<void> scan(WidgetTester tester, FakeBadgeScanner scanner, String raw) async {
      scanner.emit(raw);
      await tester.pumpAndSettle();
    }

    testWidgets('the Candidates tab offers Scan badge next to Capture CV', (tester) async {
      await pumpRecruiterApp(tester, handler: BadgeServer().call, permissions: perms);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('scan-badge')), findsOneWidget);
      expect(find.byKey(const Key('capture-cv')), findsOneWidget);
      expect(find.byTooltip('Scan badge'), findsOneWidget);
    });

    testWidgets('without ViewCandidates, or with the feature off, there is no Scan badge action', (tester) async {
      await pumpRecruiterApp(tester, handler: BadgeServer().call, permissions: ['ViewKanbanBoard', 'MoveTicketStage', 'EditCandidates']);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('scan-badge')), findsNothing);
      await tester.pumpWidget(const SizedBox());

      final s = BadgeServer();
      await pumpRecruiterApp(tester, handler: (r) async {
        if (r.url.path.endsWith('meta/app-config')) return json({'minSupportedVersion': '1.0.0', 'features': {'BadgeScan': false}, 'supportEmail': 'support@hirehub.cc'});
        return s.call(r);
      }, permissions: perms);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('scan-badge')), findsNothing);
    });

    testWidgets('a HireHub QR of a candidate opens the card, and Back returns to the scanner', (tester) async {
      final (scanner, s) = await openScan(tester);
      expect(find.byKey(const Key('fake-scanner')), findsOneWidget);

      await scan(tester, scanner, 'https://hirehub.cc/app/badge/${_code.toLowerCase()}');

      expect(s.scans.single, {'code': _code});
      expect(find.text('Alice Nurse'), findsWidgets);
      expect(find.text('Scan badge'), findsNothing);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('Scan badge'), findsOneWidget);
      expect(find.byKey(const Key('scan-busy')), findsNothing);
    });

    testWidgets('a person who is not a candidate yet opens the capture form with the email, and saving creates them without a file', (tester) async {
      final (scanner, s) = await openScan(tester);
      s.scanBody = {'candidateId': null, 'fullName': null, 'email': 'newcomer@example.com'};

      await scan(tester, scanner, badgeLinkFor(_code));

      expect(find.text('Check the details'), findsOneWidget);
      expect(find.textContaining('what the badge says'), findsOneWidget);
      expect(find.text('From the badge you scanned'), findsOneWidget);
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-email'))).controller!.text, 'newcomer@example.com');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, '');
      expect(find.byKey(const Key('capture-rescan')), findsNothing);

      await tester.enterText(find.byKey(const Key('field-first')), 'Nia');
      await tester.enterText(find.byKey(const Key('field-last')), 'Newcomer');
      await tester.enterText(find.byKey(const Key('field-note')), 'Dallas nurse expo');
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();

      expect(s.confirms.single['captureKey'], isNull);
      expect(s.confirms.single['fileName'], isNull);
      expect(s.confirms.single['firstName'], 'Nia');
      expect(s.confirms.single['email'], 'newcomer@example.com');
      expect(s.confirms.single['note'], 'Dallas nurse expo');
      expect(find.byKey(const Key('capture-done')), findsOneWidget);
      expect(find.textContaining('with the scan as their resume'), findsNothing);
      await tester.tap(find.byKey(const Key('capture-back-to-scan')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('fake-scanner')), findsOneWidget);
    });

    testWidgets('a vCard whose email is already a candidate opens that candidate', (tester) async {
      final (scanner, s) = await openScan(tester);

      await scan(tester, scanner, 'BEGIN:VCARD\nN:Nurse;Alice\nEMAIL:ALICE@example.com\nEND:VCARD');

      expect(s.searches, ['ALICE@example.com']);
      expect(s.scans, isEmpty);
      expect(find.text('Alice Nurse'), findsWidgets);
    });

    testWidgets('a vCard of somebody new opens the capture form filled with name, email and phone', (tester) async {
      final (scanner, s) = await openScan(tester);

      await scan(tester, scanner, 'BEGIN:VCARD\nN:Okafor;Maya\nTEL:+1 214 555 0100\nEMAIL:maya@example.com\nEND:VCARD');

      expect(s.searches, ['maya@example.com']);
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, 'Maya');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-last'))).controller!.text, 'Okafor');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-email'))).controller!.text, 'maya@example.com');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-phone'))).controller!.text, '+1 214 555 0100');
    });

    testWidgets('a MECARD or a plain email works the same, and the lookup failing still opens the form', (tester) async {
      final (scanner, s) = await openScan(tester);
      await scan(tester, scanner, 'MECARD:N:Okafor,Maya;EMAIL:maya@example.com;;');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-last'))).controller!.text, 'Okafor');
      await tester.pageBack();
      await tester.pumpAndSettle();

      s.searchable = [];
      await scan(tester, scanner, 'lee@example.com');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-email'))).controller!.text, 'lee@example.com');
      expect(tester.widget<TextFormField>(find.byKey(const Key('field-first'))).controller!.text, '');
    });

    testWidgets('saving a badge contact whose email turns out to be known shows the duplicate, like the CV capture', (tester) async {
      final (scanner, s) = await openScan(tester, permissions: perms);
      s.searchable = [];
      s.confirmStatus = 409;
      s.confirmProblem = {'code': 'duplicate_candidate', 'detail': 'Known.', 'existingCandidateId': 'c9', 'existingCandidateName': 'Maya Already'};

      await scan(tester, scanner, 'BEGIN:VCARD\nN:Okafor;Maya\nEMAIL:maya@example.com\nEND:VCARD');
      await tester.ensureVisible(find.byKey(const Key('capture-save')));
      await tester.tap(find.byKey(const Key('capture-save')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('capture-duplicate')), findsOneWidget);
      expect(find.textContaining('Maya Already'), findsWidgets);
    });

    testWidgets('an unknown, expired, forbidden or throttled code says so and stays on the scanner', (tester) async {
      final (scanner, s) = await openScan(tester);
      for (final (status, text) in [
        (404, 'may have expired'),
        (403, 'cannot look people up'),
        (429, 'Too many scans'),
        (500, 'Nope'),
      ]) {
        s.scanStatus = status;
        await tester.enterText(find.byKey(const Key('badge-manual-field')), _code);
        await tester.tap(find.byKey(const Key('badge-manual-go')));
        await tester.pumpAndSettle();
        expect(find.byKey(const Key('scan-message')), findsOneWidget, reason: '$status');
        expect(find.textContaining(text), findsWidgets, reason: '$status');
        expect(find.text('Scan badge'), findsOneWidget);
      }
    });

    testWidgets('a QR that is not a badge says so, and nothing is asked of the server', (tester) async {
      final (scanner, s) = await openScan(tester);

      await scan(tester, scanner, 'https://example.com/menu');

      expect(find.text('That is not a HireHub badge'), findsOneWidget);
      expect(s.log.requests.where((r) => r.url.path.contains('recruiter/candidates')), isEmpty);
    });

    testWidgets('the camera seeing the same QR again while it is being looked up asks once', (tester) async {
      final (scanner, s) = await openScan(tester);
      scanner.emit(badgeLinkFor(_code));
      scanner.emit(badgeLinkFor(_code));
      await tester.pumpAndSettle();
      expect(s.scans, hasLength(1));
    });

    testWidgets('without EditCandidates, somebody new is explained instead of opening the form', (tester) async {
      final (scanner, s) = await openScan(tester, permissions: ['ViewCandidates', 'ViewKanbanBoard', 'MoveTicketStage']);
      s.scanBody = {'candidateId': null, 'fullName': null, 'email': 'newcomer@example.com'};

      await scan(tester, scanner, badgeLinkFor(_code));

      expect(find.text('Not a candidate yet'), findsOneWidget);
      expect(find.textContaining('newcomer@example.com is not in HireHub'), findsOneWidget);
      expect(find.byKey(const Key('field-first')), findsNothing);
    });

    testWidgets('a refused camera permission shows a notice, and typing the code or an email still works', (tester) async {
      final (scanner, s) = await openScan(tester, issue: ScannerIssue.permissionDenied);

      expect(find.byKey(const Key('scanner-unavailable')), findsOneWidget);
      expect(find.text('Camera access is off'), findsOneWidget);
      expect(find.byKey(const Key('fake-scanner')), findsNothing);

      await tester.enterText(find.byKey(const Key('badge-manual-field')), 'k7m2-qx3t-b4nc');
      await tester.tap(find.byKey(const Key('badge-manual-go')));
      await tester.pumpAndSettle();
      expect(s.scans.single, {'code': _code});
      expect(find.text('Alice Nurse'), findsWidgets);
      await tester.pageBack();
      await tester.pumpAndSettle();

      await tester.enterText(find.byKey(const Key('badge-manual-field')), 'alice@example.com');
      await tester.tap(find.byKey(const Key('badge-manual-go')));
      await tester.pumpAndSettle();
      expect(s.searches, ['alice@example.com']);
      expect(find.text('Alice Nurse'), findsWidgets);
    });

    testWidgets('a device without a camera says so', (tester) async {
      await openScan(tester, issue: ScannerIssue.unavailable);
      expect(find.text('No camera to scan with'), findsOneWidget);
      expect(find.byKey(const Key('badge-manual-field')), findsOneWidget);
    });

    testWidgets('a code from a deep link is looked up as the screen opens', (tester) async {
      final s = BadgeServer();
      final scanner = FakeBadgeScanner();
      await pumpRecruiterApp(tester, handler: s.call, permissions: perms, badgeScanner: scanner, physicalHeight: 3600);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      final context = tester.element(find.byType(Scaffold).first);
      context.go(Routes.scanBadge(code: _code));
      await tester.pumpAndSettle();
      expect(s.scans.single, {'code': _code});
      expect(find.text('Alice Nurse'), findsWidgets);
    });

    testWidgets('at text scale 2 the scanner screen has no overflow', (tester) async {
      final s = BadgeServer();
      await pumpRecruiterApp(tester, handler: s.call, permissions: perms, badgeScanner: FakeBadgeScanner(), textScale: 2, physicalHeight: 3600);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('scan-badge')));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.byKey(const Key('badge-manual-go')), 200, scrollable: find.byType(Scrollable).first);
      expect(tester.takeException(), isNull);
    });
  });
}
