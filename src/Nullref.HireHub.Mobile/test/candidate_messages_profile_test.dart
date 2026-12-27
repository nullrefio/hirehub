// M11: Messages (list, thread, optimistic send, new message), Profile, notification wiring.
import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/app/routing/navigation_coordinator.dart';
import 'package:hirehub_mobile/candidate/widgets/candidate_widgets.dart';
import 'package:http/http.dart' as http;
import 'package:provider/provider.dart';

import 'helpers/candidate_fakes.dart';
import 'helpers/fakes.dart';

Future<void> openMessages(WidgetTester tester) => tapTab(tester, 'Messages');

Future<void> openProfile(WidgetTester tester) => tapTab(tester, 'Profile');

Future<void> scrollTo(WidgetTester tester, Key key) async {
  if (find.byKey(key).evaluate().isEmpty) {
    await tester.scrollUntilVisible(find.byKey(key), 300, scrollable: find.byType(Scrollable).first);
  }
  await tester.ensureVisible(find.byKey(key));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(useTestFonts);

  group('Messages list', () {
    testWidgets('shows each conversation with its recruiter, preview and unread count, newest first', (tester) async {
      final s = CandidateServer()
        ..conversations = [
          conversationItemJson(id: 'old', job: 'ER Nurse', unread: 0, preview: 'Thanks!', at: '2026-09-20T08:00:00Z'),
          conversationItemJson(unread: 2),
        ];
      await pumpCandidateApp(tester, handler: s.call);
      await openMessages(tester);
      expect(find.text('ICU RN'), findsOneWidget);
      expect(find.text('Rita Recruiter'), findsNWidgets(2));
      expect(find.text('Can you do Tuesday?'), findsOneWidget);
      expect(find.descendant(of: find.byKey(const Key('conversation-cv1')), matching: find.text('2')), findsOneWidget);
      expect(tester.getTopLeft(find.byKey(const Key('conversation-cv1'))).dy < tester.getTopLeft(find.byKey(const Key('conversation-old'))).dy, isTrue);
    });

    testWidgets('empty list offers a new message', (tester) async {
      final s = CandidateServer()
        ..conversations = []
        ..unread = 0;
      await pumpCandidateApp(tester, handler: s.call);
      await openMessages(tester);
      expect(find.text('No messages yet'), findsOneWidget);
      await tester.tap(find.text('New message').last);
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('pick-a1')), findsOneWidget);
    });

    testWidgets('an error has a retry', (tester) async {
      final s = CandidateServer();
      var fail = true;
      await pumpCandidateApp(tester, handler: (r) async {
        if (fail && r.url.path.endsWith('messages/conversations')) return json(problem('Server down', 500), 500);
        return s.call(r);
      });
      await openMessages(tester);
      expect(find.text('Server down'), findsOneWidget);
      fail = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('conversation-cv1')), findsOneWidget);
    });

    testWidgets('opening a conversation marks it read and clears the tab badge', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      expect(find.byKey(const Key('messages-badge')), findsOneWidget);
      await openMessages(tester);
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      expect(s.log.where('PUT', 'conversations/cv1/read'), hasLength(1));
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('messages-badge')), findsNothing);
    });

    testWidgets('a refresh that fails keeps the list with a hint', (tester) async {
      final s = CandidateServer();
      var fail = false;
      await pumpCandidateApp(tester, handler: (r) async {
        if (fail && r.url.path.endsWith('messages/conversations')) return json(problem('Server down', 500), 500);
        return s.call(r);
      });
      await openMessages(tester);
      fail = true;
      await tester.fling(find.byType(ListView).first, const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(find.text('Could not refresh. Showing the last update.'), findsOneWidget);
      expect(find.byKey(const Key('conversation-cv1')), findsOneWidget);
    });
  });

  group('Thread', () {
    Future<CandidateServer> open(WidgetTester tester, {CandidateServer? server, Future<http.Response?> Function(http.Request)? wrap}) async {
      final s = server ?? CandidateServer();
      await pumpCandidateApp(tester, handler: wrap ?? s.call);
      await openMessages(tester);
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      return s;
    }

    testWidgets('shows the messages oldest first with the sender, and the application one tap away', (tester) async {
      await open(tester);
      expect(find.text('Hi Nora, thanks for applying.'), findsOneWidget);
      expect(find.text('Thank you! Happy to chat.'), findsOneWidget);
      double y(String t) => tester.getTopLeft(find.text(t)).dy;
      expect(y('Hi Nora, thanks for applying.') < y('Thank you! Happy to chat.'), isTrue);
      expect(y('Thank you! Happy to chat.') < y('Can you do Tuesday?'), isTrue);
      await tester.tap(find.byKey(const Key('conversation-open-application')));
      await tester.pumpAndSettle();
      expect(find.text('Application'), findsOneWidget);
    });

    testWidgets('a reply shows at once as sending, then as sent', (tester) async {
      final gate = Completer<void>();
      final s = CandidateServer();
      await open(tester, server: s, wrap: (r) async {
        if (r.method == 'POST' && r.url.path.endsWith('/messages')) await gate.future;
        return s.call(r);
      });
      await tester.enterText(find.byKey(const Key('reply-field')), 'Tuesday works');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pump();
      expect(find.text('Tuesday works'), findsOneWidget);
      expect(find.text('Sending...'), findsOneWidget);
      expect(tester.widget<TextField>(find.byKey(const Key('reply-field'))).controller!.text, isEmpty);
      gate.complete();
      await tester.pumpAndSettle();
      expect(find.text('Sending...'), findsNothing);
      expect(find.text('Tuesday works'), findsOneWidget);
      expect(bodyJson(s.log.where('POST', 'conversations/cv1/messages').single), {'body': 'Tuesday works'});
    });

    testWidgets('a refused reply stays as Not sent with Retry, which sends it', (tester) async {
      final s = CandidateServer()..replyStatus = 500;
      await open(tester, server: s);
      await tester.enterText(find.byKey(const Key('reply-field')), 'Tuesday works');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pumpAndSettle();
      expect(find.text('Not sent'), findsOneWidget);
      expect(find.text('Tuesday works'), findsOneWidget);
      s.replyStatus = 200;
      await tester.tap(find.byKey(const Key('retry-local-1')));
      await tester.pumpAndSettle();
      expect(find.text('Not sent'), findsNothing);
      expect(find.text('Tuesday works'), findsOneWidget);
      expect(s.log.where('POST', 'conversations/cv1/messages'), hasLength(2));
    });

    testWidgets('Discard removes a message that was not sent', (tester) async {
      final s = CandidateServer()..replyStatus = 500;
      await open(tester, server: s);
      await tester.enterText(find.byKey(const Key('reply-field')), 'Oops');
      await tester.pump();
      await tester.tap(find.byKey(const Key('reply-send')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('discard-local-1')));
      await tester.pumpAndSettle();
      expect(find.text('Oops'), findsNothing);
    });

    testWidgets('Send is disabled for an empty message', (tester) async {
      await open(tester);
      expect(tester.widget<IconButton>(find.byKey(const Key('reply-send'))).onPressed, isNull);
      await tester.enterText(find.byKey(const Key('reply-field')), '   ');
      await tester.pump();
      expect(tester.widget<IconButton>(find.byKey(const Key('reply-send'))).onPressed, isNull);
    });

    testWidgets('lays out at 2x text, with 48 dp send and labelled bubbles', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, textScale: 2);
      await openMessages(tester);
      await tester.tap(find.byKey(const Key('conversation-cv1')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('reply-send'))).shortestSide, greaterThanOrEqualTo(48));
      final handle = tester.ensureSemantics();
      expect(find.bySemanticsLabel(RegExp('You: Thank you! Happy to chat')), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('Rita Recruiter: Can you do Tuesday')), findsOneWidget);
      handle.dispose();
    });
  });

  group('New message', () {
    testWidgets('pick an application, write, send: lands in the new conversation', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await openMessages(tester);
      await tester.tap(find.byKey(const Key('new-message')));
      await tester.pumpAndSettle();
      expect(find.text('Which application is this about?'), findsOneWidget);
      expect(find.byKey(const Key('compose-body')), findsNothing, reason: 'pick the application first');
      await tester.tap(find.byKey(const Key('pick-a2')));
      await tester.pumpAndSettle();
      expect(tester.widget<FilledButton>(find.byKey(const Key('compose-send'))).onPressed, isNull);
      await tester.enterText(find.byKey(const Key('compose-body')), 'Hello there');
      await tester.pump();
      await tester.tap(find.byKey(const Key('compose-send')));
      await tester.pumpAndSettle();
      expect(bodyJson(s.log.where('POST', 'messages/conversations').single), {'ticketId': 'a2', 'subject': null, 'body': 'Hello there'});
      expect(find.byKey(const Key('reply-field')), findsOneWidget, reason: 'the thread opened');
      expect(find.text('Hello there'), findsOneWidget);
    });

    testWidgets('a failed send keeps the text and says why', (tester) async {
      final s = CandidateServer()..replyStatus = 500;
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3000);
      await openMessages(tester);
      await tester.tap(find.byKey(const Key('new-message')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('pick-a1')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('compose-body')), 'Keep me');
      await tester.pump();
      await tester.tap(find.byKey(const Key('compose-send')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('compose-error')), findsOneWidget);
      expect(find.text('Server down'), findsOneWidget);
      expect(tester.widget<TextField>(find.byKey(const Key('compose-body'))).controller!.text, 'Keep me');
      s.replyStatus = 200;
      await tester.tap(find.byKey(const Key('compose-send')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('reply-field')), findsOneWidget);
    });

    testWidgets('with no applications there is nothing to message about', (tester) async {
      final s = CandidateServer()
        ..applications = []
        ..conversations = [];
      await pumpCandidateApp(tester, handler: s.call);
      await openMessages(tester);
      await tester.tap(find.byKey(const Key('new-message')));
      await tester.pumpAndSettle();
      expect(find.text('Nothing to message about yet'), findsOneWidget);
    });
  });

  group('Profile', () {
    testWidgets('shows the name, the email (read-only), the phone and the agency', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 6000);
      await openProfile(tester);
      expect(find.text('Nora Nightingale'), findsOneWidget);
      expect(find.text('nora@example.com'), findsOneWidget);
      expect(find.text('Sign-in'), findsOneWidget, reason: 'the email is the identity and cannot be edited');
      expect(find.byKey(const Key('profile-phone')), findsOneWidget);
      expect(tester.widget<Text>(find.byKey(const Key('profile-phone'))).data, '+1 (214) 555-0199');
      expect(find.text('Acme Staffing'), findsOneWidget);
      expect(find.text('Version 1.0.0'), findsOneWidget);
    });

    testWidgets('editing the phone validates, saves and shows the new number', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call);
      await openProfile(tester);
      await tester.tap(find.byKey(const Key('edit-phone')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('phone-field')), '12');
      await tester.tap(find.byKey(const Key('phone-save')));
      await tester.pumpAndSettle();
      expect(find.text('A phone number has 7 to 15 digits.'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('phone-field')), '555-CALL-ME');
      await tester.tap(find.byKey(const Key('phone-save')));
      await tester.pumpAndSettle();
      expect(find.text('Use digits, spaces and + ( ) - . only.'), findsOneWidget);
      expect(s.log.where('PUT', 'candidate/profile/phone'), isEmpty);
      await tester.enterText(find.byKey(const Key('phone-field')), '+1 555 123 4567');
      await tester.tap(find.byKey(const Key('phone-save')));
      await tester.pumpAndSettle();
      expect(bodyJson(s.log.where('PUT', 'candidate/profile/phone').single), {'phone': '+1 555 123 4567'});
      expect(tester.widget<Text>(find.byKey(const Key('profile-phone'))).data, '+1 555 123 4567');
      expect(find.text('Phone number updated'), findsOneWidget);
    });

    testWidgets('a number the server refuses (422) shows its reason and changes nothing', (tester) async {
      final s = CandidateServer()..phoneStatus = 422;
      await pumpCandidateApp(tester, handler: s.call);
      await openProfile(tester);
      await tester.tap(find.byKey(const Key('edit-phone')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('phone-field')), '+1 555 123 4567');
      await tester.tap(find.byKey(const Key('phone-save')));
      await tester.pumpAndSettle();
      expect(find.text('The phone number is not valid.'), findsOneWidget);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(tester.widget<Text>(find.byKey(const Key('profile-phone'))).data, '+1 (214) 555-0199');
    });

    testWidgets('a profile that cannot load still shows the email and offers a retry', (tester) async {
      final s = CandidateServer();
      var fail = true;
      await pumpCandidateApp(tester, handler: (r) async {
        if (fail && r.url.path.endsWith('candidate/profile')) return json(problem('Server down', 500), 500);
        return s.call(r);
      });
      await openProfile(tester);
      expect(find.text('Could not load your details'), findsOneWidget);
      expect(find.text('nora@example.com'), findsWidgets);
      fail = false;
      await tester.tap(find.byKey(const Key('profile-retry')));
      await tester.pumpAndSettle();
      expect(find.text('Nora Nightingale'), findsOneWidget);
    });

    testWidgets('Request data deletion asks first, then sends the request once', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3600);
      await openProfile(tester);
      await scrollTo(tester, const Key('request-deletion'));
      await tester.tap(find.byKey(const Key('request-deletion')));
      await tester.pumpAndSettle();
      expect(find.text('Request data deletion?'), findsOneWidget);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(s.log.where('POST', 'data-deletion-request'), isEmpty);
      await tester.tap(find.byKey(const Key('request-deletion')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('deletion-reason')), 'Moving on');
      await tester.tap(find.byKey(const Key('deletion-confirm')));
      await tester.pumpAndSettle();
      expect(bodyJson(s.log.where('POST', 'data-deletion-request').single), {'reason': 'Moving on'});
      expect(find.textContaining('Waiting for your agency'), findsOneWidget);
      expect(tester.widget<ListTile>(find.byKey(const Key('request-deletion'))).onTap, isNull, reason: 'one pending request at a time');
    });

    testWidgets('signed-in devices lists them and revokes another phone after confirming', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (r.method == 'DELETE') {
          s.log.requests.add(r);
          return http.Response('', 204);
        }
        return s.call(r);
      }, physicalHeight: 3600);
      await openProfile(tester);
      await scrollTo(tester, const Key('open-devices'));
      await tester.tap(find.byKey(const Key('open-devices')));
      await tester.pumpAndSettle();
      expect(find.text('Pixel 9'), findsOneWidget);
      expect(find.text('This device'), findsOneWidget);
      await tester.tap(find.byKey(const Key('revoke-ms2')));
      await tester.pumpAndSettle();
      expect(find.textContaining('a new email link or code'), findsOneWidget);
      await tester.tap(find.byKey(const Key('revoke-confirm')));
      await tester.pumpAndSettle();
      expect(s.log.where('DELETE', 'candidate/sessions/ms2'), hasLength(1));
      expect(find.text('iPhone 15'), findsNothing);
    });

    testWidgets('theme mode switches between system, light and dark', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 3800);
      await openProfile(tester);
      await tester.tap(find.text('Dark'));
      await tester.pumpAndSettle();
      expect(tester.widget<MaterialApp>(find.byType(MaterialApp)).themeMode, ThemeMode.dark);
      await tester.tap(find.text('Light'));
      await tester.pumpAndSettle();
      expect(tester.widget<MaterialApp>(find.byType(MaterialApp)).themeMode, ThemeMode.light);
    });

    testWidgets('switch side appears only when a recruiter session exists', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4000);
      await openProfile(tester);
      await scrollTo(tester, const Key('add-side'));
      expect(find.byKey(const Key('switch-side')), findsNothing);
      expect(find.text('Sign in as a recruiter'), findsOneWidget);
    });

    testWidgets('with both sessions Switch to recruiter is offered and works', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 4000, stored: {...candidateStored, 'staff_refresh': 'acme.s', 'active_side': 'candidate'});
      await openProfile(tester);
      await scrollTo(tester, const Key('switch-side'));
      await tester.tap(find.byKey(const Key('switch-side')));
      await tester.pumpAndSettle();
      expect(find.descendant(of: find.byType(NavigationBar), matching: find.text('Today')), findsOneWidget);
    });

    testWidgets('sign out asks, then leaves the candidate shell', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (r.url.path.endsWith('auth/logout')) return http.Response('', 204);
        return s.call(r);
      }, physicalHeight: 4000);
      await openProfile(tester);
      await scrollTo(tester, const Key('sign-out'));
      await tester.tap(find.byKey(const Key('sign-out')));
      await tester.pumpAndSettle();
      expect(find.text('Sign out?'), findsOneWidget);
      await tester.tap(find.widgetWithText(TextButton, 'Sign out'));
      await tester.pumpAndSettle();
      expect(find.byType(NavigationBar), findsNothing);
    });

    testWidgets('the inbox and the preferences are the shared screens', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: (r) async {
        if (r.url.path.endsWith('/notifications')) {
          return json({
            'items': [
              {'id': 'n1', 'type': 'OfferReceived', 'title': 'You have an offer', 'body': 'Travel RN', 'data': {'route': '/candidate/offers/of1'}, 'createdAt': '2026-10-01T08:00:00Z', 'readAt': null},
            ],
            'page': 1,
            'pageSize': 25,
            'hasMore': false,
            'unreadCount': 1,
          });
        }
        if (r.url.path.endsWith('/read')) return http.Response('', 204);
        return s.call(r);
      }, physicalHeight: 4400);
      await openProfile(tester);
      await tester.tap(find.text('Inbox'));
      await tester.pumpAndSettle();
      expect(find.text('You have an offer'), findsOneWidget);
      await tester.tap(find.byKey(const Key('notification-n1')));
      await tester.pumpAndSettle();
      expect(find.text('Your offer'), findsOneWidget, reason: 'the push route opens the offer');
    });

    testWidgets('lays out at 2x text without overflow', (tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, textScale: 2);
      await openProfile(tester);
      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byKey(const Key('edit-phone'))).height, greaterThanOrEqualTo(48));
    });
  });

  group('notification and deep-link routes', () {
    Future<NavigationCoordinator> coordinatorOf(WidgetTester tester) async {
      final s = CandidateServer();
      await pumpCandidateApp(tester, handler: s.call, physicalHeight: 6000);
      return Provider.of<NavigationCoordinator>(tester.element(find.byType(NavigationBar)), listen: false);
    }

    testWidgets('InterviewInvite opens the slot picker', (tester) async {
      final c = await coordinatorOf(tester);
      await c.openNotificationRoute('/candidate/interviews/slot-offers/so1');
      await tester.pumpAndSettle();
      expect(find.text('Interview time'), findsOneWidget);
      expect(find.byKey(const Key('slot-s1')), findsOneWidget);
    });

    testWidgets('OfferReceived opens the offer', (tester) async {
      final c = await coordinatorOf(tester);
      await c.openNotificationRoute('/candidate/offers/of1');
      await tester.pumpAndSettle();
      expect(find.text('Your offer'), findsOneWidget);
    });

    testWidgets('StatusChanged opens the application', (tester) async {
      final c = await coordinatorOf(tester);
      await c.openNotificationRoute('/candidate/applications/a1');
      await tester.pumpAndSettle();
      expect(find.text('Application'), findsOneWidget);
      expect(find.byKey(const Key('message-recruiter')), findsOneWidget);
    });

    testWidgets('NewMessage opens the conversation, and Back returns to the tab it came from', (tester) async {
      final c = await coordinatorOf(tester);
      await c.openNotificationRoute('/candidate/messages/cv1');
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('reply-field')), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('YOUR APPLICATIONS'), findsOneWidget, reason: 'Home, where the app was');
    });

    testWidgets('InterviewReminder (the slot offer route again) opens the picker even from another tab', (tester) async {
      final c = await coordinatorOf(tester);
      await tapTab(tester, 'Profile');
      await c.openNotificationRoute('/candidate/interviews/slot-offers/so1');
      await tester.pumpAndSettle();
      expect(find.text('Interview time'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('Version 1.0.0'), findsOneWidget, reason: 'Back returns to Profile');
    });
  });

  test('day and time labels are readable', () {
    expect(dayLabel(DateTime(2026, 10, 6, 14)), 'Tue, Oct 6');
    expect(dayTimeLabel(DateTime(2026, 10, 6, 14)), contains('Tue, Oct 6 at '));
  });
}
