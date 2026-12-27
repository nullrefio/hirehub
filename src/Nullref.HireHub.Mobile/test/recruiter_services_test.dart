import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/api/api_client.dart';
import 'package:hirehub_mobile/core/models/auth_models.dart';
import 'package:hirehub_mobile/recruiter/models/recruiter_models.dart';
import 'package:hirehub_mobile/recruiter/services/board_controller.dart';
import 'package:hirehub_mobile/recruiter/services/candidate_card_controller.dart';
import 'package:hirehub_mobile/recruiter/services/candidates_controller.dart';
import 'package:hirehub_mobile/recruiter/services/contact_actions.dart';
import 'package:hirehub_mobile/recruiter/services/load_status.dart';
import 'package:hirehub_mobile/recruiter/services/permissions.dart';
import 'package:hirehub_mobile/recruiter/services/recently_viewed.dart';
import 'package:hirehub_mobile/recruiter/services/recruiter_api.dart';
import 'package:hirehub_mobile/recruiter/services/today_controller.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

/// A [RecruiterApi] on a fake server; [handler] answers, [log] records.
RecruiterApi apiFor(Future<http.Response> Function(http.Request r) handler, RequestLog log) {
  return RecruiterApi(ApiClient(
    baseUrl: baseUrl,
    httpClient: MockClient((r) async {
      log.requests.add(r);
      return handler(r);
    }),
  ));
}

