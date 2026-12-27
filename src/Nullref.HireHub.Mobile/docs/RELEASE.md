# Releasing the HireHub app

Application id / bundle id: **`cc.hirehub.app`** (Android `applicationId`, iOS `PRODUCT_BUNDLE_IDENTIFIER`, Kotlin package, Firebase apps).
Display name **HireHub**. Backend: `https://mobile.hirehub.cc/api/v1` (compiled-in default; override with `--dart-define=API_BASE_URL=...`).
Store listing copy and images: `../store/`. Review sign-in: `../../../documentation/mobile-app-review.md`.

## 0. One-time prerequisites (accounts and server)

| What | Where |
|---|---|
| Google Play Console account ($25 once), app created with package `cc.hirehub.app`, **Play App Signing** enabled | play.google.com/console |
| Apple Developer Program ($99/yr), App ID `cc.hirehub.app` with capabilities **Push Notifications** and **Associated Domains**, app record in App Store Connect (SKU `hirehub-mobile`) | developer.apple.com, appstoreconnect.apple.com |
| Firebase project with an Android app and an iOS app, both `cc.hirehub.app` | console.firebase.google.com |
| `mobile.hirehub.cc` (DNS A record, nginx block, TLS) and the MobileApi container | `deploy/README-shared-server.md` |
| Privacy policy published: https://hirehub.cc/privacy-app (the text is a DRAFT until the owner or counsel finalises it) | Website `legal.config.ts` |
| Demo tenants seeded on the server and review sign-in configured | `documentation/mobile-app-review.md` |

## 1. Versioning

`pubspec.yaml` is the single source: `version: MAJOR.MINOR.PATCH+BUILD`.

