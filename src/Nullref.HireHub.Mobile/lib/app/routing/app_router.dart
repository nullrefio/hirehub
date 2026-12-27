import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../candidate/screens/application_detail_screen.dart';
import '../../candidate/screens/applications_screen.dart';
import '../../candidate/screens/candidate_shell.dart';
import '../../candidate/screens/compose_screen.dart';
import '../../candidate/screens/availability_screen.dart';
import '../../candidate/screens/credential_detail_screen.dart';
import '../../candidate/screens/credential_form_screen.dart';
import '../../candidate/screens/documents_screen.dart';
import '../../candidate/screens/conversation_screen.dart';
import '../../candidate/screens/home_screen.dart';
import '../../candidate/screens/job_matches_screen.dart';
import '../../candidate/screens/my_qr_screen.dart';
import '../../candidate/screens/referrals_screen.dart';
import '../../candidate/screens/messages_screen.dart';
import '../../candidate/screens/offer_screen.dart';
import '../../candidate/screens/profile_screen.dart';
import '../../candidate/screens/slot_offer_screen.dart';
import '../../candidate/widgets/agency_scope.dart';
import 'package:provider/provider.dart';

import '../../core/api/api_client.dart';
import '../../core/services/sessions_api.dart';
import '../../core/session/session_service.dart';
import '../../recruiter/screens/approvals_screen.dart';
import '../../recruiter/screens/candidate_card_screen.dart';
import '../../recruiter/screens/capture_cv_screen.dart';
import '../../recruiter/screens/candidates_screen.dart';
import '../../recruiter/screens/conversation_screen.dart';
import '../../recruiter/screens/interviews_screen.dart';
import '../../recruiter/screens/job_board_screen.dart';
import '../../recruiter/screens/messages_screen.dart';
import '../../recruiter/screens/more_screen.dart';
import '../../recruiter/screens/pipeline_screen.dart';
import '../../recruiter/screens/recruiter_shell.dart';
import '../../recruiter/models/capture_models.dart';
import '../../recruiter/screens/scan_badge_screen.dart';
import '../../recruiter/screens/scorecard_screen.dart';
import '../../recruiter/screens/today_screen.dart';
import '../../shared_screens/candidate_agency_screen.dart';
import '../../shared_screens/candidate_email_screen.dart';
import '../../shared_screens/candidate_verify_screen.dart';
import '../../shared_screens/check_email_screen.dart';
import '../../shared_screens/demo_candidate_accounts_screen.dart';
import '../../shared_screens/demo_candidate_agency_screen.dart';
import '../../shared_screens/demo_staff_screen.dart';
import '../../shared_screens/devices_screen.dart';
import '../../shared_screens/notification_preferences_screen.dart';
import '../../shared_screens/notifications_screen.dart';
import '../../shared_screens/splash_screen.dart';
import '../../shared_screens/staff_sign_in_screen.dart';
import '../../shared_screens/welcome_screen.dart';
import '../config.dart';
import 'redirect.dart';
import 'routes.dart';

