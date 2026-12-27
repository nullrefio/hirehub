import 'package:flutter/material.dart';

import '../../core/widgets/feedback.dart';
import '../services/recruiter_api.dart';
import 'sheets.dart';

export '../../core/widgets/feedback.dart';

/// Quick note without a candidate screen (from a pipeline or Today card): the sheet, then the
/// save, with a Retry snackbar when it fails.
Future<void> saveQuickNote(BuildContext context, {required RecruiterApi api, required String candidateId, required String candidateName}) async {
  final note = await showQuickNoteSheet(context, candidateName: candidateName);
  if (note == null || !context.mounted) return;
  await _postNote(context, api, candidateId, note);
}

Future<void> _postNote(BuildContext context, RecruiterApi api, String candidateId, QuickNote note) async {
  final messenger = ScaffoldMessenger.maybeOf(context);
  try {
    await api.addNote(candidateId, note.body, voice: note.voice);
    if (context.mounted) showInfo(context, 'Note saved');
  } catch (e) {
    messenger
      ?..clearSnackBars()
      ..showSnackBar(
        SnackBar(
          key: const Key('retry-snackbar'),
          content: const Text('The note was not saved.'),
          duration: const Duration(seconds: 8),
          action: SnackBarAction(label: 'Retry', onPressed: () => _retryNote(messenger, api, candidateId, note)),
        ),
      );
  }
}

Future<void> _retryNote(ScaffoldMessengerState messenger, RecruiterApi api, String candidateId, QuickNote note) async {
  try {
    await api.addNote(candidateId, note.body, voice: note.voice);
    messenger
      ..clearSnackBars()
      ..showSnackBar(const SnackBar(content: Text('Note saved')));
  } catch (_) {
    messenger
      ..clearSnackBars()
      ..showSnackBar(const SnackBar(content: Text('The note could not be saved. Check your connection.')));
  }
}
