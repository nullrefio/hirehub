# HireHub mobile app (`hirehub_mobile`)

Flutter app for both sides of HireHub: **recruiters** (staff) and **healthcare candidates**, in one binary
(MOBILE-APP-PLAN.md). Application id `cc.hirehub.app`, display name **HireHub**. Pub-only: it is not in the `.slnx`.
Talks to `Nullref.HireHub.MobileApi` (`openapi-v1.json` is the contract for the hand-written models).

## Run

```
flutter pub get
flutter run     # debug builds find the local MobileApi: 10.0.2.2:56194 on an Android emulator, localhost:56194 elsewhere
flutter test && flutter analyze
```
In release builds `API_BASE_URL` defaults to `https://mobile.hirehub.cc/api/v1`; `--dart-define=API_BASE_URL=...` overrides it in any build.
A real Android device needs `adb reverse tcp:56194 tcp:56194` (the emulator does not).

  ```
  adb reverse tcp:56194 tcp:56194
  adb reverse tcp:56186 tcp:56186
  adb reverse tcp:56190 tcp:56190
    ```

## Demo login

While HireHub is a demo the app skips the typed sign-in screens: nobody needs to know an email or password.

* **Flag**: `AppConfigDefaults.demoLogin` (`lib/app/config.dart`), `--dart-define=DEMO_LOGIN=false` turns it off. It is **on by
  default**. Off restores the real `StaffSignInScreen` and the agency search (email link and code); the demo routes then redirect
  to them. `flutter run --dart-define=DEMO_LOGIN=false`, and the same define for `flutter build`.
* **Recruiter**: Welcome > "I'm a recruiter" lists the demo people by agency (recruiters first) with role and job title. One tap
  calls `SessionService.signInStaff` with that person's seeded email and the demo password, held in code in
  `lib/core/demo/demo_catalog.dart` and never shown. That file is a hand copy of `Nullref.HireHub.MockData/Catalog/DemoTenants.cs`
  (Brightwater Analytics, Cedar Grove Health; deactivated users left out); `test/demo_catalog_test.dart` parses the C# file and
  fails when they drift. The biometric "Lock HireHub?" offer is switched off for demo sign-ins.
* **Candidate**: Welcome > "I'm a healthcare professional" lists the two demo agencies (slugs `brightwater-analytics`,
  `cedar-grove-health`), then the sample candidates the server returns (`GET auth/candidate/demo-accounts?tenantSlug=`), and a tap
  signs in with `POST auth/candidate/demo-login` (`SessionService.signInCandidateDemo`, same response as the code verification).
  "Add another agency" uses the same lists and keeps the current agency signed in. A 404 shows "Demo sign-in is not enabled on this
  server".
* **Routes**: `/auth/staff/demo`, `/auth/candidate/demo` (`?add=1`), `/auth/candidate/demo/accounts`; the redirect guard maps
  the real entries to them (and back) by the flag, so every "sign in" link keeps working. Sign-out lands on Welcome, which opens the lists.
* **Server needs**: `DemoSite:CandidateLinksEnabled=true` on the MobileApi host (candidate demo endpoints), and the MockData seeded
  with its default password `test123456` (`MockDataSeederOptions.Password`), otherwise the recruiter list shows "Demo data not seeded
  on this server".
* Tests build the app with `AppDependencies(demoLogin: ...)` / `buildRouter(demo: ...)` / `appRedirect(..., demo: ...)`; the shared
  `Harness` defaults it to false so older flow tests keep the real screens; `test/demo_login_test.dart` covers the demo flow.

## Structure (`lib/`)

```
app/            router (two StatefulShellRoute.indexedStack shells + redirect guard), theme (tokens), config
core/           api (ApiClient: bearer, single in-flight refresh, 401 -> refresh once -> retry), session, push,
                deeplink, models, services, storage, security, version, widgets
recruiter/      only imported by app/ routing; never imports candidate/
candidate/      never imports recruiter/   (test/import_boundary_test.dart enforces both)
shared_screens/ welcome, sign-in flows, lock, inbox, settings, update-required
```

## Branding