/// Builds the app router: welcome and auth routes, the recruiter shell (`/r/*`), the candidate
/// shell (`/c/*`) and the redirect guard ([appRedirect]) re-evaluated whenever the session changes.
GoRouter buildRouter({
  required SessionService session,
  required GlobalKey<NavigatorState> navigatorKey,
  required String appVersion,
  String initialLocation = '/',
  bool demo = AppConfigDefaults.demoLogin,
}) {
  return GoRouter(
    navigatorKey: navigatorKey,
    initialLocation: initialLocation,
    refreshListenable: session,
    redirect: (context, state) => appRedirect(session, state.uri, demo: demo),
    routes: [
      GoRoute(path: Routes.splash, builder: (_, _) => const SplashScreen()),
      GoRoute(path: Routes.welcome, builder: (_, _) => WelcomeScreen(demo: demo)),
      GoRoute(path: Routes.staffSignIn, builder: (_, _) => const StaffSignInScreen()),
      GoRoute(path: Routes.demoStaff, builder: (_, _) => const DemoStaffScreen()),
      GoRoute(path: Routes.demoCandidateAgency, builder: (_, state) => DemoCandidateAgencyScreen(add: state.uri.queryParameters['add'] == '1')),
      GoRoute(
        path: Routes.demoCandidateAccounts,
        builder: (_, state) => DemoCandidateAccountsScreen(
          slug: state.uri.queryParameters['slug'] ?? '',
          agencyName: state.uri.queryParameters['name'],
          add: state.uri.queryParameters['add'] == '1',
        ),
      ),
      GoRoute(path: Routes.candidateAgency, builder: (_, state) => CandidateAgencyScreen(add: state.uri.queryParameters['add'] == '1')),
      GoRoute(
        path: Routes.candidateEmail,
        builder: (_, state) => CandidateEmailScreen(
          slug: state.uri.queryParameters['slug'] ?? '',
          agencyName: state.uri.queryParameters['name'],
          add: state.uri.queryParameters['add'] == '1',
        ),
      ),
      GoRoute(
        path: Routes.candidateCheckEmail,
        builder: (_, state) => CheckEmailScreen(
          slug: state.uri.queryParameters['slug'] ?? '',
          email: state.uri.queryParameters['email'] ?? '',
          add: state.uri.queryParameters['add'] == '1',
        ),
      ),
      GoRoute(
        // Deep-link target: slug from the path, token from the fragment.
        path: '${Routes.candidateVerifyBase}/:slug',
        builder: (_, state) => CandidateVerifyScreen(
          slug: state.pathParameters['slug'] ?? '',
          token: _fragmentToken(state.uri),
        ),
      ),
      GoRoute(path: Routes.notifications, builder: (_, _) => const NotificationsScreen()),
      GoRoute(path: Routes.notificationPreferences, builder: (_, _) => const NotificationPreferencesScreen()),
      // Recruiter detail screens sit above the shell (no tab bar) so Back returns to the tab.
      GoRoute(
        path: '${Routes.jobBoardBase}/:jobId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => JobBoardScreen(jobId: state.pathParameters['jobId'] ?? ''),
      ),
      GoRoute(
        path: '${Routes.candidateCardBase}/:candidateId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateCardScreen(candidateId: state.pathParameters['candidateId'] ?? ''),
      ),
      GoRoute(path: Routes.devices, parentNavigatorKey: navigatorKey, builder: (ctx, _) => SignedInDevicesScreen(api: SessionsApi.recruiter(ctx.read<ApiClient>()))),
      GoRoute(path: Routes.captureCv, parentNavigatorKey: navigatorKey, builder: (_, state) => RecruiterCaptureCvScreen(prefill: state.extra is BadgePrefill ? state.extra as BadgePrefill : null)),
      GoRoute(path: Routes.scanBadgeBase, parentNavigatorKey: navigatorKey, builder: (_, state) => ScanBadgeScreen(initialCode: state.uri.queryParameters['code'])),
      GoRoute(path: Routes.approvals, parentNavigatorKey: navigatorKey, builder: (_, _) => const RecruiterApprovalsScreen()),
      GoRoute(path: Routes.interviews, parentNavigatorKey: navigatorKey, builder: (_, _) => const RecruiterInterviewsScreen()),
      GoRoute(
        path: '${Routes.scorecardBase}/:panelId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => RecruiterScorecardScreen(panelId: state.pathParameters['panelId'] ?? ''),
      ),
      GoRoute(
        path: '${Routes.conversationBase}/:conversationId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => RecruiterConversationScreen(conversationId: state.pathParameters['conversationId'] ?? ''),
      ),
      // Candidate detail screens sit above the shell (no tab bar) so Back returns to the tab.
      GoRoute(
        path: '${Routes.applicationBase}/:applicationId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateApplicationDetailScreen(applicationId: state.pathParameters['applicationId'] ?? ''),
      ),
      GoRoute(
        path: Routes.documentNew,
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateCredentialFormScreen(initialTypeId: state.uri.queryParameters['type']),
      ),
      GoRoute(
        path: Routes.jobMatches,
        parentNavigatorKey: navigatorKey,
        builder: (_, _) => const CandidateJobMatchesScreen(),
      ),
      GoRoute(
        path: Routes.myQr,
        parentNavigatorKey: navigatorKey,
        builder: (_, _) => const CandidateMyQrScreen(),
      ),
      GoRoute(
        path: Routes.referrals,
        parentNavigatorKey: navigatorKey,
        builder: (_, _) => const CandidateReferralsScreen(),
      ),
      GoRoute(
        path: Routes.availability,
        parentNavigatorKey: navigatorKey,
        builder: (_, _) => const CandidateAvailabilityScreen(),
      ),
      GoRoute(
        path: '${Routes.documentBase}/:credentialId/edit',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateCredentialFormScreen(
          credentialId: state.pathParameters['credentialId'] ?? '',
          startWithFile: state.uri.queryParameters['replace'] == '1',
        ),
      ),
      GoRoute(
        path: '${Routes.documentBase}/:credentialId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateCredentialDetailScreen(credentialId: state.pathParameters['credentialId'] ?? ''),
      ),
      GoRoute(
        path: '${Routes.slotOfferBase}/:offerId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateSlotOfferScreen(offerId: state.pathParameters['offerId'] ?? ''),
      ),
      GoRoute(
        path: '${Routes.offerBase}/:offerId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateOfferScreen(offerId: state.pathParameters['offerId'] ?? ''),
      ),
      GoRoute(
        path: '${Routes.candidateConversationBase}/:conversationId',
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateConversationScreen(conversationId: state.pathParameters['conversationId'] ?? ''),
      ),
      GoRoute(
        path: Routes.candidateCompose,
        parentNavigatorKey: navigatorKey,
        builder: (_, state) => CandidateComposeScreen(ticketId: state.uri.queryParameters['ticketId'], jobTitle: state.uri.queryParameters['job']),
      ),
      GoRoute(
        path: Routes.candidateDevices,
        parentNavigatorKey: navigatorKey,
        builder: (ctx, _) => SignedInDevicesScreen(api: SessionsApi.candidate(ctx.read<ApiClient>()), comeBackHint: 'a new email link or code'),
      ),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => RecruiterShell(navigationShell: shell),
        branches: [
          StatefulShellBranch(routes: [GoRoute(path: Routes.today, builder: (_, _) => const RecruiterTodayScreen())]),
          StatefulShellBranch(routes: [GoRoute(path: Routes.pipeline, builder: (_, _) => const RecruiterPipelineScreen())]),
          StatefulShellBranch(routes: [GoRoute(path: Routes.candidates, builder: (_, _) => const RecruiterCandidatesScreen())]),
          StatefulShellBranch(routes: [GoRoute(path: Routes.recruiterMessages, builder: (_, _) => const RecruiterMessagesScreen())]),
          StatefulShellBranch(
            routes: [GoRoute(path: Routes.more, builder: (_, _) => RecruiterMoreScreen(appVersion: appVersion))],
          ),
        ],
      ),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => CandidateShell(navigationShell: shell),
        branches: [
          StatefulShellBranch(routes: [GoRoute(path: Routes.home, builder: (_, _) => AgencyScope(child: const CandidateHomeScreen()))]),
          StatefulShellBranch(routes: [GoRoute(path: Routes.applications, builder: (_, _) => AgencyScope(child: const CandidateApplicationsScreen()))]),
          StatefulShellBranch(routes: [GoRoute(path: Routes.documents, builder: (_, _) => AgencyScope(child: const CandidateDocumentsScreen()))]),
          StatefulShellBranch(routes: [GoRoute(path: Routes.candidateMessages, builder: (_, _) => AgencyScope(child: const CandidateMessagesScreen()))]),
          StatefulShellBranch(
            routes: [GoRoute(path: Routes.profile, builder: (_, _) => AgencyScope(child: CandidateProfileScreen(appVersion: appVersion)))],
          ),
        ],
      ),
    ],
  );
}

String? _fragmentToken(Uri uri) {
  if (uri.fragment.isEmpty) return uri.queryParameters['token'];
  try {
    return Uri.splitQueryString(uri.fragment)['token'];
  } catch (_) {
    return null;
  }
}
