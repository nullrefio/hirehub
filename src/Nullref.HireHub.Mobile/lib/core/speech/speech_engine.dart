import 'package:flutter/foundation.dart';
import 'package:speech_to_text/speech_to_text.dart';

/// Whether dictation can be used on this device.
enum SpeechAvailability {
  /// Ready: the microphone is allowed and the device can recognise speech on its own.
  available,

  /// The person refused (or has switched off) the microphone or speech permission.
  denied,

  /// No on-device recogniser (no speech service, no offline language pack).
  unavailable,
}

/// Speech to text, on the device. The screens depend on this interface only, so tests swap in a
/// fake engine. Audio is never recorded or sent anywhere: the
/// recogniser hands back text and only the text the person saves is ever uploaded.
abstract class SpeechEngine {
  /// Asks for the microphone / speech permission when needed and reports whether dictation works.
  /// Never throws.
  Future<SpeechAvailability> prepare();

  /// Starts listening. [onText] receives the transcript of this session so far (it replaces the
  /// previous one; [isFinal] is true for the last). [onDone] fires when listening ends by itself
  /// (silence, time limit) or after [stop]. [onError] fires with a short reason when recognition
  /// fails mid-way.
  Future<void> start({required void Function(String text, bool isFinal) onText, required VoidCallback onDone, required void Function(String reason) onError});

  /// Ends the session; the transcript heard so far is delivered through [onText] first.
  Future<void> stop();

  /// Ends the session and drops what was heard.
  Future<void> cancel();
}

/// The real engine: the `speech_to_text` plugin (Android SpeechRecognizer, iOS Speech framework),
/// asked to recognise on the device (`onDevice: true`) so audio does not go to a speech service.
/// Every call is guarded: a missing plugin or a refused permission is "not available", never a crash.
class PlatformSpeechEngine implements SpeechEngine {
  PlatformSpeechEngine({SpeechToText? speech}) : _speech = speech ?? SpeechToText();

  final SpeechToText _speech;
  bool _ready = false;
  VoidCallback? _onDone;
  void Function(String reason)? _onError;
  bool _stopping = false;

  @override
  Future<SpeechAvailability> prepare() async {
    try {
      _ready = await _speech.initialize(onStatus: _status, onError: (e) => _onError?.call(e.errorMsg));
      if (_ready) return SpeechAvailability.available;
      return await _speech.hasPermission ? SpeechAvailability.unavailable : SpeechAvailability.denied;
    } catch (_) {
      return SpeechAvailability.unavailable;
    }
  }

  void _status(String status) {
    if (status == SpeechToText.doneStatus || status == SpeechToText.notListeningStatus) {
      final done = _onDone;
      if (done != null && !_stopping) done();
    }
  }

  @override
  Future<void> start({required void Function(String text, bool isFinal) onText, required VoidCallback onDone, required void Function(String reason) onError}) async {
    _onDone = onDone;
    _onError = onError;
    _stopping = false;
    try {
      await _speech.listen(
        onResult: (r) => onText(r.recognizedWords, r.finalResult),
        listenOptions: SpeechListenOptions(listenFor: const Duration(minutes: 2), pauseFor: const Duration(seconds: 6), partialResults: true, onDevice: true, cancelOnError: true, listenMode: ListenMode.dictation),
      );
    } catch (e) {
      onError('Dictation could not start.');
    }
  }

  @override
  Future<void> stop() async {
    _stopping = true;
    try {
      await _speech.stop();
    } catch (_) {}
    final done = _onDone;
    _onDone = null;
    done?.call();
  }

  @override
  Future<void> cancel() async {
    _stopping = true;
    _onDone = null;
    try {
      await _speech.cancel();
    } catch (_) {}
  }
}