Tokens come from the website (`Nullref.HireHub.Website/src/styles.scss` + the marketing layer of `styles/_marketing.scss`):
brand violet `#6252F0`, mint `#3EE0A1`, amber `#FFB547`, ink `#0B0D12`; Bricolage Grotesque (display), Geist (body),
Geist Mono (labels) through `google_fonts`; radii 10/12/18. `lib/app/theme/` holds `AppTokens` (semantic colours, light and
dark, a `ThemeExtension`), `AppTheme` (Material 3 `ThemeData` from the tokens) and status/stage tones. Theme mode is
system by default with an override in More/Profile. The logo is the website's `public/brand/hirehub-mark.svg`
(`assets/brand/`). Icons and splash are generated: `dart run flutter_launcher_icons` and `dart run flutter_native_splash:create`
(sources in `assets/icon/`, produced from the logo geometry; adaptive Android icon with foreground/background/monochrome).
Note: success text is `#07795A` (website `#08885B`) so chip text reaches 4.5:1.

## Release, store assets and branding checks

`docs/RELEASE.md` (signing with `android/key.properties`, versioning, Play internal track, TestFlight, Firebase, assetlinks/AASA), `store/` (listing copy, data-safety and nutrition-label answers, generated images), `tool/generate_brand_assets.py`, and the guard tests `test/branding_test.dart` and `test/security_hygiene_test.dart`. Reviewer sign-in: `documentation/mobile-app-review.md` in the repo root.

## Sessions and security

* At most one staff session and one candidate session **per agency** per device (M19); `SessionService` is the only auth
  source. Persisted in secure storage: refresh tokens, device id, remembered side, each candidate agency's slug, name and
  email (to show in the UI) and which agency is active, a few settings. Access tokens and profiles stay in memory.
  Candidate sessions are stored as one JSON list under `candidate_sessions` (plus `active_candidate`); a device that still has
  the single-session keys (`candidate_refresh`, `candidate_meta`) is migrated on the first start (new key written first, old
  keys removed after), so nobody is signed out by the update.
* Several agencies (M19, MOBILE-APP-PLAN.md 3.5): `SessionService.candidate` is the active agency's session and
  `candidateSessions` all of them. Each agency has its own refresh token with one in-flight refresh per agency; a rejected
  refresh (or a refused request) removes only that agency and another takes over, a network failure changes nothing.
  `callAsCandidate(slug, ...)` runs a call with a specific agency's token (device registration, unread counts) without
  switching. `switchCandidateAgency(slug)` changes the active agency; the app then returns to that agency's Home and the five
  tab roots are keyed by the active agency (`AgencyScope`), so nothing of the previous agency stays on screen. UI: the agency
  pill at the top of Home (`AgencySwitcherChip`, unread dot when another agency has unread messages) opens the switch sheet
  with "Add another agency"; Profile has an Agencies group (per-agency menu to sign out of just that one) and, with several
  agencies, "Sign out of {agency}" and "Sign out of all agencies". Add flow: `/auth/candidate/agency?add=1` (the same agency,
  email and check-email screens, `add=1` carried through, opened above the shell so Back returns to it). Push: the device is
  registered with every agency (each keeps its own device registration), a push's `tenantSlug` rides on the route
  (`routeWithTenant`, `?tenant=slug`), and a tap for another agency asks "Switch to {agency}?" first. Staff side stays single-session.
* Recruiter side: biometric gate (`local_auth`) on launch and after 5 minutes in the background (default on, setting in More);
  `FLAG_SECURE` on Android while the recruiter side is active (`MainActivity.kt`, channel `cc.hirehub.app/privacy`), blur cover
  on iOS when the app is inactive.
* Min version gate: `GET meta/app-config` `minSupportedVersion`; a lower installed version shows a blocking update screen.

## Deep links

`https://hirehub.cc/careers/{slug}/my/verify#token=...` (signs the candidate in; for a candidate already in another agency it
adds this one and makes it active) and `https://hirehub.cc/app/{slug}` (agency prefill; for an agency the phone is already
signed in to it offers to switch, for a new one it opens the add-agency sign-in without signing out), plus `hirehub://...`. Android intent filters are in `AndroidManifest.xml`; iOS uses `Runner/Runner.entitlements`
(`applinks:hirehub.cc`). The server side files are in `Nullref.HireHub.Website/public/.well-known/` and contain placeholders:

* `apple-app-site-association`: replace `REPLACE_WITH_APPLE_TEAM_ID`.
* `assetlinks.json`: replace the SHA-256 with the release signing certificate (and the Play app-signing certificate).

See `deploy/README-shared-server.md` for the nginx note (JSON content type, no redirect).

## Push (Firebase) setup: manual, not in the repo

Without it the app runs normally: `PushService` catches the failed `Firebase.initializeApp()`, and the device is still registered
with `PUT devices/current` without a token. To enable push:

