import 'dart:ui' show VoidCallback;

import 'package:hirehub_mobile/core/speech/speech_engine.dart';

/// A speech engine that hears what the test tells it to. No microphone, no plugin.
class FakeSpeechEngine implements SpeechEngine {
  FakeSpeechEngine({this.availability = SpeechAvailability.available});

  SpeechAvailability availability;
  final List<String> calls = [];
  bool listening = false;
  void Function(String text, bool isFinal)? _onText;
  VoidCallback? _onDone;
  void Function(String reason)? _onError;

  /// What stop() delivers as the final transcript, if anything.
  String? finalOnStop;

  @override
  Future<SpeechAvailability> prepare() async {
    calls.add('prepare');
    return availability;
  }

  @override
  Future<void> start({required void Function(String text, bool isFinal) onText, required VoidCallback onDone, required void Function(String reason) onError}) async {
    calls.add('start');
    listening = true;
    _onText = onText;
    _onDone = onDone;
    _onError = onError;
  }

  /// A partial or final transcript of the session so far.
  void hear(String text, {bool isFinal = false}) => _onText?.call(text, isFinal);

  /// The recogniser ends by itself (silence).
  void endBySilence() {
    listening = false;
    _onDone?.call();
  }

  void fail(String reason) {
    listening = false;
    _onError?.call(reason);
  }

  @override
  Future<void> stop() async {
    calls.add('stop');
    if (finalOnStop != null) _onText?.call(finalOnStop!, true);
    listening = false;
    _onDone?.call();
  }

  @override
  Future<void> cancel() async {
    calls.add('cancel');
    listening = false;
  }
}
