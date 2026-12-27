/// What a scanned QR code says, for the recruiter's "Scan badge" (MOBILE-APP-PLAN.md section 11, phase 3).
///
/// Payload scheme (documented in the app README):
///
/// 1. **HireHub candidate QR** ("My QR" in the candidate Profile): `https://hirehub.cc/app/badge/{code}`. The custom-scheme form
///    `hirehub://badge/{code}` and the bare code are read too (so a code can be typed). `{code}` is an opaque 12-character code
///    (upper-case A-Z and 2-7) the server made for the candidate in one agency, valid 24 hours. It holds no name, email or id: a recruiter
///    of the same agency sends it to `POST recruiter/candidates/scan` and the server answers with the candidate.
/// 2. **Contact cards** on conference badges: a vCard (`BEGIN:VCARD ... END:VCARD`), a MECARD (`MECARD:N:Last,First;TEL:...;EMAIL:...;;`),
///    a `mailto:` link or a plain email address. They are read on the phone (name, email, phone) and prefill the Capture CV review form;
///    nothing about them is sent anywhere until the recruiter saves.
library;

/// The hosts of HireHub links (the same as the deep links).
const badgeHosts = {'hirehub.cc', 'www.hirehub.cc'};

/// The QR content for a candidate's code.
String badgeLinkFor(String code) => 'https://hirehub.cc/app/badge/$code';

final _codeShape = RegExp(r'^[A-Z2-7]{12}$');

/// A code as the server stores it (trimmed, upper-case, hyphens and spaces dropped), or null when what was given cannot be a code.
String? normalizeBadgeCode(String? raw) {
  if (raw == null) return null;
  final code = raw.replaceAll(RegExp(r'[\s-]'), '').toUpperCase();
  return _codeShape.hasMatch(code) ? code : null;
}

/// The code of a `https://hirehub.cc/app/badge/{code}` or `hirehub://badge/{code}` link, or null for any other link.
String? badgeCodeFromUri(Uri uri) {
  final isWeb = uri.scheme == 'https' || uri.scheme == 'http';
  if (isWeb && !badgeHosts.contains(uri.host)) return null;
  if (!isWeb && uri.scheme != 'hirehub') return null;
  final segments = [
    if (!isWeb && uri.host.isNotEmpty) uri.host,
    ...uri.pathSegments.where((s) => s.isNotEmpty),
  ];
  final at = segments.indexOf('badge');
  if (at < 0 || (isWeb && at != 1) || (isWeb && segments[0] != 'app') || (!isWeb && at != 0) || segments.length != at + 2) return null;
  return normalizeBadgeCode(segments[at + 1]);
}

sealed class BadgePayload {
  const BadgePayload();
}

/// A HireHub candidate QR.
class BadgeCodePayload extends BadgePayload {
  const BadgeCodePayload(this.code);
  final String code;
}

/// A contact card (vCard, MECARD, mailto or an email address). Any of the parts can be missing, but not all of them.
class BadgeContactPayload extends BadgePayload {
  const BadgeContactPayload({this.firstName, this.lastName, this.email, this.phone});
  final String? firstName;
  final String? lastName;
  final String? email;
  final String? phone;

  String get fullName => [firstName, lastName].whereType<String>().join(' ');
}

final _emailShape = RegExp(r'^[^@\s;,:<>]+@[^@\s;,:<>]+\.[^@\s;,:<>]+$');

/// Reads what a scanned QR holds, or null when it is neither a HireHub code nor a contact card.
BadgePayload? parseBadgePayload(String? raw) {
  final text = raw?.trim();
  if (text == null || text.isEmpty) return null;

  final upper = text.toUpperCase();
  if (upper.startsWith('BEGIN:VCARD')) return _parseVCard(text);
  if (upper.startsWith('MECARD:')) return _parseMeCard(text.substring(7));

  if (upper.startsWith('MAILTO:')) {
    final address = Uri.decodeComponent(text.substring(7).split('?').first).trim();
    return _emailShape.hasMatch(address) ? BadgeContactPayload(email: address) : null;
  }
  if (_emailShape.hasMatch(text)) return BadgeContactPayload(email: text);

  final code = normalizeBadgeCode(text);
  if (code != null) return BadgeCodePayload(code);

  final uri = Uri.tryParse(text);
  if (uri != null && uri.hasScheme) {
    final fromLink = badgeCodeFromUri(uri);
    if (fromLink != null) return BadgeCodePayload(fromLink);
  }
  return null;
}