1. Create a Firebase project; add an Android app `cc.hirehub.app` and an iOS app `cc.hirehub.app`.
2. Android: put `google-services.json` in `android/app/`, add the `com.google.gms.google-services` plugin to
   `android/settings.gradle.kts` and `android/app/build.gradle.kts` (plugin version per the Firebase docs).
3. iOS: add `GoogleService-Info.plist` to `ios/Runner` (Xcode target membership), upload an APNs auth key to Firebase, enable the
   Push Notifications and Associated Domains capabilities for the App ID, set the iOS deployment target to 15.0 in the Podfile.
4. Server: set `FIREBASE_SERVICE_ACCOUNT_JSON` (see `deploy/`), already consumed by the RestApi push dispatcher.
   (Optionally run `flutterfire configure` and pass options to `Firebase.initializeApp` instead of the native files.)

## Credential wallet (M13, `lib/candidate`)

Documents tab (Home / Applications / Documents / Messages / Profile; hidden only when `GET meta/app-config` says
`features.CredentialWallet` is `false`). Add flow: type (searchable, from `candidate/credential-types`) -> capture -> details
(number, issuing state, issue and expiry dates as the type requires) -> upload with progress.

* Capture is behind `DocumentCapture` (`services/document_capture.dart`): ML Kit document scanner on Android only
  (`google_mlkit_document_scanner`), `image_picker` for camera and photo library, `file_picker` for PDFs and images. Web and
  tests get library and file only; a platform failure becomes a message, never a crash.
* `DocumentPreparer` (`core/documents/document_files.dart`): a photo becomes a JPEG (long edge 1600 px, quality 80, EXIF orientation
  baked in), several pages become one PDF (`pdf` package), a PDF or HEIC goes as it is, anything over 15 MB or not PDF/JPEG/PNG/HEIC
  (by magic bytes) is refused before upload. Work runs in a `BackgroundRunner` (`compute`; tests pass an inline one).
* Upload is `ApiClient.postForm/putForm` (`core/api/form_payload.dart`): the multipart body is built in memory and streamed in
  32 KB chunks through `ProgressRequest`, so the progress bar is the real upload pace; the same bytes are resent after a 401 refresh.
* Files are only ever fetched from `candidate/credentials/{id}/file` with the bearer token and kept in memory: images open in an
  in-app zoom viewer, PDFs and other types go to the share sheet (`DocumentViewer`). Nothing is written to disk.
