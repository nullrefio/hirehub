# HireHub mobile app: app-store review access

Apple App Review and Google Play review need to sign in to both sides of the app (recruiter and candidate) without a mailbox
and without our staff. This page says what to put in the "App Review Information" (App Store Connect) and "App access"
(Play Console) forms, and how the server is configured so that it works. Plan reference: `MOBILE-APP-PLAN.md` section 8.

Everything here targets the **demo tenants** (fake `.example` data seeded by `Nullref.HireHub.MockData`). Review access must
never be switched on for a tenant with real data.

## 1. Recruiter (staff) sign-in: password account

Staff sign in to the app with email + password (`POST /api/v1/auth/staff/login`), so a plain password account is all a reviewer needs.

| Field | Value |
|---|---|
| Tenant | Cedar Grove Health (`cedar-grove-health`, the healthcare demo tenant) |
| Account | `luis.ferreira@cedargrove.example` (Talent Acquisition Partner, Recruiter role) |
| Password | `test123456` (the seeder default), **or the value you passed as `MockData:Password`, see below** |
| Why this account | Luis owns the tickets, interviews, messages, offers and approvals the recruiter screens show (Today, Pipeline, Candidates, Messages), so every screen has data. |
| Alternative | `helen.brooks@cedargrove.example` (HR Director, Admin) for an admin view; `anita.desai@cedargrove.example` (hiring manager). Same password. |

No seeder change was needed: the Cedar Grove profile (`MockData/Catalog/DemoTenants.cs`) already creates these logins through the
real services (password policy applies), and `luis` is the only active recruiter, so he is the assignee of all tickets.

**Use a private password on the server.** `test123456` is public (it is in the repo and `src/Nullref.HireHub.MockData/AGENTS.md`).
Before submitting the app, re-seed the server's demo tenants with another password so the reviewer account is not guessable:

```
rebuild-db.bat            # with the MockData__Password environment variable set for the harness, or --MockData:Password=<strong-password> on its command line
```

`MockData:Password` is read by `MockData.TestHarness/Program.cs` and replaces the default for every seeded staff login. It must satisfy the
password policy (10+ characters, a letter and a digit). Put the chosen value in the review notes and in your password manager, nowhere else.
Re-seeding purges and re-creates the demo tenants (dates are relative to the run, so re-seed shortly before each submission so that
"interviews today" and "offers awaiting approval" are populated).

Staff sign-in is rate limited (`staff-login`: 10/min/IP, lockout after 10 failed attempts per email in 15 minutes). Tell reviewers to type
carefully; a lockout clears after 15 minutes.

Biometric lock: the recruiter side asks about Face ID / fingerprint after sign-in. A reviewer can say "Not now"; the setting is under More.

## 2. Candidate sign-in: fixed review email and code

Candidates normally receive an email with a link and a 6-digit code. Reviewers cannot read it, so the demo tenant has a **review code**:
one fixed email address accepts one fixed code in the app's "enter the code" step.

Server configuration (all four must be set, all must match, and `DemoSite:CandidateLinksEnabled` must be true, which is what `DEMO_SITE=true` does):

| Setting | Env var in `deploy/.env` | Meaning |
|---|---|---|
| `DemoSite:CandidateLinksEnabled` | `DEMO_SITE=true` | the demo switch (also drives the demo staff and candidate links on the website) |
| `DemoSite:CandidateReviewTenantSlug` | `MOBILE_REVIEW_TENANT_SLUG=cedar-grove-health` | the only tenant where the code works |
| `DemoSite:CandidateReviewEmail` | `MOBILE_REVIEW_EMAIL=<a seeded Cedar Grove candidate>` | the address that may use the code |
| `DemoSite:CandidateReviewCode` | `MOBILE_REVIEW_CODE=<6 digits>` | the fixed code |

`deploy/docker-compose.yml` passes these to the `mobileapi` service (`DemoSite__CandidateReview*`). Leave them empty to switch the review path off
(the default). The check lives in `CandidateMobileAuthService.IsReviewCode` (constant-time compare; the normal 5-wrong-attempts rule and the
`candidate-auth` rate limit still apply).

**Choose the review email.** It must be an existing candidate of the demo tenant, otherwise the signed-in candidate has an empty home screen. Pick one
with live items so that the slot picker, offer and messages can be reviewed:

1. Sign in to the website demo as Luis (hirehub.cc/demo, Cedar Grove), open Candidates and find a candidate in an interview or offer stage
   with an **open self-scheduling offer** and/or an **extended offer** (search "Offer" or open Registered Nurse, Travel RN and Locum jobs).
2. Use that candidate's email as `MOBILE_REVIEW_EMAIL` and re-run `docker compose up -d mobileapi`.
3. Sign in once yourself in the app on a test device (Candidate, agency "Cedar Grove Health", the email, the code) and confirm the Home tab shows
   "Needs your attention" cards. If it does not, pick another candidate.

(The seeder generates candidate emails with a random but seeded draw, `RandomSeed` 20260926, so the same candidate stays the same between
re-seeds while the seed and the profile are unchanged; re-check after changing either.) Not verified against a real server here.

## 3. What to paste into the stores

**App Store Connect > App Review Information**
- Sign-in required: yes. User name `luis.ferreira@cedargrove.example`, password as above.
- Notes: see `store/ios/review-notes.md` in the app folder (it is the text for this box, including the candidate steps).

**Play Console > App content > App access**
- "All or some functionality is restricted": add the two instruction sets from `store/play/review-access.md`.

Both files use placeholders (`<REVIEW_PASSWORD>`, `<REVIEW_CANDIDATE_EMAIL>`, `<REVIEW_CODE>`): replace them with the real values at submission time; do not commit the real values.

## 4. Things reviewers commonly trip over

- Push notifications: the demo server needs `FIREBASE_SERVICE_ACCOUNT_JSON` to send pushes; without it nothing is sent but the app works. Reviewers do not need push.
- Apple 5.1.1(v): candidates can delete their data in the app (Profile > Request data deletion). Staff accounts are created by an administrator, not in the app.
- The app needs `mobile.hirehub.cc` (DNS, nginx, TLS) and `hirehub.cc/.well-known/` files in place; see `deploy/README-shared-server.md` and `src/Nullref.HireHub.Mobile/docs/RELEASE.md`.
- Demo data ages: re-seed (`rebuild-db.bat`) shortly before submitting.
