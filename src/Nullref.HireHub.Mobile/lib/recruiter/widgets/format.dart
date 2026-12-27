import '../models/recruiter_models.dart';

export '../../core/util/format.dart';

/// "Today in stage: 3 days" style label for a board card.
String daysInStageLabel(TicketCard card) {
  final d = card.daysInStage;
  final days = d == 0 ? 'Today in stage' : (d == 1 ? '1 day in stage' : '$d days in stage');
  return days;
}

/// "Connected", "No answer"... for a logged call or text; empty when there is none.
String outcomeLabel(ContactOutcome? outcome) => outcome?.label ?? '';

/// "2 min 5 s" for a logged call duration.
String durationLabel(int seconds) {
  if (seconds < 60) return '$seconds s';
  final m = seconds ~/ 60;
  final s = seconds % 60;
  return s == 0 ? '$m min' : '$m min $s s';
}
