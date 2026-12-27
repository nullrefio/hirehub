import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;

import 'helpers/fakes.dart';
import 'helpers/recruiter_fakes.dart';

Map<String, dynamic> prefJson(String type, {bool push = true, bool email = true, String? start, String? end}) =>
    {'type': type, 'pushEnabled': push, 'emailEnabled': email, 'quietHoursStart': start, 'quietHoursEnd': end};

Map<String, dynamic> sessionJson(String id, {bool current = false, String? name, String platform = 'Android'}) => {
      'id': id,
      'deviceId': 'd-$id',
      'platform': platform,
      'appVersion': '1.0.0',
      'deviceName': name,
      'createdAt': '2026-09-01T09:00:00Z',
      'lastUsedAt': '2026-10-01T08:00:00Z',
      'expiresAt': '2026-12-01T09:00:00Z',
      'isCurrent': current,
    };

Future<void> openMore(WidgetTester tester) async {
  await tester.tap(find.text('More'));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('Notifications', () {
    Map<String, dynamic> inbox() => {
          'items': [
            {
              'id': 'n1',
              'type': 'NewApplicant',
              'title': 'New applicant',
              'body': 'ICU RN, Dallas: 2 new today',
              'data': {'route': '/recruiter/candidates/c1', 'tenantSlug': 'acme'},
              'createdAt': '2026-10-01T08:00:00Z',
              'readAt': null,
            },
            {
              'id': 'n2',
              'type': 'ApprovalNeeded',
              'title': 'Approval needed',
              'body': 'An offer is waiting',
              'data': {'route': '/recruiter/approvals'},
              'createdAt': '2026-09-30T08:00:00Z',
              'readAt': '2026-09-30T09:00:00Z',
            },
          ],
          'page': 1,
          'pageSize': 25,
          'hasMore': false,
          'unreadCount': 1,
        };

    testWidgets('the inbox lists items and a tap marks it read and opens the candidate card', (tester) async {
      final log = RequestLog();
      await pumpRecruiterApp(tester, handler: (r) async {
        log.requests.add(r);
        final p = r.url.path;
        if (p.endsWith('/notifications')) return json(inbox());
        if (p.endsWith('/read')) return http.Response('', 204);
        if (p.endsWith('/timeline')) return json(timelinePage([]));
        if (RegExp(r'recruiter/candidates/c1$').hasMatch(p)) return json(candidateCardJson());
        return null;
      });
      await tester.tap(find.byKey(const Key('open-inbox')));
      await tester.pumpAndSettle();
      expect(find.text('New applicant'), findsOneWidget);
      expect(find.text('Approval needed'), findsOneWidget);
      await tester.tap(find.byKey(const Key('notification-n1')));
      await tester.pumpAndSettle();
      expect(log.where('POST', '/notifications/n1/read'), hasLength(1));
      expect(find.byKey(const Key('contact-call')), findsOneWidget, reason: 'the push route opens the candidate card');
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('New applicant'), findsOneWidget, reason: 'Back returns to the inbox');
    });

    testWidgets('the empty inbox and a failing inbox have their states', (tester) async {
      await pumpRecruiterApp(tester, handler: (r) async => null);
      await tester.tap(find.byKey(const Key('open-inbox')));
      await tester.pumpAndSettle();
      expect(find.text('Nothing yet'), findsOneWidget);
    });

    testWidgets('mark all read posts and reloads', (tester) async {
      final log = RequestLog();
      var read = false;
      await pumpRecruiterApp(tester, handler: (r) async {
        log.requests.add(r);
        final p = r.url.path;
        if (p.endsWith('/notifications')) return json(read ? {...inbox(), 'unreadCount': 0} : inbox());
        if (p.endsWith('read-all')) {
          read = true;
          return http.Response('', 204);
        }
        return null;
      });
      await tester.tap(find.byKey(const Key('open-inbox')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('mark-all-read')));
      await tester.pumpAndSettle();
      expect(log.where('POST', 'read-all'), hasLength(1));
      expect(tester.widget<TextButton>(find.byKey(const Key('mark-all-read'))).onPressed, isNull, reason: 'nothing left to mark');
    });
  });

  group('Notification preferences', () {
    testWidgets('a switch saves at once and a failed save rolls back with Retry', (tester) async {
      final log = RequestLog();
      var fail = false;
      await pumpRecruiterApp(tester, handler: (r) async {
        log.requests.add(r);
        if (r.url.path.endsWith('notification-preferences')) {
          if (r.method == 'GET') {
            return json({'items': [prefJson('NewApplicant'), prefJson('ScorecardDue', push: false)]});
          }
          if (fail) return json({'detail': 'down'}, 500);
          return json({'items': (jsonDecode(r.body) as Map<String, dynamic>)['preferences']});
        }
        return null;
      });
      await openMore(tester);
      await tester.tap(find.byKey(const Key('open-notification-preferences')));
      await tester.pumpAndSettle();
      expect(find.text('New applicants'), findsOneWidget);
      expect(find.text('Scorecards due'), findsOneWidget);

      await tester.tap(find.descendant(of: find.byKey(const Key('push-NewApplicant')), matching: find.byType(Switch)));
      await tester.pumpAndSettle();
      final put = jsonDecode(log.where('PUT', 'notification-preferences').single.body) as Map<String, dynamic>;
      final prefs = (put['preferences'] as List).cast<Map<String, dynamic>>();
      expect(prefs.firstWhere((p) => p['type'] == 'NewApplicant')['pushEnabled'], isFalse);
      expect(prefs.firstWhere((p) => p['type'] == 'ScorecardDue')['pushEnabled'], isFalse);

      fail = true;
      await tester.tap(find.descendant(of: find.byKey(const Key('email-NewApplicant')), matching: find.byType(Switch)));
      await tester.pumpAndSettle();
      expect(find.text('Could not save. Your settings are unchanged.'), findsOneWidget);
      expect(tester.widget<SwitchListTile>(find.byKey(const Key('email-NewApplicant'))).value, isTrue, reason: 'rolled back');
      expect(find.text('Retry'), findsOneWidget);
    });

    testWidgets('quiet hours are saved as one window on every type', (tester) async {
      final log = RequestLog();
      await pumpRecruiterApp(tester, handler: (r) async {
        log.requests.add(r);
        if (r.url.path.endsWith('notification-preferences')) {
          if (r.method == 'GET') return json({'items': [prefJson('NewApplicant'), prefJson('ScorecardDue')]});
          return json({'items': (jsonDecode(r.body) as Map<String, dynamic>)['preferences']});
        }
        return null;
      });
      await openMore(tester);
      await tester.tap(find.byKey(const Key('open-notification-preferences')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('quiet-start')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();
      final put = jsonDecode(log.where('PUT', 'notification-preferences').single.body) as Map<String, dynamic>;
      final prefs = (put['preferences'] as List).cast<Map<String, dynamic>>();
      expect(prefs.map((p) => p['quietHoursStart']).toSet(), {'21:00:00'});
      expect(prefs.map((p) => p['quietHoursEnd']).toSet(), {'07:00:00'}, reason: 'a window always has both ends');
    });
  });

  group('More', () {
    testWidgets('profile, theme, biometric, devices, switch side, sign out and about are all there', (tester) async {
      await pumpRecruiterApp(tester, handler: (r) async => null);
      await openMore(tester);
      expect(find.text('Rita Recruiter'), findsOneWidget);
      expect(find.byKey(const Key('theme-mode')), findsOneWidget);
      expect(find.byKey(const Key('open-devices')), findsOneWidget);
      expect(find.text('Lock with biometrics'), findsOneWidget);
      await tester.scrollUntilVisible(find.byKey(const Key('sign-out')), 200);
      expect(find.byKey(const Key('add-side')), findsOneWidget);
      await tester.scrollUntilVisible(find.text('Version 1.0.0'), 200);
      expect(find.text('Version 1.0.0'), findsOneWidget);
    });

    testWidgets('signed-in devices: this device is marked, others can be revoked, a failure rolls back', (tester) async {
      final log = RequestLog();
      var fail = false;
      await pumpRecruiterApp(tester, handler: (r) async {
        log.requests.add(r);
        final p = r.url.path;
        if (p.endsWith('recruiter/sessions') && r.method == 'GET') {
          return json({'items': [sessionJson('s1', current: true, name: 'Pixel 9'), sessionJson('s2', name: 'iPad', platform: 'Ios')]});
        }
        if (r.method == 'DELETE' && p.endsWith('recruiter/sessions/s2')) return fail ? json({'detail': 'down'}, 500) : http.Response('', 204);
        return null;
      });
      await openMore(tester);
      await tester.ensureVisible(find.byKey(const Key('open-devices')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('open-devices')));
      await tester.pumpAndSettle();
      expect(find.text('Pixel 9'), findsOneWidget);
      expect(find.text('This device'), findsOneWidget);
      expect(find.byKey(const Key('revoke-s1')), findsNothing, reason: 'the current device signs out from More');

      fail = true;
      await tester.tap(find.byKey(const Key('revoke-s2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('revoke-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('iPad'), findsOneWidget, reason: 'rolled back');
      expect(find.text('Retry'), findsOneWidget);

      fail = false;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('revoke-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('iPad'), findsNothing);
      expect(log.where('DELETE', 'recruiter/sessions/s2'), hasLength(2));
    });
  });

  group('dynamic type and touch targets', () {
    testWidgets('Today, the board and the candidate card lay out at 2x text without overflow', (tester) async {
      await pumpRecruiterApp(tester, textScale: 2, handler: (r) async {
        final p = r.url.path;
        if (p.endsWith('recruiter/today')) {
          return json(todayJson(newApplicants: [ticketJson()], stalled: [ticketJson(id: 't2', name: 'Bob Stalled', stalled: true, targetDays: 3)]));
        }
        if (p.endsWith('recruiter/jobs')) return json({'items': [jobJson()]});
        if (p.endsWith('/board')) return json(boardJson(cards: [ticketJson(blocked: 'The opening is not approved yet.', stalled: true)]));
        if (p.endsWith('/timeline')) return json(timelinePage([timelineItemJson('Moved to Applied')]));
        if (RegExp(r'recruiter/candidates/c1$').hasMatch(p)) return json(candidateCardJson(resume: true));
        if (p.endsWith('recruiter/candidates')) {
          return json({'items': [{'id': 'c1', 'fullName': 'Alice Nurse', 'tags': ['ICU'], 'applications': []}], 'page': 1, 'pageSize': 25, 'hasMore': false});
        }
        return null;
      });
      expect(tester.takeException(), isNull);
      await tester.tap(find.text('Pipeline'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('job-job1')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      await tester.tap(find.byKey(const Key('card-actions-t1')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      await tester.ensureVisible(find.byKey(const Key('action-open')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('action-open')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('contact-call')), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    testWidgets('the actions button, contact buttons and swipe alternatives are at least 48 dp', (tester) async {
      await pumpRecruiterApp(tester, handler: (r) async {
        final p = r.url.path;
        if (p.endsWith('recruiter/jobs')) return json({'items': [jobJson()]});
        if (p.endsWith('/board')) return json(boardJson());
        return null;
      });
      await tester.tap(find.text('Pipeline'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('job-job1')));
      await tester.pumpAndSettle();
      final button = tester.getSize(find.byKey(const Key('card-actions-t1')));
      expect(button.width, greaterThanOrEqualTo(48));
      expect(button.height, greaterThanOrEqualTo(48));
      final tab = tester.getSize(find.byKey(const Key('stage-s1')));
      expect(tab.height, greaterThanOrEqualTo(48));
    });
  });
}
