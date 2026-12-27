import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/app.dart';
import 'package:hirehub_mobile/core/badge/badge_scanner.dart';
import 'package:hirehub_mobile/core/documents/document_capture.dart';
import 'package:hirehub_mobile/core/documents/document_files.dart';
import 'package:hirehub_mobile/core/speech/speech_engine.dart';
import 'package:hirehub_mobile/core/storage/key_value_store.dart';
import 'package:hirehub_mobile/recruiter/services/contact_actions.dart';
import 'package:http/http.dart' as http;

import 'credential_fakes.dart' show inlineRunner;
import 'fakes.dart';

/// A signed-in recruiter (no biometric lock) on a phone-sized surface, with the server of [handler]
/// (anything it does not answer falls back to [fakeServer]).
Future<Harness> pumpRecruiterApp(
  WidgetTester tester, {
  required Future<http.Response?> Function(http.Request request) handler,
  List<String>? permissions,
  ContactLauncher? launcher,
  FileOpener? resumeOpener,
  Map<String, String>? stored,
  double textScale = 1,
  double physicalHeight = 2532,
  DocumentCapture? documentCapture,
  SpeechEngine? speechEngine,
  BadgeScanner? badgeScanner,
}) async {
  tester.view.physicalSize = Size(1170, physicalHeight);
  tester.view.devicePixelRatio = 3;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearAllTestValues);
  final h = Harness(
    handler: (request) async {
      if (request.url.path.endsWith('recruiter/me') && permissions != null) return json(profileJson(permissions: permissions));
      return await handler(request) ?? await fakeServer(request);
    },
    store: MemoryKeyValueStore(stored ?? {'staff_refresh': 'acme.s', 'biometric_enabled': '0'}),
    biometrics: FakeBiometrics(available: false),
    contactLauncher: launcher,
    resumeOpener: resumeOpener,
    documentCapture: documentCapture,
    documentPreparer: DocumentPreparer(runner: inlineRunner),
    speechEngine: speechEngine,
    badgeScanner: badgeScanner,
  );
  await tester.pumpWidget(HireHubApp(dependencies: h.dependencies()));
  await tester.pumpAndSettle();
  return h;
}

/// Moves the app to the background and back, the way a phone call does.
Future<void> leaveAndReturn(WidgetTester tester) async {
  final binding = tester.binding;
  for (final s in [AppLifecycleState.inactive, AppLifecycleState.hidden, AppLifecycleState.paused]) {
    binding.handleAppLifecycleStateChanged(s);
  }
  await tester.pump();
  for (final s in [AppLifecycleState.hidden, AppLifecycleState.inactive, AppLifecycleState.resumed]) {
    binding.handleAppLifecycleStateChanged(s);
  }
  await tester.pumpAndSettle();
}

Map<String, dynamic> ticketJson({
  String id = 't1',
  String candidateId = 'c1',
  String name = 'Alice Nurse',
  String jobId = 'job1',
  String jobTitle = 'ICU RN',
  String stageId = 's1',
  String stageName = 'Applied',
  String kind = 'Active',
  int days = 2,
  int? targetDays,
  bool stalled = false,
  String? blocked,
  String? source = 'Indeed',
}) =>
    {
      'ticketId': id,
      'candidateId': candidateId,
      'candidateName': name,
      'jobId': jobId,
      'jobTitle': jobTitle,
      'stageId': stageId,
      'stageName': stageName,
      'stageKind': kind,
      'stageEnteredAt': '2026-09-29T09:00:00Z',
      'daysInStage': days,
      'targetDays': targetDays,
      'isStalled': stalled,
      'blockedReason': blocked,
      'source': source,
      'appliedAt': '2026-09-28T09:00:00Z',
    };

Map<String, dynamic> stageJson(String id, String name, int ordinal, int count, {String kind = 'Active'}) =>
    {'stageId': id, 'name': name, 'ordinal': ordinal, 'kind': kind, 'targetDays': null, 'count': count};

List<Map<String, dynamic>> boardStages({int applied = 2}) => [
      stageJson('s1', 'Applied', 1, applied),
      stageJson('s2', 'Phone screen', 2, 1),
      stageJson('s3', 'Interview', 3, 0),
      stageJson('s9', 'Rejected', 9, 0, kind: 'Rejected'),
    ];

Map<String, dynamic> boardJson({
  String selected = 's1',
  List<Map<String, dynamic>>? cards,
  List<Map<String, dynamic>>? stages,
  bool hasMore = false,
}) =>
    {
      'jobId': 'job1',
      'jobTitle': 'ICU RN',
      'selectedStageId': selected,
      'stages': stages ?? boardStages(),
      'cards': cards ?? [ticketJson(), ticketJson(id: 't2', candidateId: 'c2', name: 'Bob Medic', days: 5)],
      'page': 1,
      'pageSize': 25,
      'hasMore': hasMore,
      'rejectReasons': [
        {'id': 'r1', 'name': 'Not qualified'},
        {'id': 'r2', 'name': 'Withdrew'},
      ],
    };

