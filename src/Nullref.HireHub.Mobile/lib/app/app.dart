import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../candidate/services/candidate_api.dart';
import '../candidate/services/agency_unread.dart';
import '../candidate/services/credential_api.dart';
import '../candidate/services/credentials_controller.dart';
import '../core/documents/document_capture.dart';
import '../core/documents/document_files.dart';
import '../candidate/services/device_actions.dart';
import '../candidate/services/referral_sharing.dart';
import '../candidate/services/messages_controller.dart' as candidate_messages;
import '../core/api/api_client.dart';
import '../core/badge/badge_scanner.dart';
import '../core/deeplink/deep_link.dart';
import '../core/push/push_service.dart';
import '../core/push/push_transport.dart';
import '../core/security/privacy_shield.dart';
import '../core/services/auth_api.dart';
import '../core/services/device_api.dart';
import '../core/services/meta_api.dart';
import '../core/services/notification_api.dart';
import '../core/speech/speech_engine.dart';
import '../core/session/biometric_authenticator.dart';
import '../core/session/session_service.dart';
import '../core/storage/key_value_store.dart';
import '../core/version/version_gate.dart';
import '../recruiter/services/contact_actions.dart';
import '../recruiter/services/messages_controller.dart';
import '../recruiter/services/recently_viewed.dart';
import '../recruiter/services/recruiter_api.dart';
import '../recruiter/services/today_controller.dart' show TimeZoneReader, deviceTimeZone;
import '../shared_screens/lock_screen.dart';
import '../shared_screens/update_required_screen.dart';
import 'config.dart';
import 'routing/app_router.dart';
import 'routing/navigation_coordinator.dart';
import 'routing/routes.dart';
import 'theme/app_theme.dart';
import 'theme/theme_controller.dart';

/// Dependencies of the app, injectable so widget tests can run it without a network.
class AppDependencies {
  AppDependencies({
    required this.store,
    required this.apiBaseUrl,
    required this.appVersion,
    BiometricAuthenticator? biometrics,
    PushTransport? pushTransport,
    this.enableDeepLinks = true,
    this.api,
    this.contactLauncher,
    this.resumeOpener,
    this.timeZone,
    this.linkLauncher,
    this.calendarExporter,
    this.documentCapture,
    this.documentPreparer,
    this.documentSharer,
    this.speechEngine,
    this.referralSharer,
    this.badgeScanner,
    this.demoLogin = AppConfigDefaults.demoLogin,
  })  : biometrics = biometrics ?? LocalAuthBiometrics(),
        pushTransport = pushTransport ?? FirebasePushTransport();

  final KeyValueStore store;
  final String apiBaseUrl;
  final String appVersion;
  final BiometricAuthenticator biometrics;
  final PushTransport pushTransport;
  final bool enableDeepLinks;

  /// Test hook: a pre-built client (with a fake HTTP client).
  final ApiClient? api;

  /// Test hooks: stand-ins for the phone, messages and mail apps and for opening a resume file.
  final ContactLauncher? contactLauncher;
  final FileOpener? resumeOpener;
  final TimeZoneReader? timeZone;

  /// Test hooks: stand-ins for the browser (interview join links) and the calendar share sheet.
  final LinkLauncher? linkLauncher;
  final CalendarExporter? calendarExporter;

  /// Test hooks for the credential wallet: the camera, scanner and file pickers, the image
  /// compression, and the share sheet a PDF is opened with.
  final DocumentCapture? documentCapture;
  final DocumentPreparer? documentPreparer;
  final DocumentSharer? documentSharer;

  /// Test hook: the on-device speech recogniser behind voice notes.
  final SpeechEngine? speechEngine;

  /// Test hook: the share sheet a referral link is handed to.
  final ReferralSharer? referralSharer;

  /// Test hook: the camera view behind the recruiter's Scan badge.
  final BadgeScanner? badgeScanner;

  /// Demo login screens instead of the real sign-in (see [AppConfigDefaults.demoLogin]); tests pass false.
  final bool demoLogin;
}

/// The HireHub app: providers, theme (system by default, user override) and the router.
class HireHubApp extends StatefulWidget {
  const HireHubApp({super.key, required this.dependencies});

