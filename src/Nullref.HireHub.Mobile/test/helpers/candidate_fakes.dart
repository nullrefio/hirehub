import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/app.dart';
import 'package:hirehub_mobile/candidate/services/credentials_controller.dart';
import 'package:hirehub_mobile/candidate/services/device_actions.dart';
import 'package:hirehub_mobile/candidate/services/referral_sharing.dart';
import 'package:hirehub_mobile/core/documents/document_capture.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import 'package:hirehub_mobile/core/push/push_transport.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:http/http.dart' as http;

import 'credential_fakes.dart' show inlineRunner;
import 'fakes.dart';

/// A signed-in candidate (no biometric lock) on a phone-sized surface, with the server of
/// [handler] (anything it does not answer falls back to [fakeServer], which has no candidate data).
Future<Harness> pumpCandidateApp(
  WidgetTester tester, {
  required Future<http.Response?> Function(http.Request request) handler,
  Map<String, String>? stored,
  double textScale = 1,
  double physicalHeight = 2532,
  LinkLauncher? linkLauncher,
  CalendarExporter? calendarExporter,
  DocumentCapture? documentCapture,
  DocumentSharer? documentSharer,
  ReferralSharer? referralSharer,
  bool settle = true,
  bool demoLogin = false,
}) async {
  tester.view.physicalSize = Size(1170, physicalHeight);
  tester.view.devicePixelRatio = 3;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearAllTestValues);
  final h = Harness(
    handler: (request) async => await handler(request) ?? await fakeServer(request),
    store: MemoryKeyValueStore(stored ?? candidateStored),
    biometrics: FakeBiometrics(available: false),
  );
  final deps = AppDependencies(
    store: h.store,
    apiBaseUrl: baseUrl,
    appVersion: '1.0.0',
    biometrics: h.biometrics,
    pushTransport: NoPushTransport(),
    enableDeepLinks: false,
    api: h.api,
    timeZone: () async => 'Europe/Rome',
    linkLauncher: linkLauncher,
    calendarExporter: calendarExporter,
    documentCapture: documentCapture,
    documentPreparer: DocumentPreparer(runner: inlineRunner),
    documentSharer: documentSharer,
    referralSharer: referralSharer,
    demoLogin: demoLogin,
  );
  await tester.pumpWidget(HireHubApp(dependencies: deps));
  if (settle) await tester.pumpAndSettle();
  return h;
}

const candidateStored = {
  'candidate_refresh': 'acme.c',
  'candidate_meta': '{"tenantSlug":"acme","tenantName":"Acme Staffing","email":"nora@example.com"}',
  'biometric_enabled': '0',
};

/// A link launcher that records what it was asked to open.
class FakeLinks extends LinkLauncher {
  FakeLinks() : super(opener: (_) async => true);

  final List<String> opened = [];

  @override
  Future<bool> open(String url) async {
    opened.add(url);
    return LinkLauncher.webLink(url) != null;
  }
}

/// A calendar exporter that records the .ics it was asked to share.
class FakeCalendar extends CalendarExporter {
  FakeCalendar({this.fail = false}) : super(sharer: (_, _) async {});

  final List<CalendarEvent> added = [];
  final bool fail;

  @override
  Future<void> add(CalendarEvent event) async {
    if (fail) throw Exception('no calendar');
    added.add(event);
  }
}

Future<void> tapTab(WidgetTester tester, String label) async {
  await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)));
  await tester.pumpAndSettle();
}

// --- JSON builders (shapes of openapi-v1.json) ---

Map<String, dynamic> applicationJson({
  String id = 'a1',
  String job = 'ICU RN',
  String? facility = 'Mercy Hospital',
  String? location = 'Dallas, TX',
  String stage = 'Interviewing',
  String kind = 'Active',
  List<Map<String, dynamic>> pending = const [],
  String updated = '2026-09-30T09:00:00Z',
  String? contact = 'Rita Recruiter',
  String? outcome,
}) =>
    {
      'id': id,
      'jobTitle': job,
      'facility': facility,
      'location': location,
      'stageLabel': stage,
      'stageKind': kind,
      'appliedAt': '2026-09-20T09:00:00Z',
      'lastUpdatedAt': updated,
      'contactName': contact,
      'contactEmail': 'rita@agency.test',
      'outcomeReasonName': outcome,
      'pendingActions': pending,
    };