String? _blank(String? value) {
  final v = value?.trim();
  return v == null || v.isEmpty ? null : v;
}

String _unescape(String value) =>
    value.replaceAll(r'\n', ' ').replaceAll(r'\N', ' ').replaceAll(r'\,', ',').replaceAll(r'\;', ';').replaceAll(r'\:', ':').replaceAll(r'\\', r'\');

/// Splits on [separator] except where it is escaped with a backslash.
List<String> _splitUnescaped(String value, String separator) {
  final parts = <String>[];
  final current = StringBuffer();
  for (var i = 0; i < value.length; i++) {
    final c = value[i];
    if (c == r'\' && i + 1 < value.length) {
      current..write(c)..write(value[i + 1]);
      i++;
    } else if (c == separator) {
      parts.add(current.toString());
      current.clear();
    } else {
      current.write(c);
    }
  }
  parts.add(current.toString());
  return parts;
}

/// "First Last" into its parts (the last word is the last name).
(String?, String?) _splitDisplayName(String name) {
  final words = name.trim().split(RegExp(r'\s+')).where((w) => w.isNotEmpty).toList();
  if (words.isEmpty) return (null, null);
  if (words.length == 1) return (words.first, null);
  return (words.sublist(0, words.length - 1).join(' '), words.last);
}

BadgeContactPayload? _contact({String? first, String? last, String? email, String? phone}) {
  final mail = _blank(email);
  final safeEmail = mail != null && _emailShape.hasMatch(mail) ? mail : null;
  final contact = BadgeContactPayload(firstName: _blank(first), lastName: _blank(last), email: safeEmail, phone: _blank(phone));
  final empty = contact.firstName == null && contact.lastName == null && contact.email == null && contact.phone == null;
  return empty ? null : contact;
}

BadgeContactPayload? _parseVCard(String text) {
  // Lines continue on the next line when it starts with a space or a tab.
  final lines = text.replaceAll('\r\n', '\n').replaceAll('\r', '\n').replaceAll(RegExp(r'\n[ \t]'), '').split('\n');
  String? first, last, display, email, phone;
  for (final line in lines) {
    final colon = line.indexOf(':');
    if (colon <= 0) continue;
    var name = line.substring(0, colon).split(';').first.toUpperCase();
    final dot = name.indexOf('.');
    if (dot >= 0) name = name.substring(dot + 1);
    final value = line.substring(colon + 1);
    switch (name) {
      case 'N':
        final parts = _splitUnescaped(value, ';');
        last ??= _blank(_unescape(parts[0]));
        if (parts.length > 1) first ??= _blank(_unescape(parts[1]));
      case 'FN':
        display ??= _blank(_unescape(value));
      case 'EMAIL':
        email ??= _blank(_unescape(value));
      case 'TEL':
        phone ??= _blank(_unescape(value).replaceFirst(RegExp('^tel:', caseSensitive: false), ''));
    }
  }
  if (first == null && last == null && display != null) (first, last) = _splitDisplayName(display);
  return _contact(first: first, last: last, email: email, phone: phone);
}

BadgeContactPayload? _parseMeCard(String body) {
  String? first, last, email, phone;
  for (final field in _splitUnescaped(body, ';')) {
    final colon = field.indexOf(':');
    if (colon <= 0) continue;
    final name = field.substring(0, colon).toUpperCase();
    final value = _unescape(field.substring(colon + 1));
    switch (name) {
      case 'N':
        final comma = value.indexOf(',');
        if (comma >= 0) {
          last = _blank(value.substring(0, comma));
          first = _blank(value.substring(comma + 1));
        } else {
          (first, last) = _splitDisplayName(value);
        }
      case 'EMAIL':
        email ??= value;
      case 'TEL':
        phone ??= value;
    }
  }
  return _contact(first: first, last: last, email: email, phone: phone);
}