  final AppDependencies dependencies;

  @override
  State<HireHubApp> createState() => _HireHubAppState();
}

class _HireHubAppState extends State<HireHubApp> with WidgetsBindingObserver {
  final _navigatorKey = GlobalKey<NavigatorState>();
  late final ApiClient _api = widget.dependencies.api ?? ApiClient(baseUrl: widget.dependencies.apiBaseUrl);
  late final AuthApi _authApi = AuthApi(_api);
  late final DeviceApi _deviceApi = DeviceApi(_api);
  late final NotificationApi _notificationApi = NotificationApi(_api);
  late final RecruiterApi _recruiterApi = RecruiterApi(_api);
  late final CandidateApi _candidateApi = CandidateApi(_api);
  late final CredentialApi _credentialApi = CredentialApi(_api);
  late final DocumentPreparer _documentPreparer = widget.dependencies.documentPreparer ?? DocumentPreparer();
  late final SpeechEngine _speechEngine = widget.dependencies.speechEngine ?? PlatformSpeechEngine();
  late final ReferralSharer _referralSharer = widget.dependencies.referralSharer ?? ReferralSharer();
  late final DocumentViewer _documentViewer = DocumentViewer(api: _credentialApi, sharer: widget.dependencies.documentSharer);
  late final candidate_messages.CandidateBadges _candidateBadges = candidate_messages.CandidateBadges(_candidateApi);
  late final AgencyUnreadController _agencyUnread = AgencyUnreadController(session: _session, api: _candidateApi);
  String? _lastAgency;
  late final LinkLauncher _linkLauncher = widget.dependencies.linkLauncher ?? LinkLauncher();
  late final CalendarExporter _calendarExporter = widget.dependencies.calendarExporter ?? CalendarExporter();
  late final RecruiterBadges _badges = RecruiterBadges(_recruiterApi);
  late final RecentlyViewedCandidates _recentlyViewed = RecentlyViewedCandidates();
  late final ContactLauncher _contactLauncher = widget.dependencies.contactLauncher ?? ContactLauncher();
  late final ResumeViewer _resumeViewer = ResumeViewer(api: _recruiterApi, opener: widget.dependencies.resumeOpener);
  late final ThemeController _theme = ThemeController(widget.dependencies.store);
  late final SessionService _session = SessionService(
    store: widget.dependencies.store,
    api: _api,
    authApi: _authApi,
    biometrics: widget.dependencies.biometrics,
    appVersion: widget.dependencies.appVersion,
  );
  late final VersionGate _versionGate =
      VersionGate(metaApi: MetaApi(_api), installedVersion: widget.dependencies.appVersion);
  late final GoRouter _router = buildRouter(
    session: _session,
    navigatorKey: _navigatorKey,
    appVersion: widget.dependencies.appVersion,
    demo: widget.dependencies.demoLogin,
  );
  late final NavigationCoordinator _coordinator = NavigationCoordinator(
    session: _session,
    // A job board or candidate card opens on top of the current screen so Back returns to it;
    // everything else replaces the stack.
    goTo: (location) => Routes.isDetail(location) ? _router.push<void>(location) : _router.go(location),
    navigatorKey: _navigatorKey,
  );
  late final PushService _push = PushService(
    transport: widget.dependencies.pushTransport,
    deviceApi: _deviceApi,
    session: _session,
    onOpenRoute: (route) => _coordinator.openNotificationRoute(route),
  );
  final DeepLinkService _deepLinks = DeepLinkService();

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _session.addListener(_forgetRecentsWithoutStaff);
    _boot();
  }

  /// Candidates the recruiter looked at are not kept once the recruiter session is gone.
  void _forgetRecentsWithoutStaff() {
    if (!_session.hasStaff) {
      _recentlyViewed.clear();
      _badges.reset();
    }
    // The unread count of a candidate who signed out is not shown to the next one.
    if (!_session.hasCandidate) {
      _candidateBadges.reset();
      _agencyUnread.reset();
    }
    // Another agency became active: the previous agency's count is not the new one's.
    final agency = _session.candidate?.tenantSlug;
    if (agency != _lastAgency) {
      final changed = _lastAgency != null && agency != null;
      _lastAgency = agency;
      if (changed) {
        _candidateBadges
          ..reset()
          ..refresh();
        _agencyUnread.refresh();
      }
    }
  }

  Future<void> _boot() async {
    await _theme.load();
    await _session.restore();
    _versionGate.check();
    if (widget.dependencies.enableDeepLinks) {
      await _deepLinks.start(_coordinator.handleUri);
    }
    await _push.start();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) => _session.didChangeLifecycle(state);

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _session.removeListener(_forgetRecentsWithoutStaff);
    _recentlyViewed.dispose();
    _badges.dispose();
    _candidateBadges.dispose();
    _agencyUnread.dispose();
    _deepLinks.dispose();
    _push.dispose();
    _coordinator.dispose();
    _router.dispose();
    _session.dispose();
    _api.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return MultiProvider(
      providers: [
        ChangeNotifierProvider<SessionService>.value(value: _session),
        ChangeNotifierProvider<ThemeController>.value(value: _theme),
        ChangeNotifierProvider<VersionGate>.value(value: _versionGate),
        Provider<AuthApi>.value(value: _authApi),
        Provider<NotificationApi>.value(value: _notificationApi),
        Provider<RecruiterApi>.value(value: _recruiterApi),
        Provider<ApiClient>.value(value: _api),
        Provider<CandidateApi>.value(value: _candidateApi),
        Provider<CredentialApi>.value(value: _credentialApi),
        Provider<DocumentViewer>.value(value: _documentViewer),
        Provider<DocumentCapture>.value(value: widget.dependencies.documentCapture ?? const PlatformDocumentCapture()),
        Provider<DocumentPreparer>.value(value: _documentPreparer),
        Provider<SpeechEngine>.value(value: _speechEngine),
        Provider<ReferralSharer>.value(value: _referralSharer),
        Provider<BadgeScanner>.value(value: widget.dependencies.badgeScanner ?? const PlatformBadgeScanner()),
        ChangeNotifierProvider<candidate_messages.CandidateBadges>.value(value: _candidateBadges),
        ChangeNotifierProvider<AgencyUnreadController>.value(value: _agencyUnread),
        Provider<LinkLauncher>.value(value: _linkLauncher),
        Provider<CalendarExporter>.value(value: _calendarExporter),
        ChangeNotifierProvider<RecentlyViewedCandidates>.value(value: _recentlyViewed),
        ChangeNotifierProvider<RecruiterBadges>.value(value: _badges),
        Provider<ContactLauncher>.value(value: _contactLauncher),
        Provider<TimeZoneReader>.value(value: widget.dependencies.timeZone ?? deviceTimeZone),
        Provider<ResumeViewer>.value(value: _resumeViewer),
        Provider<NavigationCoordinator>.value(value: _coordinator),
        Provider<PushService>.value(value: _push),
      ],
      child: Consumer<ThemeController>(
        builder: (context, theme, _) => MaterialApp.router(
          title: 'HireHub',
          debugShowCheckedModeBanner: false,
          theme: AppTheme.light(),
          darkTheme: AppTheme.dark(),
          themeMode: theme.mode,
          routerConfig: _router,
          builder: (context, child) => _Overlays(session: _session, gate: _versionGate, child: child ?? const SizedBox.shrink()),
        ),
      ),
    );
  }
}

/// Layers above the router: the recruiter privacy cover, the biometric lock and the
/// minimum-version gate.
class _Overlays extends StatelessWidget {
  const _Overlays({required this.session, required this.gate, required this.child});

  final SessionService session;
  final VersionGate gate;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return PrivacyShield(
      session: session,
      child: ListenableBuilder(
        listenable: Listenable.merge([session, gate]),
        builder: (context, _) => Stack(
          fit: StackFit.expand,
          children: [
            child,
            if (session.locked) const Positioned.fill(child: LockScreen()),
            if (gate.updateRequired) Positioned.fill(child: UpdateRequiredScreen(supportEmail: gate.supportEmail)),
          ],
        ),
      ),
    );
  }
}
