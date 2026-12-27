# App Store Connect: App Privacy ("nutrition label") answers

Based on v1 behaviour: no tracking, no ads, no analytics or crash-reporting SDK. Push delivery runs through APNs and Firebase Cloud Messaging
(service providers; the token is a device identifier). The credential wallet (M13) adds document capture and upload: apply the 'Credential wallet (M13)' section at the end in App Store Connect.

**Do you or your third-party partners collect data from this app?** Yes.
**Do you use data for tracking (linking with other companies' data for advertising / sharing with data brokers)?** **No.** (So no App Tracking Transparency prompt and no `NSUserTrackingUsageDescription`.)

All of the data below is **linked to the user's identity** (it belongs to their account), **not used for tracking**, and used for **App Functionality** only.

| Data type | Collected | Linked to user | Used for tracking | Purpose |
|---|---|---|---|---|
| Contact info: Name | Yes | Yes | No | App Functionality |
| Contact info: Email address | Yes | Yes | No | App Functionality |
| Contact info: Phone number | Yes (optional, candidates) | Yes | No | App Functionality |
| User content: Other user content (notes, contact log, scorecards, offer and interview responses) | Yes | Yes | No | App Functionality |
| User content: Customer support / emails or text messages (in-app messages) | Yes | Yes | No | App Functionality |
| Identifiers: User ID | Yes | Yes | No | App Functionality |
| Identifiers: Device ID (installation id, push token) | Yes | Yes | No | App Functionality |

Not collected: Health and fitness, Financial info (offer compensation is shown to the candidate, not collected from them), Location, Sensitive info, Contacts,
Browsing history, Search history, Purchases, Usage data, Diagnostics, Photos or videos, Audio (voice notes are recognised on the device; the audio is never stored or sent, see M16 below), Gameplay content.

Related Info.plist entries: `NSFaceIDUsageDescription` (Face ID lock), `NSCameraUsageDescription` and `NSPhotoLibraryUsageDescription` (credential wallet capture). `NSMicrophoneUsageDescription` and `NSSpeechRecognitionUsageDescription` (recruiter voice notes, M16). No location or contacts strings.
Privacy manifest: the Flutter plugins in use ship their own `PrivacyInfo.xcprivacy`; run the "Privacy Report" in Xcode on the archive before submitting.

## Credential wallet (M13)
Candidates can upload licences, certifications and health records (photo, scan or PDF). Change the answers above once the wallet ships:
- Add **User content: Photos or Videos** (collected, linked to the user, not tracking, App Functionality): the document photos.
- Add **Health and fitness: Health** (linked, not tracking, App Functionality) because the seeded document types include immunisation records.
- The camera and photo-library prompts only appear when the person taps the matching option; the camera is never started in the background.
- Remove "Photos or videos" and "Health and fitness" from the Not collected list above.

## Badge scan (M18)
Recruiters can scan a candidate's QR or a conference badge with the camera (`NSCameraUsageDescription`, already present). The camera image is processed on the phone and never stored or sent; only the text of the QR (a short opaque code, or the name, email and phone of a contact card the recruiter then reviews and saves) is used. A candidate's "My QR" shows a 24 hour code that holds no personal data. No new data types: **Contact Info** (name, email, phone) is already declared for candidate records, and Photos or Videos are not collected by the scanner.

## Voice notes (M16)
Recruiters can dictate a note. Dictation uses the system speech recogniser asked to work on the device; the app never records, stores or uploads audio, and only the text the recruiter saves is sent (it is part of **User content: Other user content**, already declared). So **Audio data is not collected**; leave "Audio" unticked. The microphone and speech-recognition prompts appear only when the recruiter first taps the mic in the note sheet; declining them leaves typing available.
