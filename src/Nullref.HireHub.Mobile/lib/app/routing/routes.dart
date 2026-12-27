/// Route paths (MOBILE-APP-PLAN.md 4.3).
abstract final class Routes {
  static const splash = '/splash';
  static const welcome = '/welcome';

  static const staffSignIn = '/auth/staff';
  static const candidateAgency = '/auth/candidate/agency';
  static const candidateEmail = '/auth/candidate/email';
  static const candidateCheckEmail = '/auth/candidate/check-email';
  // Demo login (AppConfigDefaults.demoLogin): ready lists instead of the typed sign-in screens.
  static const demoStaff = '/auth/staff/demo';
  static const demoCandidateAgency = '/auth/candidate/demo';
  static const demoCandidateAccounts = '/auth/candidate/demo/accounts';
  static const demoCandidateAgencyAdd = '$demoCandidateAgency?add=1';

  static String demoCandidateAccountsFor({required String slug, String? name, bool add = false}) =>
      Uri(path: demoCandidateAccounts, queryParameters: {'slug': slug, if (name != null) 'name': name, if (add) 'add': '1'}).toString();

  static const candidateVerifyBase = '/auth/candidate/verify';

  /// The deep-link target: slug in the path, token in the fragment.
  static String candidateVerify(String slug, String token) =>
      '$candidateVerifyBase/${Uri.encodeComponent(slug)}#token=${Uri.encodeQueryComponent(token)}';

  /// "Add another agency": the same sign-in screens, entered from a signed-in candidate shell
  /// (`add=1` is carried through every step). It never signs the current agency out.
  static const candidateAgencyAdd = '$candidateAgency?add=1';

  static String candidateEmailFor({required String slug, String? name, bool add = false}) =>
      Uri(path: candidateEmail, queryParameters: {'slug': slug, 'name': ?name, if (add) 'add': '1'}).toString();

  static String candidateCheckEmailFor({required String slug, required String email, String? name, bool add = false}) =>
      Uri(path: candidateCheckEmail, queryParameters: {'slug': slug, 'email': email, 'name': ?name, if (add) 'add': '1'})
          .toString();

  static const recruiterPrefix = '/r';
  static const today = '/r/today';
  static const pipeline = '/r/pipeline';
  static const candidates = '/r/candidates';
  static const recruiterMessages = '/r/messages';
  static const more = '/r/more';

  static const candidatePrefix = '/c';
  static const home = '/c/home';
  static const applications = '/c/applications';
  static const documents = '/c/documents';
  static const candidateMessages = '/c/messages';
  static const profile = '/c/profile';

  static const notifications = '/notifications';
  static const notificationPreferences = '/notifications/preferences';

  // Recruiter detail screens: full-screen routes above the shell, pushed from any tab.
  static const jobBoardBase = '/r/jobs';
  static const candidateCardBase = '/r/candidates';
  static const devices = '/r/devices';
  static const approvals = '/r/approvals';
  static const interviews = '/r/interviews';
  static const captureCv = '/r/capture-cv';
  static const scanBadgeBase = '/r/scan-badge';

  /// The badge scan; with [code] (a deep link) it looks that code up straight away.
  static String scanBadge({String? code}) => code == null ? scanBadgeBase : Uri(path: scanBadgeBase, queryParameters: {'code': code}).toString();
  static const scorecardBase = '/r/scorecards';
  static const conversationBase = '/r/messages';

  static String jobBoard(String jobId) => '$jobBoardBase/${Uri.encodeComponent(jobId)}';
  static String candidateCard(String candidateId) => '$candidateCardBase/${Uri.encodeComponent(candidateId)}';
  static String scorecard(String interviewPanelId) => '$scorecardBase/${Uri.encodeComponent(interviewPanelId)}';
  static String conversation(String conversationId) => '$conversationBase/${Uri.encodeComponent(conversationId)}';

  // Candidate detail screens: full-screen routes above the shell, pushed from any tab.
  static const applicationBase = '/c/applications';
  static const slotOfferBase = '/c/interviews';
  static const offerBase = '/c/offers';
  static const candidateConversationBase = '/c/messages';
  static const documentBase = '/c/documents';
  static const documentNew = '/c/documents/new';

  /// Add a document of a given type (from a job's checklist): opens past the type picker.
  static String documentNewOfType(String credentialTypeId) =>
      Uri(path: documentNew, queryParameters: {'type': credentialTypeId}).toString();
  static const candidateCompose = '/c/compose';
  static const candidateDevices = '/c/devices';
  static const availability = '/c/availability';
  static const jobMatches = '/c/job-matches';
  static const referrals = '/c/referrals';
  static const myQr = '/c/my-qr';

  static String application(String ticketId) => '$applicationBase/${Uri.encodeComponent(ticketId)}';
  static String document(String credentialId) => '$documentBase/${Uri.encodeComponent(credentialId)}';

  /// Edit a document; [replace] opens it on choosing a new file.
  static String documentEdit(String credentialId, {bool replace = false}) =>
      Uri(path: '$documentBase/${Uri.encodeComponent(credentialId)}/edit', queryParameters: {if (replace) 'replace': '1'}).toString();
  static String slotOffer(String offerId) => '$slotOfferBase/${Uri.encodeComponent(offerId)}';
  static String offer(String offerId) => '$offerBase/${Uri.encodeComponent(offerId)}';
  static String candidateConversationOf(String conversationId) => '$candidateConversationBase/${Uri.encodeComponent(conversationId)}';

  /// A new message about an application (the screen asks for the text).
  static String compose({String? ticketId, String? jobTitle}) =>
      Uri(path: candidateCompose, queryParameters: {'ticketId': ?ticketId, 'job': ?jobTitle}).toString();

  /// A location deeper than a tab (a job board, a candidate card): opened on top of the current
  /// screen so Back returns to where the person came from.
  static bool isDetail(String location) {
    final uri = Uri.parse(location);
    final path = uri.path;
    // Adding an agency opens on top of the signed-in shell so Back returns to it.
    if (uri.queryParameters['add'] == '1' && path.startsWith('/auth/candidate')) return true;
    return path.startsWith('$jobBoardBase/') ||
        path.startsWith('$candidateCardBase/') ||
        path.startsWith('$scorecardBase/') ||
        path.startsWith('$conversationBase/') ||
        path.startsWith('$applicationBase/') ||
        path.startsWith('$slotOfferBase/') ||
        path.startsWith('$offerBase/') ||
        path.startsWith('$documentBase/') ||
        path.startsWith('$candidateConversationBase/') ||
        path == candidateCompose ||
        path == availability ||
        path == jobMatches ||
        path == referrals ||
        path == myQr ||
        path == scanBadgeBase ||
        path == captureCv ||
        path == candidateDevices ||
        path == devices ||
        path == approvals ||
        path == interviews;
  }
}