Map<String, dynamic> jobJson({String id = 'job1'}) => {
      'jobId': id,
      'title': 'ICU RN',
      'location': 'Dallas',
      'facility': 'Mercy Hospital',
      'specialty': 'Critical care',
      'isConfidential': false,
      'isOwner': true,
      'myRoles': ['Recruiter'],
      'activeCount': 3,
      'stages': boardStages(),
    };

Map<String, dynamic> noteJson({String id = 'n1', String kind = 'Note', String body = 'Called back', String? outcome}) => {
      'id': id,
      'kind': kind,
      'body': body,
      'outcome': outcome,
      'durationSeconds': null,
      'authorUserId': 'u1',
      'authorName': 'Rita Recruiter',
      'createdAt': '2026-09-30T10:00:00Z',
    };

Map<String, dynamic> candidateCardJson({bool resume = false, List<Map<String, dynamic>>? notes, String? phone = '+1 (214) 555-0199', String? email = 'alice@example.com'}) => {
      'id': 'c1',
      'firstName': 'Alice',
      'lastName': 'Nurse',
      'fullName': 'Alice Nurse',
      'email': email,
      'phone': phone,
      'source': 'Indeed',
      'tags': ['ICU', 'Night shift'],
      'specialty': 'Critical care RN',
      'createdAt': '2026-09-20T09:00:00Z',
      'applications': [ticketJson()],
      'resume': resume ? {'hasResume': true, 'fileName': 'alice-resume.pdf', 'contentType': 'application/pdf'} : {'hasResume': false},
      'notes': notes ?? [noteJson()],
      'notesTotal': (notes ?? [noteJson()]).length,
      'lastContactAt': '2026-09-30T10:00:00Z',
      'rejectReasons': [],
    };

Map<String, dynamic> timelineItemJson(String title, {String kind = 'StageChanged', String? detail, String at = '2026-09-30T09:00:00Z'}) =>
    {'kind': kind, 'occurredAt': at, 'title': title, 'detail': detail, 'jobId': 'job1', 'jobTitle': 'ICU RN', 'actorName': 'Rita Recruiter'};

Map<String, dynamic> timelinePage(List<Map<String, dynamic>> items, {int page = 1, bool hasMore = false}) =>
    {'items': items, 'page': page, 'pageSize': 25, 'hasMore': hasMore};

http.Response jsonOk(Object body) => json(body);

Map<String, dynamic> bodyOf(http.Request r) => jsonDecode(r.body) as Map<String, dynamic>;

// --- M9: approvals, interviews, scorecards, messages ---

Map<String, dynamic> offerJson({String id = 'o1', String name = 'Omar Offer', String job = 'ICU RN', double? amount = 85000, String? location = 'Dallas'}) => {
      'offerId': id,
      'ticketId': 't-$id',
      'candidateId': 'c-$id',
      'candidateName': name,
      'jobId': 'job1',
      'jobTitle': job,
      'jobLocation': location,
      'compensationAmount': amount,
      'compensationCurrency': 'USD',
      'startDate': '2026-11-01T00:00:00Z',
      'submittedAt': DateTime.now().subtract(const Duration(hours: 3)).toUtc().toIso8601String(),
    };

Map<String, dynamic> openingJson({String id = 'op1', String code = 'ICU-2026-004', String job = 'Travel RN'}) => {
      'openingId': id,
      'openingCode': code,
      'jobId': 'job2',
      'jobTitle': job,
      'jobLocation': 'Austin',
      'requestedAt': DateTime.now().subtract(const Duration(days: 1)).toUtc().toIso8601String(),
    };

Map<String, dynamic> kickoffJson({String jobId = 'job3', List<String> roles = const ['Recruiter']}) => {
      'jobId': jobId,
      'jobTitle': 'ER Nurse',
      'jobLocation': 'Houston',
      'rolesToSign': roles,
      'objectives': 'Fill four night-shift seats by December.',
      'qualifications': 'Active RN licence, two years of ER experience.',
      'signedCount': 1,
    };

Map<String, dynamic> approvalsJson({List<Map<String, dynamic>>? offers, List<Map<String, dynamic>>? openings, List<Map<String, dynamic>>? kickoffs}) {
  final o = offers ?? [offerJson()];
  final p = openings ?? [openingJson()];
  final k = kickoffs ?? [kickoffJson()];
  return {'offers': o, 'openings': p, 'kickoffs': k, 'total': o.length + p.length + k.length};
}