Map<String, dynamic> pendingJson(String kind, String ref, {String? expires = '2026-10-09T17:00:00Z'}) =>
    {'kind': kind, 'referenceId': ref, 'expiresAt': expires};

Map<String, dynamic> attentionJson(String kind, String ref, {String ticket = 'a1', String job = 'ICU RN', String? expires = '2026-10-09T17:00:00Z'}) =>
    {'kind': kind, 'referenceId': ref, 'ticketId': ticket, 'jobTitle': job, 'expiresAt': expires};

Map<String, dynamic> homeJson({List<Map<String, dynamic>>? attention, List<Map<String, dynamic>>? active, String name = 'Nora'}) => {
      'firstName': name,
      'companyName': 'Acme Staffing',
      'companyLogoUrl': null,
      'companyPrimaryColorHex': '#6252F0',
      'tenantSlug': 'acme',
      'needsAttention': attention ?? [attentionJson('ScheduleInterview', 'so1'), attentionJson('RespondToOffer', 'of1', ticket: 'a2', job: 'Travel RN')],
      'activeApplications': active ??
          [
            applicationJson(pending: [pendingJson('ScheduleInterview', 'so1')]),
            applicationJson(id: 'a2', job: 'Travel RN', stage: 'Offer', pending: [pendingJson('RespondToOffer', 'of1')]),
          ],
    };

Map<String, dynamic> detailJson({
  Map<String, dynamic>? application,
  List<Map<String, dynamic>>? timeline,
  List<Map<String, dynamic>>? upcoming,
}) =>
    {
      'application': application ?? applicationJson(pending: [pendingJson('ScheduleInterview', 'so1')]),
      'job': {
        'title': 'ICU RN',
        'facility': 'Mercy Hospital',
        'location': 'Dallas, TX',
        'specialty': 'Critical care',
        'employmentType': 'Travel',
        'shift': 'Nights, 12 h',
        'startDate': '2026-11-02T00:00:00Z',
        'durationWeeks': 13,
        'summary': 'Thirteen-week travel contract in a 28-bed ICU.',
        'description': '<p>Care for <b>critically ill</b> adults.</p><ul><li>Ventilator experience</li></ul>',
      },
      'timeline': timeline ??
          [
            {'label': 'Applied', 'kind': 'Active', 'occurredAt': '2026-09-20T09:00:00Z'},
            {'label': 'Phone screen', 'kind': 'Active', 'occurredAt': '2026-09-24T09:00:00Z'},
            {'label': 'Interviewing', 'kind': 'Active', 'occurredAt': '2026-09-30T09:00:00Z'},
          ],
      'upcomingInterviews': upcoming ??
          [
            {'scheduledStart': '2026-10-06T14:00:00Z', 'scheduledEnd': '2026-10-06T14:45:00Z', 'location': 'https://meet.example.com/abc'},
          ],
    };

Map<String, dynamic> slotOfferJson({
  String status = 'Open',
  bool expired = false,
  List<Map<String, dynamic>>? options,
}) =>
    {
      'id': 'so1',
      'ticketId': 'a1',
      'jobTitle': 'ICU RN',
      'companyName': 'Acme Staffing',
      'status': status,
      'isExpired': expired,
      'expiresAt': '2026-10-09T17:00:00Z',
      'options': options ??
          [
            slotOptionJson('s1', '2026-10-06T14:00:00Z', '2026-10-06T14:45:00Z'),
            slotOptionJson('s2', '2026-10-06T16:00:00Z', '2026-10-06T16:45:00Z'),
            slotOptionJson('s3', '2026-10-07T09:00:00Z', '2026-10-07T09:45:00Z'),
          ],
    };

Map<String, dynamic> slotOptionJson(String id, String start, String end, {bool selected = false}) =>
    {'id': id, 'start': start, 'end': end, 'wasSelected': selected};

Map<String, dynamic> offerLetterJson({String status = 'Extended', String? signedBy, String? signedAt}) => {
      'id': 'of1',
      'ticketId': 'a2',
      'jobTitle': 'Travel RN',
      'companyName': 'Acme Staffing',
      'status': status,
      'renderedSubject': 'Your offer: Travel RN at Mercy Hospital',
      'renderedBody': '<p>Dear Nora,</p><p>We are delighted to offer you the Travel RN position.</p>',
      'compensationAmount': 2250.5,
      'compensationCurrency': 'USD',
      'startDate': '2026-11-02T00:00:00Z',
      'extendedAt': '2026-10-01T09:00:00Z',
      'signedByName': signedBy,
      'signedAt': signedAt,
      'declinedAt': status == 'Declined' ? '2026-10-02T10:00:00Z' : null,
      'declineReasons': status == 'Extended'
          ? [
              {'id': 'dr1', 'name': 'Accepted another job'},
              {'id': 'dr2', 'name': 'Pay is too low'},
            ]
          : [],
    };

