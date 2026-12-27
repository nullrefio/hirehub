import 'package:flutter/foundation.dart';
import 'package:flutter_timezone/flutter_timezone.dart';

import '../models/recruiter_models.dart';
import 'load_status.dart';
import 'recruiter_api.dart';

/// Reads the device's IANA time zone (null when it cannot be read).
typedef TimeZoneReader = Future<String?> Function();

Future<String?> deviceTimeZone() async {
  try {
    return (await FlutterTimezone.getLocalTimezone()).identifier;
  } catch (_) {
    return null;
  }
}

/// Loads `GET recruiter/today`. The last result stays in memory while a refresh runs, so pulling
/// to refresh never blanks the screen.
class TodayController extends ChangeNotifier {
  TodayController({required this.api, TimeZoneReader? timeZone}) : _timeZone = timeZone ?? deviceTimeZone;

  final RecruiterApi api;
  final TimeZoneReader _timeZone;

  LoadStatus status = LoadStatus.loading;
  RecruiterToday? today;
  String? error;

  /// Set when a refresh failed but older data is still shown.
  String? refreshError;

  Future<void> load() async {
    try {
      final data = await api.today(timeZone: await _timeZone());
      today = data;
      status = LoadStatus.ready;
      error = null;
      refreshError = null;
    } catch (e) {
      if (today == null) {
        status = LoadStatus.error;
        error = errorText(e);
      } else {
        refreshError = errorText(e);
      }
    }
    notifyListeners();
  }

  /// The hiring manager's thumbs on [card]: it leaves "Candidates to review" at once and comes
  /// back when the server refuses. Returns null on success or the message to show.
  Future<String?> review(TicketCard card, {required bool up, String? comment}) async {
    final before = today;
    if (before == null) return null;
    today = before.withoutToReview(card.ticketId);
    notifyListeners();
    try {
      await api.reviewTicket(card.ticketId, up: up, comment: comment == null || comment.isEmpty ? null : comment);
      return null;
    } catch (e) {
      today = before;
      notifyListeners();
      return errorText(e);
    }
  }
}