Map<String, dynamic> interviewJson({
  String panelId = 'p1',
  String name = 'Priya Nair',
  String? joinUrl = 'https://meet.example.com/abc',
  String state = 'NotStarted',
  bool due = false,
  DateTime? start,
}) {
  final s = (start ?? DateTime.now().add(const Duration(hours: 2))).toUtc();
  return {
    'interviewPanelId': panelId,
    'ticketId': 't-$panelId',
    'candidateId': 'c-$panelId',
    'candidateName': name,
    'jobId': 'job1',
    'jobTitle': 'ER Nurse',
    'stageName': 'Interview',
    'scheduledStart': s.toIso8601String(),
    'scheduledEnd': s.add(const Duration(minutes: 45)).toIso8601String(),
    'location': joinUrl == null ? 'Room 4' : 'Video call',
    'joinUrl': joinUrl,
    'otherInterviewers': ['Dana Lee'],
    'scorecardState': state,
    'scorecardDue': due,
  };
}

Map<String, dynamic> interviewsJson({List<Map<String, dynamic>>? items, List<Map<String, dynamic>>? due}) => {
      'from': '2026-10-01T00:00:00Z',
      'to': '2026-10-08T00:00:00Z',
      'items': items ?? [interviewJson(), interviewJson(panelId: 'p2', name: 'Sam Phone', joinUrl: null)],
      'scorecardsDue': due ?? [],
    };

Map<String, dynamic> scorecardFormJson({Map<String, dynamic>? submission, String panelId = 'p1'}) => {
      'interviewPanelId': panelId,
      'interviewKitId': 'kit1',
      'kitName': 'ER nurse interview',
      'ticketId': 't-$panelId',
      'candidateId': 'c-$panelId',
      'candidateName': 'Daniel Reyes',
      'jobTitle': 'Travel RN, Telemetry',
      'scheduledStart': '2026-09-30T14:00:00Z',
      'scheduledEnd': '2026-09-30T14:45:00Z',
      'categories': [
        {
          'id': 'cat1',
          'name': 'Clinical skills',
          'attributes': [
            {'id': 'a1', 'name': 'Patient assessment', 'isFocus': true},
            {'id': 'a2', 'name': 'Communication', 'isFocus': false},
          ],
        },
      ],
      'questions': [
        {'id': 'q1', 'text': 'Tell us about a time you handled a code.'},
      ],
      'submission': submission,
    };

Map<String, dynamic> submissionJson({String status = 'Draft', String? overall, Map<String, String> ratings = const {}, Map<String, String> answers = const {}, String? notes}) => {
      'id': 'sub1',
      'interviewKitId': 'kit1',
      'interviewerUserId': 'u1',
      'status': status,
      'overallRecommendation': overall,
      'generalNotes': notes,
      'submittedAt': status == 'Submitted' ? '2026-10-01T09:00:00Z' : null,
      'ratings': [for (final e in ratings.entries) {'scorecardAttributeId': e.key, 'rating': e.value}],
      'answers': [for (final e in answers.entries) {'customQuestionId': e.key, 'answerText': e.value}],
    };

List<Map<String, dynamic>> participantList() => [
      {'partyId': 'pa1', 'partyType': 'Staff', 'displayName': 'Rita Recruiter', 'isSelf': true, 'isArchived': false},
      {'partyId': 'pa2', 'partyType': 'Candidate', 'displayName': 'Alice Nurse', 'candidateId': 'c1', 'isSelf': false, 'isArchived': false},
    ];

Map<String, dynamic> conversationListItemJson({String id = 'cv1', int unread = 2, String subject = 'Shift question', String preview = 'Can I swap to nights?', String at = '2026-10-01T08:00:00Z'}) => {
      'conversationId': id,
      'ticketId': 't1',
      'jobTitle': 'ICU RN',
      'subject': subject,
      'lastMessageTimestamp': at,
      'lastMessagePreview': preview,
      'unreadCount': unread,
      'isArchived': false,
      'participants': participantList(),
    };

Map<String, dynamic> messageJson(String id, String body, {bool mine = false, String at = '2026-10-01T08:00:00Z'}) => {
      'messageId': id,
      'conversationId': 'cv1',
      'senderPartyId': mine ? 'pa1' : 'pa2',
      'senderDisplayName': mine ? 'Rita Recruiter' : 'Alice Nurse',
      'body': body,
      'sentTimestamp': at,
      'isMine': mine,
      'canDelete': mine,
    };

Map<String, dynamic> threadJson({String id = 'cv1', List<Map<String, dynamic>>? messages}) => {
      'conversationId': id,
      'ticketId': 't1',
      'jobTitle': 'ICU RN',
      'subject': 'Shift question',
      'lastMessageTimestamp': '2026-10-01T08:00:00Z',
      'lastMessagePreview': 'Can I swap to nights?',
      'isArchived': false,
      'participants': participantList(),
      'messages': messages ??
          [
            messageJson('m1', 'Hi Alice, thanks for applying.', mine: true, at: '2026-09-30T10:00:00Z'),
            messageJson('m2', 'Can I swap to nights?'),
          ],
    };