Map<String, dynamic> candidateProfileJson({String? phone = '+1 (214) 555-0199'}) => {
      'firstName': 'Nora',
      'lastName': 'Nightingale',
      'email': 'nora@example.com',
      'phone': phone,
      'companyName': 'Acme Staffing',
      'companyLogoUrl': null,
      'tenantSlug': 'acme',
    };

Map<String, dynamic> participantJson({String name = 'Rita Recruiter', bool self = false}) => {
      'partyId': self ? 'p-self' : 'p-rita',
      'partyType': self ? 'Candidate' : 'Staff',
      'displayName': name,
      'email': null,
      'candidateId': null,
      'isSelf': self,
      'isArchived': false,
      'lastReadTimestamp': null,
    };

Map<String, dynamic> conversationItemJson({
  String id = 'cv1',
  String? ticket = 'a1',
  String? job = 'ICU RN',
  String subject = 'About your application',
  int unread = 0,
  String? preview = 'Can you do Tuesday?',
  String at = '2026-10-01T08:00:00Z',
}) =>
    {
      'conversationId': id,
      'ticketId': ticket,
      'jobTitle': job,
      'subject': subject,
      'lastMessageTimestamp': at,
      'lastMessagePreview': preview,
      'unreadCount': unread,
      'isArchived': false,
      'participants': [participantJson(), participantJson(name: 'Nora Nightingale', self: true)],
    };

Map<String, dynamic> chatMessageJson(String id, String body, {bool mine = false, String at = '2026-10-01T08:00:00Z', String sender = 'Rita Recruiter'}) => {
      'messageId': id,
      'conversationId': 'cv1',
      'senderPartyId': mine ? 'p-self' : 'p-rita',
      'senderDisplayName': mine ? 'Nora Nightingale' : sender,
      'body': body,
      'sentTimestamp': at,
      'isMine': mine,
      'canDelete': mine,
    };

Map<String, dynamic> threadJson({String id = 'cv1', List<Map<String, dynamic>>? messages, String? ticket = 'a1'}) => {
      ...conversationItemJson(id: id, ticket: ticket),
      'messages': messages ??
          [
            chatMessageJson('m1', 'Hi Nora, thanks for applying.', at: '2026-09-30T10:00:00Z'),
            chatMessageJson('m2', 'Thank you! Happy to chat.', mine: true, at: '2026-09-30T10:20:00Z'),
            chatMessageJson('m3', 'Can you do Tuesday?', at: '2026-10-01T08:00:00Z'),
          ],
    };

Map<String, dynamic> problem(String detail, int status) => {'title': 'Problem', 'status': status, 'detail': detail};

Map<String, dynamic> bodyJson(http.Request r) => jsonDecode(r.body) as Map<String, dynamic>;

/// A candidate server whose answers the tests tweak.
class CandidateServer {
  final RequestLog log = RequestLog();

  Map<String, dynamic> home = homeJson();
  int homeStatus = 200;
  List<Map<String, dynamic>> applications = [
    applicationJson(pending: [pendingJson('ScheduleInterview', 'so1')]),
    applicationJson(id: 'a2', job: 'Travel RN', stage: 'Offer', pending: [pendingJson('RespondToOffer', 'of1')], updated: '2026-10-01T09:00:00Z'),
    applicationJson(id: 'a3', job: 'ER Nurse', stage: 'Not selected', kind: 'Rejected', updated: '2026-09-25T09:00:00Z'),
  ];
  Map<String, dynamic> detail = detailJson();
  Map<String, dynamic> slotOffer = slotOfferJson();
  int selectStatus = 200;
  String selectDetail = 'This invitation is closed.';
  Map<String, dynamic> offer = offerLetterJson();
  int offerStatus = 200;
  String offerDetail = 'This offer is no longer open.';
  Map<String, dynamic> profile = candidateProfileJson();
  int phoneStatus = 200;
  List<Map<String, dynamic>> conversations = [conversationItemJson(unread: 2)];
  Map<String, dynamic> thread = threadJson();
  int replyStatus = 200;
  int unread = 2;
  int _sent = 0;

