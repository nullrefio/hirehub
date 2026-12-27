# Google Play: Data safety answers

Based on what the app does in v1 (MOBILE-APP-PLAN phase 1): no analytics, no ads, no crash-reporting SDK, no camera, location, contacts or
photo access. Firebase Cloud Messaging is used only to deliver notifications (a service provider acting on our behalf, which Play does not count
as "sharing"). The credential wallet (M13) now collects Files and docs, Photos and health-adjacent record data: see the rows marked M13 below.

## Overview questions
| Question | Answer |
|---|---|
| Does your app collect or share any of the required user data types? | Yes |
| Is all of the user data collected by your app encrypted in transit? | Yes (HTTPS only, cleartext traffic disabled) |
| Do you provide a way for users to request that their data be deleted? | Yes: candidates in the app (Profile > Request data deletion) and by email; staff through their administrator. URL: https://hirehub.cc/privacy-app |

## Data types

"Collected" = leaves the device to our servers. "Shared" = transferred to a third party other than a service provider processing for us: **none**.
All collection is required for the app to work (not optional) unless noted, and the purpose is **App functionality** (plus **Account management** where noted). Nothing is used for advertising, marketing, analytics or personalisation.

| Category | Data type | Collected | Shared | Optional | Purposes |
|---|---|---|---|---|---|
| Personal info | Name | Yes (staff and candidate profile as entered by the employer or the candidate) | No | No | App functionality, Account management |
| Personal info | Email address | Yes (sign-in identifier) | No | No | App functionality, Account management |
| Personal info | Phone number | Yes (candidate phone number, editable in Profile; shown to recruiters) | No | Yes | App functionality |
| Personal info | User IDs | Yes (account and session identifiers) | No | No | App functionality, Account management |
| Messages | Emails / SMS or MMS / Other in-app messages | Yes (in-app recruiter and candidate messages) | No | No | App functionality |
| App activity | Other user-generated content | Yes (recruiter notes, contact log entries, scorecards, offer and slot responses) | No | No | App functionality |
| Files and docs | Files and docs | Yes (M13: credential files, a PDF or image of a licence, certification or health record, uploaded by the candidate; resumes are still only viewed) | No | Yes (the wallet is optional) | App functionality |
| Photos and videos | Photos | Yes (M13: a photo taken or chosen to add a document; compressed on the device before upload) | No | Yes | App functionality |
| Health and fitness | Health info | Yes (M13: when the candidate uploads a vaccination or immunisation record) | No | Yes | App functionality |
| Device or other IDs | Device or other IDs | Yes (random installation id, push token) | No | Push token is optional (needs notification permission) | App functionality |
| App info and performance | Crash logs, Diagnostics | No | No | n/a | n/a |
| Audio | Voice or sound recordings | No (M16: recruiter voice notes are recognised on the device and the audio is never stored or sent; only the typed or dictated text the recruiter saves is collected, under Other user-generated content above) | No | n/a | n/a |
| Location, Contacts, Calendar, Financial info, Web browsing | | No | No | n/a | n/a |

Notes for the console:
- Camera (M18): `CAMERA` (merged from the `mobile_scanner` plugin, `uses-feature` not required) is used by the recruiter's Scan badge to read QR codes on the phone; no image is stored or sent, only the text of the code (an opaque code for a candidate's "My QR", or a contact card's name, email and phone that the recruiter reviews and saves, under the candidate data already declared). Photos or videos stay not collected.
- Microphone (M16): `RECORD_AUDIO` is declared only for dictating a recruiter note. Speech is recognised on the device (`onDevice` request, no audio buffers kept or uploaded), so do not tick Voice or sound recordings; the transcript the recruiter saves is the note (kind VoiceNote). If the device has no on-device recogniser, dictation is simply unavailable and the person types.
- "Financial info": offers show a compensation figure that the employer entered. It is displayed, not collected from the user, so do not tick Financial info.
- "Employment" is not a Play data type; recruiter and candidate hiring records fall under "Other user-generated content" and "Messages".
- Data is processed on behalf of the customer (the employer or agency). Say so under "Data deletion": deletion requests are actioned by the customer's staff.

## Security practices
- Data encrypted in transit: Yes.
- You can request that data be deleted: Yes.
- Committed to follow the Play Families Policy: not applicable (not designed for children).
- Independent security review: No.
