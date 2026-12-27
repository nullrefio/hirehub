import 'package:intl/intl.dart';

/// "just now", "5 min ago", "3 h ago", "Yesterday", "Mar 4".
String relativeTime(DateTime when, {DateTime? now}) {
  final current = now ?? DateTime.now();
  final diff = current.difference(when);
  if (diff.inMinutes < 1) return 'Just now';
  if (diff.inMinutes < 60) return '${diff.inMinutes} min ago';
  if (diff.inHours < 24) return '${diff.inHours} h ago';
  if (diff.inDays == 1) return 'Yesterday';
  if (diff.inDays < 7) return '${diff.inDays} days ago';
  return DateFormat.MMMd().format(when.toLocal());
}

String clockTime(DateTime when) => DateFormat.jm().format(when.toLocal());

String dateTimeLabel(DateTime when) => DateFormat.MMMd().add_jm().format(when.toLocal());