  Future<http.Response?> call(http.Request r) async {
    log.requests.add(r);
    final p = r.url.path;
    final m = r.method;
    if (p.endsWith('candidate/home')) return homeStatus == 200 ? json(home) : json(problem('Down', homeStatus), homeStatus);
    if (p.endsWith('candidate/applications')) return json({'items': applications});
    if (RegExp(r'candidate/applications/[^/]+$').hasMatch(p)) return json(detail);
    if (RegExp(r'slot-offers/[^/]+$').hasMatch(p)) return json(slotOffer);
    if (p.endsWith('/select')) {
      if (selectStatus != 200) return json(problem(selectDetail, selectStatus), selectStatus);
      return json({'scheduledStart': '2026-10-06T14:00:00Z', 'scheduledEnd': '2026-10-06T14:45:00Z', 'location': 'https://meet.example.com/abc'});
    }
    if (RegExp(r'candidate/offers/[^/]+$').hasMatch(p)) return offerStatus == 404 ? json(problem('Not found', 404), 404) : json(offer);
    if (p.endsWith('/accept') || p.endsWith('/decline')) {
      if (offerStatus != 200) return json(problem(offerDetail, offerStatus), offerStatus);
      final accepted = p.endsWith('/accept');
      offer = offerLetterJson(
        status: accepted ? 'Accepted' : 'Declined',
        signedBy: accepted ? bodyJson(r)['signedByName'] as String : null,
        signedAt: accepted ? '2026-10-02T10:00:00Z' : null,
      );
      return json(offer);
    }
    if (p.endsWith('candidate/profile') && m == 'GET') return json(profile);
    if (p.endsWith('candidate/profile/phone')) {
      if (phoneStatus != 200) return json(problem('The phone number is not valid.', phoneStatus), phoneStatus);
      profile = {...profile, 'phone': bodyJson(r)['phone']};
      return json(profile);
    }
    if (p.endsWith('candidate/data-deletion-request')) return json({'id': 'dd1', 'status': 'Pending', 'requestedAt': '2026-10-01T10:00:00Z', 'processedAt': null});
    if (p.endsWith('candidate/sessions')) {
      return json({
        'items': [
          {'id': 'ms1', 'deviceId': 'd1', 'platform': 'Android', 'appVersion': '1.0.0', 'deviceName': 'Pixel 9', 'createdAt': '2026-09-01T09:00:00Z', 'lastUsedAt': '2026-10-01T09:00:00Z', 'expiresAt': '2026-12-01T09:00:00Z', 'isCurrent': true},
          {'id': 'ms2', 'deviceId': 'd2', 'platform': 'iOS', 'appVersion': '1.0.0', 'deviceName': 'iPhone 15', 'createdAt': '2026-09-02T09:00:00Z', 'lastUsedAt': '2026-09-29T09:00:00Z', 'expiresAt': '2026-12-01T09:00:00Z', 'isCurrent': false},
        ],
      });
    }
    if (p.endsWith('messages/unread-count')) return json({'count': unread});
    if (p.endsWith('/read') && m == 'PUT') {
      unread = 0;
      conversations = [for (final c in conversations) {...c, 'unreadCount': 0}];
      return json(thread);
    }
    if (p.endsWith('/messages') && m == 'POST' && p.contains('conversations/')) {
      if (replyStatus != 200) return json(problem('Server down', replyStatus), replyStatus);
      return json(chatMessageJson('srv-${++_sent}', bodyJson(r)['body'] as String, mine: true, at: '2026-10-01T09:30:00Z'));
    }
    if (p.endsWith('messages/conversations') && m == 'POST') {
      if (replyStatus != 200) return json(problem('Server down', replyStatus), replyStatus);
      return json(threadJson(id: 'cv9', messages: [chatMessageJson('n1', bodyJson(r)['body'] as String, mine: true)]));
    }
    if (p.endsWith('messages/conversations')) {
      final ticket = r.url.queryParameters['ticketId'];
      return json({'items': ticket == null ? conversations : conversations.where((c) => c['ticketId'] == ticket).toList()});
    }
    if (RegExp(r'messages/conversations/[^/]+$').hasMatch(p)) return json(p.endsWith('cv9') ? threadJson(id: 'cv9', messages: [chatMessageJson('n1', 'Hello there', mine: true)]) : thread);
    return null;
  }
}