* iOS needs `NSCameraUsageDescription` and `NSPhotoLibraryUsageDescription` (in `Info.plist`); Android needs no extra permission.
* Voice notes (M16): `speech_to_text` (`lib/core/speech/speech_engine.dart`, `SpeechEngine` interface with a `PlatformSpeechEngine`; tests use `FakeSpeechEngine`). Android declares `RECORD_AUDIO` and the `RecognitionService` query; iOS has `NSMicrophoneUsageDescription` and `NSSpeechRecognitionUsageDescription`. Recognition is requested on the device only; audio is never stored or sent, only the saved text, as a `CandidateNote` of kind VoiceNote (`POST recruiter/candidates/{id}/notes` with `kind`). Unavailable, denied or web: the sheet explains and the person types. The mic is in the quick-note sheet (candidate card, pipeline card, Today).
* Badge scan at events (M18): the candidate's Profile has **My QR** (`/c/my-qr`, `qr_flutter`): `POST candidate/qr` returns an opaque 12-character code (A-Z and 2-7, valid 24 hours, the same one while it has more than an hour left; the screen asks again before it expires) and the QR encodes `https://hirehub.cc/app/badge/{code}` (`hirehub://badge/{code}` and the bare code are read too). The code holds no name, email or id: the recruiter's `POST recruiter/candidates/scan {code}` (needs `ViewCandidates`, answers 404 for an unknown, expired or other agency's code, limited to 60 a minute per address) resolves it to the candidate of that agency, or to the email only when the person is not a candidate yet. The recruiter's **Scan badge** (`/r/scan-badge`, the QR icon next to Capture CV on the Candidates tab, `mobile_scanner`, QR only) also reads conference-badge contact cards on the phone: a vCard, a MECARD, a `mailto:` link or a plain email address. A match by email (candidate search, the same visibility as the tab) opens the candidate card; otherwise the Capture CV review form opens prefilled (name, email, phone, no document, so the candidate is created without a resume) and saving shows the usual 409 duplicate answer. The payload scheme lives in `lib/core/badge/badge_payload.dart` (documented at the top of the file); the camera is behind `BadgeScanner` (`PlatformBadgeScanner`; tests use `FakeBadgeScanner`). The camera permission is asked by the plugin the first time Scan badge opens (Android merges `CAMERA` from the plugin; iOS `NSCameraUsageDescription` exists since M13); a refusal or a device without a camera shows a notice and the same lookup works by typing the code or an email. A `https://hirehub.cc/app/badge/{code}` link opened on a recruiter's phone opens Scan badge with the code looked up. Feature flag `BadgeScan` (`Mobile:Features`, default on).
* Notifications: `DocumentReviewed` and `DocumentExpiring` open `/c/documents[/{id}]`; the recruiter Today screen shows a
  "Documents expiring" card from `recruiter/today.credentialsExpiring` (absent on older servers = no card).

## Tests

`flutter test` runs unit tests (ApiClient refresh, SessionService, router redirect guard, deep-link parsing and notification
routing, models, push registration, version gate, theme tokens, import boundary) and widget tests (welcome, recruiter and
candidate sign-in flows, deep-link verify, switching sides). Fonts are not downloaded in tests (`AppFonts.useGoogleFonts = false`).

## Availability and job checklist (M14)

* **Availability & preferences** (Profile > Work, `/c/availability`, hidden only when `features.Availability` is `false`): dates the
  candidate can work (range picker, up to 10, the server merges overlaps), preferred states, specialties, shift, travel, assignment
  length, lowest pay with its period, notes. Checked on the phone first (weeks 1-104, shortest <= longest, pay needs a period), the
  server's coded 422 text is shown with Retry. Saving counts as confirming. "Still accurate" restarts the 30-day clock without
  sending answers (disabled while there are unsaved edits).
* **Home** shows "Is this still right?" when `candidate/home.availability.isStale` (one tap Still accurate, or Update). A reminder
  push of type `AvailabilityCheck` opens the screen (`/candidate/availability`).
* **Application checklist** (`CredentialChecklistCard` in `core/widgets`, shared with the recruiter card): "N of M done" where M
  counts required items only and an item is done when its best document is Submitted or Verified and not expired; nice-to-have items
  are listed, not counted. Tapping a missing, rejected or expired item opens the add flow already on that type
  (`/c/documents/new?type=<id>`); a document on file opens it. Rows are not tappable when the wallet feature is off.
* **Recruiter candidate card**: an Availability section (dates, one-line summary, Last confirmed, "Needs a refresh" when stale) and a
  Credentials section with a read-only checklist per open application.

## Job matches and event CV capture (M15)

* **Job matches** (candidate, `features.JobMatches`): Home shows "Assignments that match you" (the three best, See all) from
  `GET candidate/job-matches`; a candidate without availability gets a "Get matched to assignments" card instead, and nothing shows
  when there are no matches or the call fails (Home never breaks on it). The full list is `/c/job-matches` (Applications tab
  header link "Job matches", or Home See all): cards with pay, start, length and the server's "why it matches" tags, 25 a page,
  empty states that point to Availability & preferences. A card opens a details sheet; **I'm interested** asks to confirm, then
  `POST candidate/jobs/{id}/interest` (idempotent: a repeat or a 409 reads "You already applied"; 422 `resume_required` and
  `questions_required` explain what to do; 404 drops the job). The weekly digest push (type `JobMatches`) opens `/c/job-matches`.
  The bottom bar stays at five tabs.
* **Capture CV** (recruiter, `features.EventCapture`, needs `EditCandidates`): action on the Candidates tab (`/r/capture-cv`). Scan
  (Android), photo, library or a PDF -> `DocumentPreparer.prepareCv` makes one PDF (the parsing engine reads PDF/DOC/DOCX, no
  images; 10 MB) -> `POST recruiter/candidates/capture` returns the draft -> review form (names required, email checked, specialty,
  optional job and "where you met" note) -> `POST .../capture/confirm`. A duplicate email (from the draft or a 409
  `duplicate_candidate`) asks "Use this candidate" (repeats with `existingCandidateId`; their details are not changed) or lets the
  recruiter change the email. The capture and compression code now lives in `core/documents` (moved from `candidate/services`) and
  `CapturedPagesStrip` in `core/widgets`, so both sides share it without crossing the import boundary. `ApiException` now carries
  the problem `code` and the other problem members (`extra`).
* Tests: `job_matches_test.dart` (22), `capture_cv_test.dart` (18); goldens `test/tools/match_shots_test.dart` (light and dark).

