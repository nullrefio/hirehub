import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/speech/speech_engine.dart' show SpeechAvailability;

import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';
import 'helpers/speech_fakes.dart';
import 'recruiter_screens_test.dart' show Server, openBoard;

Future<void> openCardNoteSheet(WidgetTester tester, Server s, FakeSpeechEngine engine) async {
  await pumpRecruiterApp(tester, handler: s.call, speechEngine: engine);
  s.today = todayJson(newApplicants: [ticketJson()]);
  await tester.tap(find.text('Candidates'));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('candidate-c1')));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(const Key('add-note-appbar')));
  await tester.pumpAndSettle();
}

/// What a screen reader says for the mic: the node's label plus its tooltip.
String micSpoken(WidgetTester tester) {
  final node = tester.getSemantics(find.byKey(const Key('note-mic')));
  return '${node.label} ${node.tooltip}';
}

void main() {
  group('Voice notes (quick-note sheet)', () {
    testWidgets('dictate, see the live transcript, edit, save: stored as VoiceNote with only the text', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine();
      await openCardNoteSheet(tester, s, engine);

      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      expect(engine.calls, ['prepare', 'start']);
      expect(find.byKey(const Key('note-listening')), findsOneWidget);
      expect(tester.widget<FilledButton>(find.byKey(const Key('note-save'))).onPressed, isNull, reason: 'stop first');

      engine.hear('prefers night');
      await tester.pump();
      expect(find.text('prefers night'), findsOneWidget, reason: 'live transcript');
      engine.hear('prefers night shifts in Rome', isFinal: true);
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      expect(engine.calls.last, 'stop');
      expect(find.byKey(const Key('note-listening')), findsNothing);

      await tester.enterText(find.byKey(const Key('note-field')), 'Prefers night shifts in Rome.');
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();

      expect(jsonDecode(s.log.where('POST', '/notes').single.body), {'body': 'Prefers night shifts in Rome.', 'kind': 'VoiceNote'});
      expect(find.text('Note saved'), findsOneWidget);
    });

    testWidgets('dictation appends to what was typed and a typed-only note stays a plain note', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine();
      await openCardNoteSheet(tester, s, engine);
      await tester.enterText(find.byKey(const Key('note-field')), 'Called back.');
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('free from March', isFinal: true);
      engine.endBySilence();
      await tester.pumpAndSettle();
      expect(tester.widget<TextField>(find.byKey(const Key('note-field'))).controller!.text, 'Called back. free from March');
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/notes').single.body), {'body': 'Called back. free from March', 'kind': 'VoiceNote'});
    });

    testWidgets('a typed-only note stays a plain note even though the mic is there', (tester) async {
      final plain = Server();
      await openCardNoteSheet(tester, plain, FakeSpeechEngine());
      await tester.enterText(find.byKey(const Key('note-field')), 'Typed only');
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(plain.log.where('POST', '/notes').single.body), {'body': 'Typed only'});
    });

    testWidgets('a failed voice note keeps its kind when Retry is used', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine();
      await openCardNoteSheet(tester, s, engine);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('night shifts', isFinal: true);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      s.noteStatus = 500;
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(find.text('Retry'), findsOneWidget);
      s.noteStatus = 200;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      final posts = s.log.where('POST', '/notes');
      expect(posts, hasLength(2));
      expect(jsonDecode(posts.last.body)['kind'], 'VoiceNote');
    });

    testWidgets('permission denied: explains, offers typing, and the note still saves', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine(availability: SpeechAvailability.denied);
      await openCardNoteSheet(tester, s, engine);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('note-voice-notice')), findsOneWidget);
      expect(find.textContaining('Microphone access is off'), findsOneWidget);
      expect(engine.calls, ['prepare']);
      await tester.enterText(find.byKey(const Key('note-field')), 'Typed instead');
      await tester.pump();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/notes').single.body), {'body': 'Typed instead'});
    });

    testWidgets('no recogniser on the device: a clear fallback, and trying again asks again', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine(availability: SpeechAvailability.unavailable);
      await openCardNoteSheet(tester, s, engine);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      expect(find.textContaining('not available on this device'), findsOneWidget);
      engine.availability = SpeechAvailability.available;
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('note-voice-notice')), findsNothing);
      expect(find.byKey(const Key('note-listening')), findsOneWidget);
      expect(engine.calls, ['prepare', 'prepare', 'start']);
    });

    testWidgets('a recognition error mid-way stops listening, keeps the text and lets the person type', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine();
      await openCardNoteSheet(tester, s, engine);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('half a sentence');
      engine.fail('error_network');
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('note-listening')), findsNothing);
      expect(find.textContaining('Dictation stopped'), findsOneWidget);
      expect(tester.widget<TextField>(find.byKey(const Key('note-field'))).controller!.text, 'half a sentence');
      expect(tester.widget<FilledButton>(find.byKey(const Key('note-save'))).onPressed, isNotNull);
    });

    testWidgets('closing the sheet while listening cancels the recogniser', (tester) async {
      final engine = FakeSpeechEngine();
      await openCardNoteSheet(tester, Server(), engine);
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      await tester.tapAt(const Offset(20, 40));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('quick-note-sheet')), findsNothing);
      expect(engine.calls.last, 'cancel');
    });

    testWidgets('the mic is available from a pipeline card', (tester) async {
      final s = Server();
      final engine = FakeSpeechEngine();
      await pumpRecruiterApp(tester, handler: s.call, speechEngine: engine);
      await openBoard(tester);
      await tester.tap(find.byKey(const Key('card-actions-t1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('action-note')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('left a message', isFinal: true);
      engine.endBySilence();
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/candidates/c1/notes').single.body), {'body': 'left a message', 'kind': 'VoiceNote'});
    });

    testWidgets('the mic is available from Today', (tester) async {
      final s = Server()..today = todayJson(newApplicants: [ticketJson()]);
      final engine = FakeSpeechEngine();
      await pumpRecruiterApp(tester, handler: s.call, speechEngine: engine);
      await tester.tap(find.byKey(const Key('note-t1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      engine.hear('call tomorrow', isFinal: true);
      engine.endBySilence();
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('note-save')));
      await tester.pumpAndSettle();
      expect(jsonDecode(s.log.where('POST', '/notes').single.body), {'body': 'call tomorrow', 'kind': 'VoiceNote'});
    });

    testWidgets('accessibility: the mic is a labelled 48dp button and its label follows the state; large text still fits', (tester) async {
      final handle = tester.ensureSemantics();
      final engine = FakeSpeechEngine();
      await pumpRecruiterApp(tester, handler: Server().call, speechEngine: engine, textScale: 2);
      await tester.tap(find.text('Candidates'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('candidate-c1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('add-note-appbar')));
      await tester.pumpAndSettle();
      expect(micSpoken(tester), contains('Dictate a note'));
      expect(tester.getSize(find.byKey(const Key('note-mic'))).shortestSide, greaterThanOrEqualTo(48));
      await tester.tap(find.byKey(const Key('note-mic')));
      await tester.pumpAndSettle();
      expect(micSpoken(tester), contains('Stop dictating'));
      expect(tester.getSemantics(find.byKey(const Key('note-listening'))).flagsCollection.isLiveRegion, isTrue);
      expect(tester.takeException(), isNull);
      handle.dispose();
    });
  });
}
