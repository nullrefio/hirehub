import 'dart:convert';
import 'dart:typed_data';

import 'package:share_plus/share_plus.dart';
import 'package:url_launcher/url_launcher.dart';

/// Opens a URL in another app (tests pass a fake).
typedef UrlOpener = Future<bool> Function(Uri uri);

/// Opens interview video links (http and https only) in the browser or the meeting app.
class LinkLauncher {
  LinkLauncher({UrlOpener? opener}) : _open = opener ?? ((uri) => launchUrl(uri, mode: LaunchMode.externalApplication));

  final UrlOpener _open;

  /// The link inside [text] when it is a web link, else null (an address or "Video call").
  static Uri? webLink(String? text) {
    final uri = Uri.tryParse((text ?? '').trim());
    if (uri == null || !(uri.scheme == 'https' || uri.scheme == 'http') || uri.host.isEmpty) return null;
    return uri;
  }

  Future<bool> open(String url) async {
    final uri = webLink(url);
    if (uri == null) return false;
    try {
      return await _open(uri);
    } catch (_) {
      return false;
    }
  }
}

/// What the calendar entry of a booked interview contains.
class CalendarEvent {
  const CalendarEvent({required this.id, required this.title, required this.start, required this.end, this.location, this.description});

  final String id;
  final String title;
  final DateTime start;
  final DateTime end;
  final String? location;
  final String? description;
}

/// Hands a booked interview to the phone's calendar: an `.ics` file shared through the system
/// sheet (any calendar app can import it). Tests pass a fake [sharer].
class CalendarExporter {
  CalendarExporter({Future<void> Function(String fileName, List<int> bytes)? sharer}) : _share = sharer ?? _shareIcs;

  final Future<void> Function(String fileName, List<int> bytes) _share;

  Future<void> add(CalendarEvent event) => _share('interview.ics', utf8.encode(buildIcs(event)));

  static Future<void> _shareIcs(String fileName, List<int> bytes) async {
    await SharePlus.instance.share(
      ShareParams(files: [XFile.fromData(Uint8List.fromList(bytes), mimeType: 'text/calendar', name: fileName)], fileNameOverrides: [fileName]),
    );
  }
}

String _utc(DateTime t) {
  final u = t.toUtc();
  String two(int n) => n.toString().padLeft(2, '0');
  return '${u.year.toString().padLeft(4, '0')}${two(u.month)}${two(u.day)}T${two(u.hour)}${two(u.minute)}${two(u.second)}Z';
}

String _escape(String text) =>
    text.replaceAll('\\', '\\\\').replaceAll(';', '\\;').replaceAll(',', '\\,').replaceAll('\r\n', '\\n').replaceAll('\n', '\\n');

/// An RFC 5545 calendar with the one event, with CRLF line endings and escaped text.
String buildIcs(CalendarEvent e) {
  final lines = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//HireHub//Mobile//EN',
    'CALSCALE:GREGORIAN',
    'METHOD:PUBLISH',
    'BEGIN:VEVENT',
    'UID:${e.id}@hirehub.cc',
    'DTSTAMP:${_utc(DateTime.now())}',
    'DTSTART:${_utc(e.start)}',
    'DTEND:${_utc(e.end)}',
    'SUMMARY:${_escape(e.title)}',
    if (e.location != null && e.location!.trim().isNotEmpty) 'LOCATION:${_escape(e.location!.trim())}',
    if (e.description != null && e.description!.trim().isNotEmpty) 'DESCRIPTION:${_escape(e.description!.trim())}',
    'BEGIN:VALARM',
    'TRIGGER:-PT1H',
    'ACTION:DISPLAY',
    'DESCRIPTION:Interview in one hour',
    'END:VALARM',
    'END:VEVENT',
    'END:VCALENDAR',
  ];
  return '${lines.join('\r\n')}\r\n';
}