* Android `versionName` = `MAJOR.MINOR.PATCH`, `versionCode` = `BUILD` (Flutter's Gradle plugin reads both from pubspec).
* iOS `CFBundleShortVersionString` = `MAJOR.MINOR.PATCH`, `CFBundleVersion` = `BUILD`.
* **BUILD only ever goes up** and is shared by both stores (Play rejects a reused versionCode; TestFlight rejects a reused build for the same version).
  Increase it for every upload, even a re-upload of the same version. Release `1.0.0` starts at `1.0.0+1`; a hotfix is `1.0.1+7`.
* `Mobile:MinSupportedVersion` (`MOBILE_MIN_APP_VERSION` in `deploy/.env`) is the server's kill switch: older builds show the "Please update" screen
  (`updateUrl` in `lib/app/config.dart` is `https://hirehub.cc/app`). Raise it only after the new version is live in both stores.
* Tag releases `mobile-v1.0.0+1` in git.

## 2. Android

### 2.1 Upload key (once)

```
keytool -genkeypair -v -storetype JKS -keyalg RSA -keysize 2048 -validity 10000 \
        -alias upload -keystore hirehub-upload.jks
cp android/key.properties.example android/key.properties     # then edit: storeFile (absolute path), passwords, alias
```
`android/key.properties`, `*.jks` and `*.keystore` are **git-ignored**; keep the keystore and passwords in the team password manager (and a second backup).
`android/app/build.gradle.kts` signs the `release` build with it; without `key.properties` the release build falls back to the debug key, which Play rejects, so
CI smoke builds still work but can never be uploaded by mistake. This is the *upload* key: with Play App Signing, Google holds the real app-signing key and
you can reset a lost upload key through Play support.

### 2.2 Build and upload (internal testing track)

```
flutter pub get
flutter test                      # run file by file if the machine is small
flutter build appbundle --release # build/app/outputs/bundle/release/app-release.aab
# add: --dart-define=API_BASE_URL=https://mobile.hirehub.cc/api/v1   (not needed, it is the default)
```
1. Play Console > Testing > **Internal testing** > Create new release > upload the `.aab` > release notes > Save > Review > Roll out.
2. Testers > create an email list (up to 100) and copy the opt-in link to the testers.
3. Complete once, before production: Store listing (`../store/play/`), **Data safety** (`../store/play/data-safety.md`), Content rating
   (`../store/play/content-rating.md`), Target audience 18+, App access (`../store/play/review-access.md`), Privacy policy URL, Ads: none.
4. Promote Internal > Closed/Open > **Production** when the checks in section 4 pass. New personal developer accounts must run a closed test with 12+ testers for 14 days
   before production access (Google policy at the time of writing; check the console).

### 2.3 Firebase (push) on Android

1. Firebase console > Project settings > Android app `cc.hirehub.app`; add the **SHA-1 and SHA-256 of both the upload key and the Play app-signing key** (Play Console > Setup > App signing).
2. Download `google-services.json` into `android/app/` (do not commit it if the repo is public; it contains no secrets but identifies the project).
3. Add the Google services Gradle plugin (versions per the Firebase docs):
   `android/settings.gradle.kts` plugins block: `id("com.google.gms.google-services") version "<latest>" apply false`;
   `android/app/build.gradle.kts` plugins block: `id("com.google.gms.google-services")`.
4. Server: set `FIREBASE_SERVICE_ACCOUNT_JSON` (one line) in `deploy/.env`, restart `api`. The RestApi `PushDispatchBackgroundService` sends the pushes.
Without these files the app still runs: push initialisation fails quietly and the device registers without a token.
Notification look: small icon `drawable/ic_stat_hirehub` (white on transparent) and accent `@color/notification_accent` (brand violet) are declared as FCM defaults in `AndroidManifest.xml`.

### 2.4 App Links (`assetlinks.json`)

`src/Nullref.HireHub.Website/public/.well-known/assetlinks.json` is a **placeholder**. Replace `REPLACE_WITH_RELEASE_SIGNING_CERT_SHA256` with the SHA-256 fingerprints
(colon-separated, upper case) of: the **Play app-signing certificate** (Play Console > Setup > App signing), the upload certificate
(`keytool -list -v -keystore hirehub-upload.jks -alias upload`) if you side-load release builds, and optionally the debug key for development.
Deploy the website; the file must be served as `application/json` at `https://hirehub.cc/.well-known/assetlinks.json` with **no redirect**.
Verify: `https://digitalassetlinks.googleapis.com/v1/statements:list?source.web.site=https://hirehub.cc&relation=delegate_permission/common.handle_all_urls`
and on a device `adb shell pm get-app-links cc.hirehub.app` (state `verified`).

## 3. iOS (needs a Mac with Xcode)

### 3.1 Signing and capabilities (once)
1. `open ios/Runner.xcworkspace`; Runner target > Signing & Capabilities: select the Team, keep "Automatically manage signing", bundle id `cc.hirehub.app`.
2. Capabilities present in `Runner.entitlements`: **Associated Domains** (`applinks:hirehub.cc`) and **Push Notifications** (`aps-environment`; Xcode switches it to `production` for distribution builds).
   Add **Background Modes > Remote notifications** (already in `Info.plist` as `UIBackgroundModes`).
3. `Info.plist` already contains `ITSAppUsesNonExemptEncryption = false` (HTTPS only) and the Face ID usage string.
4. Deployment target is 15.0. If a Podfile is generated by `flutter build ios`, keep `platform :ios, '15.0'`.

### 3.2 Firebase (push) on iOS
1. Apple Developer > Keys > create an **APNs Auth Key** (.p8); note Key ID and Team ID. Firebase console > Project settings > Cloud Messaging > Apple app > upload the key.
2. Download `GoogleService-Info.plist`; drag it into `ios/Runner` in Xcode with the Runner target ticked.
3. (Optionally `flutterfire configure` and pass options to `Firebase.initializeApp` instead of native files.)

### 3.3 Build and TestFlight
```
flutter pub get
flutter build ipa --release        # build/ios/ipa/*.ipa  (or Xcode: Product > Archive > Distribute App > App Store Connect)
# upload: Transporter app, or:  xcrun altool --upload-app -f build/ios/ipa/hirehub_mobile.ipa -t ios -u <apple-id> -p <app-specific-password>
```
1. App Store Connect > TestFlight: wait for processing; answer the export-compliance question (already declared exempt in `Info.plist`).
2. Internal testing: add App Store Connect users to a group; the build is available at once. External testing needs Beta App Review (first build) with the review notes of `../store/ios/review-notes.md`.
3. Before submitting for review: App Privacy answers (`../store/ios/privacy-nutrition-label.md`), listing text (`../store/ios/listing.md`), screenshots (`../store/ios/screenshots-6.7in/`, add 6.5" or iPad sets if the console asks), age rating, review notes and the **demo account**, privacy policy URL.

### 3.4 Universal Links (AASA)
`src/Nullref.HireHub.Website/public/.well-known/apple-app-site-association` is a **placeholder**: replace `REPLACE_WITH_APPLE_TEAM_ID` with the 10-character Team ID
(Apple Developer > Membership). Served as `application/json`, no redirect, no `.json` extension, at `https://hirehub.cc/.well-known/apple-app-site-association`
(nginx note in `deploy/README-shared-server.md`). Verify with Apple's CDN: `curl https://app-site-association.cdn-apple.com/a/v1/hirehub.cc` (can lag a day) and by tapping a link in Notes on a device with the build installed.

## 4. Pre-release checklist
- [ ] `flutter analyze` clean; `flutter test` green (run test files one by one on a small machine).
- [ ] `pubspec.yaml` BUILD number increased; `Mobile:MinSupportedVersion` NOT raised yet.
- [ ] `mobile.hirehub.cc/api/v1/ping` and `/meta/app-config` answer over HTTPS; JWT keys on the server are the production ones.
- [ ] Release build installs from the internal track and: staff sign-in, candidate review-code sign-in, a push arrives with the brand icon, an app link opens the app.
- [ ] Recruiter side: biometric prompt works; recents thumbnail is blank (FLAG_SECURE) / blurred (iOS app switcher).
- [ ] `assetlinks.json` and AASA contain real fingerprints / Team ID; privacy page live; data safety and nutrition label match `store/`.
- [ ] Demo tenants re-seeded shortly before the review submission; review credentials in the store forms.
- [ ] Git tag `mobile-vX.Y.Z+N`.

## 5. Branding assets (regenerate, do not hand edit)
| Asset | Source | Command |
|---|---|---|
| Launcher icons (Android adaptive + monochrome, iOS) | `assets/icon/app_icon*.png` | `dart run flutter_launcher_icons` |
| Native splash (Android 12, iOS) | `assets/icon/splash_logo.png`, colours in `pubspec.yaml` | `dart run flutter_native_splash:create` |
| Notification small icon | logo geometry in `tool/generate_brand_assets.py` | `python3 tool/generate_brand_assets.py notification` |
| Store icon, feature graphic, screenshots | same script | `python3 tool/generate_brand_assets.py store` |

`test/branding_test.dart` fails if a Flutter default icon, name or colour comes back; `test/security_hygiene_test.dart` guards cleartext traffic, logging and storage.