void main() {
  group('models', () {
    test('a board card keeps the blocked reason and the stalled flag', () {
      final card = TicketCard.fromJson(ticketJson(blocked: 'Opening not approved', stalled: true, targetDays: 3));
      expect(card.isBlocked, isTrue);
      expect(card.blockedReason, 'Opening not approved');
      expect(card.isStalled, isTrue);
      expect(card.targetDays, 3);
      expect(card.stageKind, StageKind.active);
      expect(TicketCard.fromJson(ticketJson()).isBlocked, isFalse);
    });

    test('the board page parses stages, cards and reject reasons', () {
      final page = JobBoardPage.fromJson(boardJson());
      expect(page.stages.map((s) => s.name), ['Applied', 'Phone screen', 'Interview', 'Rejected']);
      expect(page.stages.last.kind, StageKind.rejected);
      expect(page.cards, hasLength(2));
      expect(page.rejectReasons.map((r) => r.id), ['r1', 'r2']);
    });

    test('the candidate card parses applications, notes, resume and contact data', () {
      final card = CandidateCard.fromJson(candidateCardJson(resume: true));
      expect(card.fullName, 'Alice Nurse');
      expect(card.hasPhone && card.hasEmail, isTrue);
      expect(card.applications.single.stageName, 'Applied');
      expect(card.resume.hasResume, isTrue);
      expect(card.resume.fileName, 'alice-resume.pdf');
      expect(card.notes.single.kind, NoteKind.note);
      expect(CandidateCard.fromJson(candidateCardJson(phone: null, email: ' ')).hasEmail, isFalse);
    });

    test('call and text notes carry their outcome', () {
      final note = RecruiterNote.fromJson(noteJson(kind: 'Call', outcome: 'NoAnswer'));
      expect(note.kind, NoteKind.call);
      expect(note.outcome, ContactOutcome.noAnswer);
      expect(ContactOutcome.noAnswer.label, 'No answer');
      expect(ContactOutcome.parse('nonsense'), isNull);
    });

    test('timeline kinds, today feed and unknown enum values do not throw', () {
      final item = TimelineItem.fromJson(timelineItemJson('Moved', kind: 'SomethingNew'));
      expect(item.kind, TimelineKind.note, reason: 'an unknown kind falls back instead of failing the screen');
      final today = RecruiterToday.fromJson(todayJson(newApplicants: [ticketJson()]));
      expect(today.newApplicants.single.candidateName, 'Alice Nurse');
      expect(today.isEmpty, isFalse);
      expect(RecruiterToday.fromJson(todayJson()).isEmpty, isTrue);
    });

    test('a job lists its place and stage counts', () {
      final job = RecruiterJob.fromJson(jobJson());
      expect(job.place, 'Mercy Hospital, Dallas');
      expect(job.stages.first.count, 2);
      expect(job.myRoles, ['Recruiter']);
    });

    test('moving a card in memory resets its stage clock', () {
      final moved = TicketCard.fromJson(ticketJson(blocked: 'x')).inStage('s2', 'Phone screen', StageKind.active);
      expect(moved.stageId, 's2');
      expect(moved.daysInStage, 0);
      expect(moved.isBlocked, isFalse);
    });
  });

  group('permissions and recently viewed', () {
    StaffProfile profile(List<String> perms) => StaffProfile.fromJson(profileJson(permissions: perms));

    test('hiring-manager mode means neither ViewKanbanBoard nor MoveTicketStage', () {
      expect(isHiringManagerMode(profile(['ViewCandidates'])), isTrue);
      expect(isHiringManagerMode(profile(['ViewKanbanBoard'])), isFalse);
      expect(isHiringManagerMode(profile(['MoveTicketStage'])), isFalse);
      expect(isHiringManagerMode(null), isFalse, reason: 'unknown until the profile loads');
      expect(canMoveStages(profile(['ViewKanbanBoard'])), isFalse);
      expect(canMoveStages(profile(['MoveTicketStage'])), isTrue);
    });

    test('recently viewed is newest first, de-duplicated, capped and clearable', () {
      final recent = RecentlyViewedCandidates(capacity: 3);
      for (final n in ['a', 'b', 'c', 'd']) {
        recent.add(RecentCandidate(id: n, name: n));
      }
      expect(recent.items.map((c) => c.id), ['d', 'c', 'b']);
      recent.add(const RecentCandidate(id: 'b', name: 'b'));
      expect(recent.items.map((c) => c.id), ['b', 'd', 'c']);
      recent.clear();
      expect(recent.items, isEmpty);
    });
  });

  group('RecruiterApi', () {
    test('sends the documented paths, queries and bodies', () async {
      final log = RequestLog();
      final api = apiFor((r) async {
        final p = r.url.path;
        if (p.endsWith('/today')) return json(todayJson());
        if (p.endsWith('/board')) return json(boardJson());
        if (p.endsWith('/move') || p.endsWith('/reject')) return json(ticketJson(stageId: 's2'));
        if (p.endsWith('/transitions')) return json({'items': []});
        if (p.endsWith('/candidates')) return json({'items': [], 'page': 2, 'pageSize': 25, 'hasMore': false});
        if (p.endsWith('/timeline')) return json(timelinePage([]));
        if (p.endsWith('/notes') || p.endsWith('/contact-log')) return json(noteJson());
        return json({});
      }, log);

      await api.today(timeZone: 'Europe/Rome');
      await api.board('job1', stageId: 's2', page: 3);
      await api.move('t1', stageId: 's2', note: 'ok');
      await api.reject('t1', outcomeReasonId: 'r1');
      await api.transitions('t1');
      await api.candidates(q: 'ali', page: 2);
      await api.candidates(q: '');
      await api.timeline('c1', page: 2);
      await api.addNote('c1', 'hello');
      await api.logContact('c1', kind: NoteKind.call, outcome: ContactOutcome.voicemail, note: 'left vm');

      final r = log.requests;
      expect(r[0].url.queryParameters, {'timeZone': 'Europe/Rome'});
      expect(r[1].url.path, endsWith('recruiter/jobs/job1/board'));
      expect(r[1].url.queryParameters, {'stageId': 's2', 'page': '3'});
      expect(r[2].url.path, endsWith('recruiter/tickets/t1/move'));
      expect(bodyOf(r[2]), {'stageId': 's2', 'note': 'ok'});
      expect(bodyOf(r[3]), {'outcomeReasonId': 'r1'}, reason: 'a missing note is not sent');
      expect(r[4].method, 'GET');
      expect(r[5].url.queryParameters, {'q': 'ali', 'page': '2'});
      expect(r[6].url.queryParameters, {'page': '1'}, reason: 'an empty search sends no q');
      expect(r[7].url.path, endsWith('recruiter/candidates/c1/timeline'));
      expect(bodyOf(r[8]), {'body': 'hello'});
      expect(bodyOf(r[9]), {'kind': 'Call', 'outcome': 'Voicemail', 'note': 'left vm'});
    });

    test('a refused move surfaces the server reason', () async {
      final api = apiFor((r) async => json({'title': 'Conflict', 'detail': 'The opening is full.'}, 409), RequestLog());
      await expectLater(api.move('t1', stageId: 's2'), throwsA(predicate<Object>((e) => errorText(e) == 'The opening is full.')));
    });

    test('the resume comes back as raw bytes', () async {
      final api = apiFor((r) async => http.Response.bytes([37, 80, 68, 70], 200, headers: {'content-type': 'application/pdf'}), RequestLog());
      expect(await api.resumeBytes('c1'), [37, 80, 68, 70]);
    });
  });

  group('BoardController', () {
    late RequestLog log;
    late int moveStatus;

    RecruiterApi api() => apiFor((r) async {
          final p = r.url.path;
          if (p.endsWith('/board')) {
            final stage = r.url.queryParameters['stageId'];
            return json(stage == 's2' ? boardJson(selected: 's2', cards: [ticketJson(id: 't3', candidateId: 'c3', name: 'Cara', stageId: 's2', stageName: 'Phone screen')]) : boardJson());
          }
          if (p.endsWith('/move') || p.endsWith('/reject')) {
            return moveStatus == 200 ? json(ticketJson(stageId: 's2')) : json({'detail': 'Refused: rule'}, moveStatus);
          }
          return json({});
        }, log);

    setUp(() {
      log = RequestLog();
      moveStatus = 200;
    });

    test('loads stages and the first stage, and loads other stages on demand once', () async {
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      expect(c.status, LoadStatus.ready);
      expect(c.selectedStageId, 's1');
      expect(c.cards.map((x) => x.candidateName), ['Alice Nurse', 'Bob Medic']);
      await c.select('s2');
      expect(c.cards.single.candidateName, 'Cara');
      await c.select('s1');
      await c.select('s2');
      expect(log.where('GET', '/board'), hasLength(2), reason: 'a stage that was loaded is kept in memory');
    });

    test('the next stage skips rejections and ends at the last stage', () async {
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      expect(c.nextStageOf('s1')!.stageId, 's2');
      expect(c.nextStageOf('s3'), isNull, reason: 'the Rejected stage is not "next"');
    });

    test('an optimistic move removes the card and moves the counts at once', () async {
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      final card = c.cards.first;
      final future = c.advance(card);
      expect(c.cards.map((x) => x.ticketId), ['t2'], reason: 'gone before the server answers');
      expect(c.stageById('s1')!.count, 1);
      expect(c.stageById('s2')!.count, 2);
      expect(await future, isNull);
      expect(bodyOf(log.where('POST', '/move').single), {'stageId': 's2'});
    });

    test('a refused move puts the card back where it was and restores the counts', () async {
      moveStatus = 409;
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      final error = await c.advance(c.cards.first);
      expect(error, 'Refused: rule');
      expect(c.cards.map((x) => x.ticketId), ['t1', 't2']);
      expect(c.stageById('s1')!.count, 2);
      expect(c.stageById('s2')!.count, 1);
    });

    test('a blocked ticket never reaches the server and says why', () async {
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      final blocked = TicketCard.fromJson(ticketJson(blocked: 'Opening not approved'));
      expect(await c.advance(blocked), 'Opening not approved');
      expect(log.where('POST', '/move'), isEmpty);
    });

    test('reject posts the outcome reason and counts the Rejected stage', () async {
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      final future = c.reject(c.cards.first, c.rejectReasons.first, note: 'no licence');
      expect(c.stageById('s9')!.count, 1);
      expect(await future, isNull);
      expect(bodyOf(log.where('POST', '/reject').single), {'outcomeReasonId': 'r1', 'note': 'no licence'});
    });

    test('the last stage cannot be advanced', () async {
      final c = BoardController(api: api(), jobId: 'job1');
      await c.load();
      final last = TicketCard.fromJson(ticketJson(stageId: 's3', stageName: 'Interview'));
      expect(await c.advance(last), contains('last stage'));
    });
  });

  group('CandidatesController', () {
    test('typing is debounced into one search and a stale answer is dropped', () async {
      final log = RequestLog();
      final api = apiFor((r) async {
        final q = r.url.queryParameters['q'];
        return json({
          'items': [
            {'id': q ?? 'all', 'fullName': 'Match for ${q ?? 'all'}', 'tags': [], 'applications': []},
          ],
          'page': 1,
          'pageSize': 25,
          'hasMore': false,
        });
      }, log);
      final c = CandidatesController(api: api, debounce: const Duration(milliseconds: 30));
      await c.load();
      c
        ..onQueryChanged('a')
        ..onQueryChanged('al')
        ..onQueryChanged('ali');
      await Future<void>.delayed(const Duration(milliseconds: 120));
      final searches = log.requests.where((r) => r.url.queryParameters.containsKey('q')).toList();
      expect(searches, hasLength(1));
      expect(searches.single.url.queryParameters['q'], 'ali');
      expect(c.items.single.fullName, 'Match for ali');
      c.dispose();
    });

    test('pages of 25 are appended without duplicates', () async {
      final api = apiFor((r) async {
        final page = int.parse(r.url.queryParameters['page'] ?? '1');
        return json({
          'items': [
            for (var i = 0; i < 2; i++) {'id': 'p$page-$i', 'fullName': 'C $page-$i', 'tags': [], 'applications': []},
            if (page == 2) {'id': 'p1-0', 'fullName': 'dup', 'tags': [], 'applications': []},
          ],
          'page': page,
          'pageSize': 25,
          'hasMore': page == 1,
        });
      }, RequestLog());
      final c = CandidatesController(api: api);
      await c.load();
      expect(c.hasMore, isTrue);
      await c.loadMore();
      expect(c.items.map((x) => x.id), ['p1-0', 'p1-1', 'p2-0', 'p2-1']);
      expect(c.hasMore, isFalse);
      c.dispose();
    });
  });

  group('CandidateCardController', () {
    test('a note shows at once, is replaced by the saved one and the timeline pages', () async {
      final log = RequestLog();
      final api = apiFor((r) async {
        final p = r.url.path;
        if (p.endsWith('/notes')) return json(noteJson(id: 'saved', body: 'hello'));
        if (p.endsWith('/timeline')) {
          final page = int.parse(r.url.queryParameters['page'] ?? '1');
          return json(timelinePage([timelineItemJson('Item $page')], page: page, hasMore: page == 1));
        }
        return json(candidateCardJson());
      }, log);
      final c = CandidateCardController(api: api, candidateId: 'c1');
      await c.load();
      expect(c.timeline.single.title, 'Item 1');
      await c.loadMoreTimeline();
      expect(c.timeline.map((t) => t.title), ['Item 1', 'Item 2']);
      expect(c.timelineHasMore, isFalse);

      final future = c.addNote('hello');
      expect(c.card!.notes.first.body, 'hello');
      expect(c.card!.notes.first.id, startsWith('pending-'));
      expect(c.card!.notesTotal, 2);
      expect(await future, isNull);
      expect(c.card!.notes.first.id, 'saved');
    });

    test('a failed note is taken back and the reason returned for the Retry snackbar', () async {
      final api = apiFor((r) async {
        if (r.url.path.endsWith('/notes')) return json({'detail': 'Nope'}, 500);
        if (r.url.path.endsWith('/timeline')) return json(timelinePage([]));
        return json(candidateCardJson());
      }, RequestLog());
      final c = CandidateCardController(api: api, candidateId: 'c1');
      await c.load();
      final error = await c.addNote('lost');
      expect(error, 'Nope');
      expect(c.card!.notes.map((n) => n.body), ['Called back']);
      expect(c.card!.notesTotal, 1);
      expect(c.timeline, isEmpty);
    });

    test('a logged call lands in notes and timeline with its outcome', () async {
      final log = RequestLog();
      final api = apiFor((r) async {
        if (r.url.path.endsWith('/contact-log')) return json(noteJson(id: 'log1', kind: 'Call', body: '', outcome: 'Connected'));
        if (r.url.path.endsWith('/timeline')) return json(timelinePage([]));
        return json(candidateCardJson());
      }, log);
      final c = CandidateCardController(api: api, candidateId: 'c1');
      await c.load();
      final future = c.logContact(kind: NoteKind.call, outcome: ContactOutcome.connected);
      expect(c.timeline.first.kind, TimelineKind.call);
      expect(c.timeline.first.outcome, ContactOutcome.connected);
      await future;
      expect(c.card!.notes.first.kind, NoteKind.call);
      expect(bodyOf(log.where('POST', '/contact-log').single), {'kind': 'Call', 'outcome': 'Connected'});
    });
  });

  group('TodayController', () {
    test('keeps the last feed when a refresh fails', () async {
      var fail = false;
      final api = apiFor((r) async => fail ? json({}, 500) : json(todayJson(newApplicants: [ticketJson()])), RequestLog());
      final c = TodayController(api: api, timeZone: () async => 'Europe/Rome');
      await c.load();
      expect(c.status, LoadStatus.ready);
      fail = true;
      await c.load();
      expect(c.status, LoadStatus.ready, reason: 'pull-to-refresh never blanks the screen');
      expect(c.today!.newApplicants, hasLength(1));
      expect(c.refreshError, isNotNull);
    });

    test('a failed first load is an error state with a retry', () async {
      final api = apiFor((r) async => json({}, 500), RequestLog());
      final c = TodayController(api: api, timeZone: () async => null);
      await c.load();
      expect(c.status, LoadStatus.error);
    });
  });

  group('contact actions', () {
    test('phone numbers are reduced to what a dialer needs', () {
      expect(ContactLauncher.dialable('+1 (214) 555-0199'), '+12145550199');
      final seen = <Uri>[];
      final launcher = ContactLauncher(opener: (u) async {
        seen.add(u);
        return true;
      });
      launcher.call('(214) 555-0199');
      launcher.text('+1 214 555 0199');
      launcher.email(' a@b.co ');
      expect(seen.map((u) => u.toString()), ['tel:2145550199', 'sms:+12145550199', 'mailto:a@b.co']);
    });

    test('a launcher that throws reports false instead of crashing', () async {
      final launcher = ContactLauncher(opener: (u) async => throw StateError('no app'));
      expect(await launcher.call('1'), isFalse);
    });

    test('the resume is a temporary file that is gone again after viewing, even on failure', () async {
      final api = apiFor((r) async => http.Response.bytes(utf8.encode('%PDF-fake'), 200), RequestLog());
      final root = await Directory.systemTemp.createTemp('resume-test-');
      addTearDown(() => root.delete(recursive: true));
      String? seenPath;
      final viewer = ResumeViewer(
        api: api,
        tempRoot: root,
        opener: (path, mime) async {
          seenPath = path;
          expect(File(path).existsSync(), isTrue, reason: 'readable while it is open');
          expect(File(path).readAsStringSync(), '%PDF-fake');
          expect(mime, 'application/pdf');
        },
      );
      const info = ResumeInfo(hasResume: true, fileName: '../evil name?.pdf', contentType: 'application/pdf');
      await viewer.view('c1', info);
      expect(File(seenPath!).existsSync(), isFalse);
      expect(File(seenPath!).parent.existsSync(), isFalse);
      expect(seenPath, startsWith(root.path), reason: 'the file name cannot escape the temp folder');
      expect(seenPath, isNot(contains('..')));
      expect(root.listSync(), isEmpty);

      final failing = ResumeViewer(api: api, tempRoot: root, opener: (path, mime) async => throw StateError('no viewer'));
      await expectLater(failing.view('c1', info), throwsStateError);
      expect(root.listSync(), isEmpty, reason: 'deleted on failure too');
    });
  });
}
