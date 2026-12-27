# AGENTS.md

## What this is

The demo/mock data seeder for HireHub: a class library (no `Main`, no appsettings) whose one entry
point, `MockDataSeeder.Seed(MockDataSeederOptions, ILoggerFactory)`, creates realistic demo tenants
in a **real Postgres** database, with applications in every pipeline state and months of believable
history behind them. Its console host is the sibling `Nullref.HireHub.MockData.TestHarness`
(northwindtherapy's `MockData` / `MockData.TestHarness` split, CONVENTIONS.md §1).

Built 2026-09-26. Verified the same day: fresh Postgres 16 → `DataStorage.Migrations` → harness →
RestApi against the result, with ~1,650 API calls (every list/detail/analytics endpoint the Angular app uses,
every ticket's detail tabs) returning 0 errors, the Angular app rendering it, and the AuditEntry
hash chain re-verifying from the stored rows (0 mismatches).

## Why it drives Services.Core (and differs from northwindtherapy's MockData)

northwindtherapy's seeder writes `DbSet`s directly (`MockData ← DataStorage + Infrastructure`). That
can't work here: a HireHub tenant only exists once `TenantProvisioningService` has created its Postgres
schema, a same-named role and grants, run the tenant and demographic migrations, seeded
permissions/roles/pipeline, and created the company, admin user and admin-DB `UserMapping`. So this
project references **only `Services.Core`** (everything else comes in transitively) and every row is
written by the same feature service a real HTTP request uses. Every business rule fires: PasswordPolicy,
outcome-reason rules on Rejected moves, WasSkipped transitions, offer state machine and separation of
duties, interview-participant grants, confidential-job visibility, hash-chained audit. The only raw SQL
is `TenantPurger` (dropping demo schemas/roles).

## The simulated clock (read this before changing anything)

Services.Core has no clock abstraction: every domain timestamp (`TicketStageTransition.OccurredAt`,
`Ticket.CurrentStageEnteredAt`, `Offer.*At`, `ScorecardSubmission.SubmittedAt`, `JobEvent.OccurredAt`,
`AuditEntry.OccurredAt`, ...) is raw `DateTime.UtcNow`, and nearly every analytics report is keyed off
them. Seeding "now" gives empty or flat dashboards. So the seeder is a **discrete-event simulation**:

- `Simulation/Timeline` — every step (create job, apply, move stage, schedule interview, submit
  scorecard, extend offer, ...) is scheduled up front at a simulated instant, then run in **global time
  order** through the real services. Steps are clamped to "now" (the run's start minus 10 minutes), so no
  simulated history is ever in the future.
- `Simulation/SimulationClock` — the current step's simulated instant (whole seconds, see below).
- `Simulation/SimulatedTimeInterceptor` — an EF `SaveChangesInterceptor` on the seeder's own tenant
  and demographic contexts. It rewrites any `DateTime` that was stamped from the real clock *during the
  current step* to the simulated instant. Seeder-supplied values (future interview times, slot expiries,
  offer start dates) are outside that window and pass through untouched. `ContextBase.CurrentDate` is
  also pointed at the clock for `Created/ModifiedTimestamp`.
- **Audit hash chain stays valid.** `AuditService.Log` inserts, then hashes the in-memory entity
  (already rewritten), then saves again. Simulated instants are truncated to whole seconds because Postgres
  stores microseconds and .NET ticks are 100ns; `OccurredAt.ToString("O")` must survive the round trip
  for anyone re-verifying the chain.
- Applications **still in play are planned backwards from today** with backward business-hour snapping
  (`SeedContext.BusinessBefore`), so days-in-stage is exactly what was planned even when the seeder runs on
  a weekend. Finished applications are planned forwards inside the job's open window.

## What gets seeded

Two tenants (`Catalog/DemoTenants.cs`), all names invented, all domains `.example`:

Recruiter ownership: tickets are spread over EVERY active recruiter of the tenant (Brightwater: `riley`, `sam`, `dana`; Cedar Grove: `luis`) on BOTH pipelines, so the board's assignee avatars and each recruiter's "my applications" view look like a real team. `StoryPlanner.PickAssignee` (own RNG, so it never shifts the shared draw order) gives the requisition's own recruiter 40% and splits the rest; applications that arrived before a recruiter handoff are 40% the departed recruiter's (Jamie), so the handoff still has open tickets to reassign. Career-site applications still arrive unassigned and get their assignee on the first stage move. Notes, e-mails and stage moves stay attributed to the job's recruiter; only `AssignedToUserId` (and therefore the message recipient) varies.

Messages (Chunk 44 data): `Seeding/MessageStory.cs` gives every active recruiter 7 recruiter/candidate threads on tickets assigned to them (topics: applied, recruiter screen, take-home, interview scheduling, waiting after interview, offer), driven through the real `MessageService` / `CandidateMessageService` (`SeedContext.AsCandidate(email)` fakes the candidate-hub session; `PublicSiteBaseUrl` is set so recruiter messages e-mail the candidate instead of logging a warning). Threads fall in the last ~10 days, after the ticket's assignment and current-stage entry; the first two per recruiter end on the candidate's message so each inbox has unread items. Confidential jobs are skipped. The staff inbox is positional, so only the assignee sees a thread; admins and hiring managers get none. Own RNG again.

- **Brightwater Analytics** — 14 staff (Admin, 4 recruiters incl. one deactivated after a recruiter
  handoff, hiring managers, interviewers), custom roles "Hiring Manager"/"Interviewer"/"Offer Management",
  14 requisitions in every lifecycle (open+posted, confidential unposted, on hold, filled x3, cancelled,
  awaiting approval), ~205 applications, ~220 candidates incl. a talent pool (referrals, sourced, one
  career-fair CSV import), ~90 career-site applications with funnel events and ~55 abandoned sessions,
  EEO self-ID answers (demographic schema), 2 integrity-flagged applications and 1 blocklisted attempt.
- **Cedar Grove Health** — a small clinic network (5 staff, 7 jobs, ~70 applications) so a demo can show
  tenant isolation. Three of its jobs (locum family medicine, travel PT, travel RN) imitate a job copied
  across from a child job board: pay per day/week, string Specialty/Facility, EmploymentType, start date,
  duration, shift and an `ExternalId` (the board's job id). The four older jobs carry Specialty/Facility
  too (since Chunk 57a every Cedar Grove job and assignment also points at a facility record, see the end of this file). Brightwater's jobs leave those fields null (they are HireHub-native tech jobs).

Per application, the outcome (`Seeding/Outcome.cs`) is allocated per job: pinned outcomes rotated by
job index guarantee **every state exists tenant-wide**, and the rest is a weighted draw. States: New,
Screening, interview upcoming / self-scheduling link sent / slot self-selected / feedback pending
(one draft + one missing scorecard) / debrief ready, offer Draft / PendingApproval / Approved / Extended /
revised after approver rejection, Hired (opening filled), offer declined (→ Withdrawn + decline
reason), offer rescinded, rejected at each stage (with reason; ~20% never e-mailed → the "ghosted" list),
withdrew, and closed out when the job was filled/cancelled. ~28% of in-play applications sit past their
stage's SLA target (TargetDays are set on the default pipeline), so "stalled" views and digests have rows.

Tenant config: SLA targets + a Withdrawn stage on the default pipeline, an "Engineering pipeline"
(assessment + onsite stages) with a workflow transition (Onsite → Offer needs 2 scorecards + the hiring
manager), e-mail templates, rejected/withdrawn outcome reasons, offer decline reasons, an offer letter
template, custom fields (three also career-site screener questions), saved views (private + shared),
three automation rules (one active; `AutomationsEnabled` switched on at the very end), a revised
retention policy and a legal hold, and a spam blocklist.

**Team chat and job-board integrations (2026-09-30, `Seeding/Integrations.cs`, data in the profiles):** the last finishing step
creates, through the real `ChatChannelService`, `IntegrationClientService` and `ApiTokenService`:
- **Chat channels** (`DemoTenantProfile.ChatChannels`). Brightwater: `#recruiting`, `#hiring-managers`, `#offers`,
  `#new-applications-eng` (names off) on Slack, plus `People Team (Teams)` on Teams. Cedar Grove: `Talent Acquisition`, `Nursing
  Leadership`, `Offers and Onboarding` on Teams, `#clinic-ops-hiring` (names off) and `#travel-and-locum-hiring` on Slack. Each subscribes
  to a different mix of the six `ChatEventKindConstants`. Webhook URLs pass `ChatWebhookUrlRules` (Slack `hooks.slack.com`, Teams
  `*.logic.azure.com:443` Workflows or `*.webhook.office.com`) with obviously fake ids ending `-fakeNN`/`...NN`. **All channels are created
  `IsActive = false`**: the allowlisted hosts are real, so an active channel would make the RestApi's `ChatNotificationBackgroundService`
  POST fake ids to Slack/Teams (404, permanent failure, `LastError` set). Inactive channels are never queued (`ChatNotifier` filters
  on `IsActive`), never delivered (`ChatDeliveryService.Deliver` returns early) and refused by the automation "post to chat" action.
  The seeder wires a `SeedNoChatDelivery` that throws, so it can never touch the network. Addresses are encrypted by `SeedSecretProtector`
  (ASP.NET Data Protection, app name `Nullref.HireHub`, per-tenant purpose, same as `Hosting`'s `DataProtectionSecretProtector`); set
  `MockDataSeederOptions.DataProtectionKeysPath` (harness `MockData:DataProtectionKeysPath`) to the RestApi's `DataProtection:KeysPath`
  if it uses one, otherwise the default ring is used. With a different ring the channels only fail "Send test" with "could not be read".
  MockData therefore has `<FrameworkReference Include="Microsoft.AspNetCore.App" />` (for Data Protection only).
- **Cedar Grove integration clients** (`DemoTenantProfile.IntegrationClients`): slugs `northwindtherapy`, `harborsidenursing`, `summitphysicians`
  (`CanReadPostings = true`, no jobs yet) and `locumbridge`, default pipeline = the default pipeline, default recruiter = Luis Ferreira.
  The IntegrationClient model has no scopes or rate-limit fields (rate limits are per client but global config in the IntegrationApi), so
  only `CanReadPostings` varies. One never-expiring API token per client (`Job board sync`).
- **Job ownership**: `DemoJob.IntegrationClientSlug` on the Locum Family Medicine, Travel PT and Travel RN jobs. After the whole
  history ran, the seeder sets `Job.IntegrationClientId`, `ExternalUrl` (`https://{domain}/jobs/{ExternalId}`) and `SourceUpdatedAt` directly on
  the rows (no staff service does this; only an Integration API push does). A client-owned job is read-only for staff ("Managed by" badge)
  and the career site shows "Apply on {source}", which is why it happens last.
- **Tokens**: `ApiTokenService` generates a random token (`hh_` + `OpaqueTokenGenerator`) and stores only its SHA-256, so tokens
  **cannot be deterministic and change on every re-seed**. `SeededTenant.IntegrationTokens` carries the plaintext; the harness prints
  them and writes `demo-integration-tokens.json` (next to the harness build output, or `MockData:TokensFile`; the name is in the
  repo `.gitignore`). `TenantPurger` deletes the tenant's `ApiToken` rows from the Admin DB (they have no FK to the dropped schema), so a
  re-seed leaves no dead tokens.
- Not verified by a run or a build (the authoring VM had no dotnet, Postgres or the local Nullref NuGet feed).

**Engineering pipeline (2026-09-29):** Senior Backend Engineer, Frontend Engineer (Angular), Engineering Manager Data Platform
and Machine Learning Engineer set `UseEngineeringPipeline = true` (~56 applications on the Engineering pipeline: Applied >
Recruiter screen > Technical assessment > Onsite loop > Offer); everything else uses the default pipeline. This needs the
Angular board/ticket drawer to render non-default pipelines (before that they showed "Unmapped"). Set the flag false on a job to
move it back. Not verified by a run (no dotnet/Postgres in the authoring session): the stories already handled the assessment +
onsite stages when this was last enabled.

Candidate titles (2026-09-29): every `Person` has a `CurrentTitle` drawn from `Pools.CurrentTitles` by the applied job's `JobFamily` (adjacent roles, "Senior " added at 8+ years; talent-pool people get a random family) and a `Headline` ("Senior Data Analyst at Quartzline"). Ticket titles use the headline, so board cards show the role as the card title and the name underneath instead of the name twice. Career-site tickets are created by the real service with the name as title, so the seeder immediately updates them to the headline. Needs a re-seed; not built or run in the authoring session.

Resumes: when `ResumeStoragePath` is set, every candidate gets a generated one-page PDF
(`Seeding/ResumePdf.cs`, hand-written PDF 1.4, marked "SAMPLE - fictitious") via
`CandidateService.UploadResume`. Must be the same folder the RestApi's `ResumeStoragePath` uses.

## Conventions

- **One RNG per tenant** (`Simulation/Rng`, mulberry32, seeded from `RandomSeed` xor the tenant name),
  threaded through everything. Same seed = same shape of data. Never `Random.Shared` or a Guid-derived
  value. Changing draw order reshuffles later data; nothing asserts literal values.
- **Dates are relative to the run.** Re-seed (purge) to get fresh "3 days ago" data.
- **Purge** (`Purge = true`, default) drops only the seeder's own tenants (`DemoTenants.All` +
  `LegacyTenantNames`, i.e. the old harness's "TestTenant"): both schemas, both roles, UserMappings and the
  Tenant row. The connection string needs rights to drop schemas/roles (the migrations runner's does).
  With `Purge = false` an existing demo tenant is skipped untouched.
- Every login's password is `test123456` (PasswordPolicy needs ≥ 10 chars + a letter + a digit). The website no longer shows it: visitors use the pick-and-click `/demo` page (Chunk 47), which signs in by config key; type it only when using the password form directly.
- Automation triggers are a no-op while seeding (the stories *are* the history).
- A step failure aborts with "Mock data step failed at <simulated time>: <description>". Check the inner
  exception: it is a real service rule the story violated.

## Adding to it

- A new demo state: add an `Outcome`, pin it in `OutcomeAllocator`, handle it in
  `ApplicationStory.Plan/Schedule`. Keep a story's own steps monotonic in time (see the offer loop's
  `previous` handling). Business-hour snapping can otherwise reorder them.
- A new tenant: add a `DemoTenantProfile` to `DemoTenants`; no code changes needed.
- Anything a service stamps with `UtcNow` is backdated automatically. Values *you* pass (dates in models)
  are taken as given.

## Known gaps

- Performance: ~2,300 steps in ~35 s total (both tenants) on the cloud VM; with resumes on, Cedar Grove takes ~20 s
  (resume parsing).
- A running RestApi caches e-mail → tenant for 1 minute (`UserFederationMiddleware`); right after a
  reseed (new tenant ids) requests can 500 until it expires. Restart the API after reseeding.
- Not seeded: AutomationRun rows (automations didn't fire), calendar sync, identity verification, device registrations / FCM tokens (never add fake ones: the RestApi push worker would try them).
- No automated test runs the seeder (it needs a real Postgres). The test projects still use their own
  InMemory fixtures.

## Seeded workflow (2026-09-30)

Every demo pipeline carries the default workflow (`PipelineTransitionDefaults.Build`): the default pipeline via `TenantSeedDataService`/`AddStage` (the Withdrawn stage TenantSetup adds syncs
its rows), the Engineering pipeline via its `AddStage` calls. `Seeding/Finishing.cs` then, after all history exists, renames/adds domain extras through a private `Transition(ctx, map, from, to,
name)` helper (renames an existing default row, else creates one; never a second row for a pair, since (pipeline, from, to) is unique): Healthcare (Cedar Grove, `DemoTenantProfile.IsHealthcare`):
Applied -> Interview "Fast-track credentialed locum", Rejected -> Screen "Re-open after credential lapse", Offer -> Screen "Re-verify credentials", Withdrawn -> Screen "Re-engage candidate";
other tenants' default pipeline: Applied -> Interview "Fast-track referral", Rejected -> Interview "Revive silver medalist", Withdrawn -> Screen "Re-engage candidate"; Engineering: Applied -> Onsite
"Fast-track referral to onsite", Screen -> Onsite "Skip take-home", Rejected -> Onsite "Re-run onsite loop", Withdrawn -> Screen "Re-engage candidate". The old Engineering "Onsite -> Offer" rule
set (2 scorecards + hiring manager, on-approval effect) is attached to the default "Extend offer" row (renamed "Extend offer (two scorecards, hiring manager)") instead of a second row.

**Every move the seeder's stories make is allowed** (the seeder goes through `TicketService.MoveStage`): forward moves are consecutive ActivePath stages (Advance), Interview -> Offer is Extend
offer, Hired is reached only from Offer (Accept offer), declined/withdrew go to Withdrawn and rescinded/closed-out/every rejection to Rejected from an Active stage (any-Withdraw / any-Reject).
The seeder makes no backward moves or reopenings, and the extras are applied after the history, so they cannot block a story. Not compiled or run (no .NET SDK where this was written): if a
story move is refused when the seeder runs, the 409 message names the stages, and the fix is a row in `PipelineTransitionDefaults`, not a bypass in the seeder.

## Features seeded 2026-10-02 (board 52c-52e, mobile M4-M20, integration users)

Verified by a real run: SDK 10.0.401 + Postgres 16 scratch database, whole harness 95 s, exit 0, no warnings, audit hash links intact (0 broken). Per tenant after the run: Cedar Grove 3 blocked tickets,
6/7 jobs coloured, 3 stage limits, 4 colour rules, 35 job credential requirements, ~100 candidate credentials (every status), 26 availability rows (5 stale), 5 referrals (one per status), 147 notifications,
17 external users; Brightwater 5 blocked, 9/14 coloured, 6 limits, 4 colour rules, 5 availability rows, 8 referrals, 193 notifications. Wiring: `TenantSeeder` calls `BoardStory.Schedule`, `CredentialStory.Schedule`,
`EngagementStory.Schedule` right after `MessageStory.Schedule`; `Finishing.Run` calls `BoardStory.Run` just before `Integrations.Run` (which stays last). `SeedContext` now exposes `ServiceConfig`, `JobAuth`, `Audit`,
`Configuration`, `EmailSender`, `AdminContext`, `UserAccountService` so a step can compose any extra Services.Core service itself.

- **`Seeding/BoardStory.cs` (Chunks 52c-52e).** `Schedule` puts 3-5 real `TicketService.Block` calls on the timeline 1-9 days ago (by the assignee, so `blocked_at` is backdated, the oldest looks stalled). `Run` (after Finishing's shared
  views and company update, before client-owned jobs go read-only) adds shared board views ("Interviewing now", "Needs a decision", a screening queue), four colour rules, stage min/max limits derived from live counts (one over, one under),
  job colours (full-replace update, fields copied) and a read-modify-write of `BoardCardColorMode` / `BoardCardPills`. There is no "Job" colour mode in the seeder: Specialty mode shows the job colours.
- **`Seeding/CredentialStory.cs` (M13, M14).** Cedar Grove gets the missing credential types, per-job required / nice-to-have documents (`JobCredentialRequirementService`) and ~30 candidates with generated "SAMPLE - fictitious" PDF/PNG
  documents uploaded as the candidate (`AsCandidate`), verified or rejected by the assigned recruiter, covering every wallet state; availability rows (fresh, stale, re-confirmed, contradicting a job). Email for `DocumentExpiring` is switched
  off per candidate so the RestApi `CredentialExpiryBackgroundService` never mails a demo address. Integration-owned jobs are not job-matchable (`ExternalUrl` set), so only ICU RN and Medical Assistant match.
- **`Seeding/EngagementStory*.cs` (M4-M5, M7-M9, M15-M18).** Referrals (real public apply with `ReferralCode`; Hired via Attach + Reconcile on an existing Hired ticket), recruiter voice notes and call/text contact log, event CV capture through
  `Confirm` (one duplicate-email retry), and a notification inbox *replayed hourly* through the real `NotificationEvents` triggers, plus varied `NotificationPreference` rows. `Settle()` pre-marks every Pending push row Skipped and reads fresh
  `NewMessage` rows, so no FCM or SES work is ever pending. Referral codes come from the service and are not deterministic.
- **`Seeding/IntegrationUsers.cs` + `Integrations.cs` (M20).** Each Cedar Grove client has `CanManageUsers`, `SendUserInvites = false` and a role mapping to non-privileged roles; 17 external users go through the real
  `IntegrationUserService` (one linked native staff member on locumbridge, two deactivated, one with no roles). No invite is ever sent. Users have no password, except `priya.raman@northwindtherapy.example` (`test123456`, via the real
  set-password flow); Rosa Alvarez keeps her own login. Recruiter / hiring team on the three client-owned jobs come from `JobService.SetRecruiter` / `CreateActor` after ownership is set. The harness prints the users and `demo-integration-tokens.json` carries them.
- **Run notes.** Rules mode and the "Needs a decision" chip use `yyyy-MM-dd` filter dates (Unspecified `DateTime`): not checked against the API on Postgres. Seeding itself needs no devices, and still cannot prove the real push/SES workers stay quiet:
  set `Email:DebugRedirectEmail` on any RestApi that serves demo data.


## Chunk 53a (2026-10-03)

`Finishing`/`BoardStory` carry `BlockSubmitWhenCredentialsMissing` (false) on the company. The Cedar Grove board layout is now `[Blocked, Readiness, Offer]` so the readiness pill shows. No new seed data: `CredentialStory` already gives every job required credentials (for example Travel RN - Med/Surg: State licence, BLS, TB, Flu) and about 30 candidates a varied wallet (missing, expired, unverified), so the pills populate as "n/m ready". A job with six required items (the plan's "4/6, missing BLS and TB test" example) is not seeded; add one to `CredentialStory.JobRequirements` if a demo needs exactly that. Not run.

## Chunk 53b (2026-10-03)

`CredentialStory` (Cedar Grove only, `IsHealthcare`) changes so the expiry radar is populated: (1) `ExpiryDays` for the `Valid` class now puts about 35% of the documents 31 to 90 days out (was always 45+), so the 13 weekly bars are not empty in weeks 5 to 9; those inside 60 days have reached the first reminder threshold, so the daily job will remind them (the radar then shows `LastReminderAt`). (2) The `ExpiringVerified`/`ExpiringSubmitted` patterns target the BLS card whenever the candidate's job requires one (the random draw is kept so the rest of the story's sequence is unchanged), and those patterns go to candidates still in play, so the radar shows "expiring BLS, live application". Already expired: the existing `ExpiredVerified`/`ExpiredRecent` documents (2 to 25 days ago) fill the "Already expired" bar; `ExpiredOld` (45 to 220 days) falls outside the 90-day lookback on purpose. No other seed change. Not run (no .NET SDK on the device).

## Chunk 54a: assignments (2026-10-03, not compiled or run)

`Seeding/AssignmentStory.cs` (healthcare packs only), scheduled at `Latest - 11 min` after `CredentialStory`: an ICU nights placement (starts 14 days ago, 13 weeks, extended once by 28 days, then an admin adds rates: pay 52, bill 78, hourly) and a second nurse ending in about 3 weeks. Both come from Hired stories (ICU first); the ICU pick prefers a candidate in `SeedContext.ExpiringWalletEmails`, which `CredentialStory.ScheduleWallets` now fills (a Hired candidate gets an Expiring wallet pattern when possible) so the radar shows an "on assignment" credential. `TenantSeeder` calls `AssignmentStory.Schedule`. `SeedContext` builds `TransitionEffectExecutionService` with the new `IAssignmentService`.

## Chunk 54b: timeline variety (2026-10-03, not compiled or run)

`AssignmentStory` now also places up to three more hired nurses (those with a wallet first, stable order, no random numbers): two **Scheduled** placements that start on the **same day** (today + 21, 13 weeks) and one that started 42 days ago and was **ended early** three days ago (reason "Census dropped...", so it keeps its `PlannedEndDate`). The ICU placement is already extended and carries the expiring credential, so the timeline shows an extension tail and a diamond; the Scheduled bars show diamonds when their person has a credential expiring inside the 13 weeks (best effort: expiry dates are random, so a diamond on a second bar is likely but not guaranteed). Hire-effect assignments from jobs with dates are left alone (a ticket that already has one is skipped). No job gets a start-date change, so the job-start triangle appears only for Scheduled bars whose job start date falls inside them.

## Chunk 54c: ending-soon jobs (2026-10-03, not compiled or run)

`AssignmentStory.RecordEndingSoon` (the nurse whose 13 weeks end in about three weeks) now also opens two jobs through `JobService` (Create, CreateOpening, admin ApproveOpening, Opened) in that nurse's specialty and shift: "Registered Nurse - Step-Down (13-week contract)" starting 3 days after the end date and "Registered Nurse - Float Pool (13-week contract)" starting 9 days after, so the Ending soon page shows two matches with reasons ("same as the current job", "Nights, as now", "Starts 3 days after the end date"). `Finishing` seeds an **inactive** automation rule "Ask what's next 21 days before an assignment ends" (trigger `AssignmentEndingInDays`, 21 days, an AddNote action) on healthcare tenants. No random numbers. Best effort: other open jobs in the same specialty can also appear.

## Chunk 55c: ticket sources (2026-10-03, not compiled or run)

`Seeding/TicketSources.cs`, called from `Integrations.Run` just before the "External staff users" step, gives Cedar Grove tickets that have no `Source` and no `IntegrationClientId` a source so the Source yield Sankey has a story. Candidates whose `Candidate.Source` is "Referral" get `Ticket.Source = "Referral"`. The rest are bucketed with `SourceYieldRules.Classify` and handed to integration clients by fixed cycling patterns: placements go mostly to Northwind Therapy (fewer tickets, most placements), early-outs mostly to Harborside Nursing (the volume board with few placements), with Locum Tenens and Summit Physicians taking a few; a null entry in a pattern leaves the ticket as Manual. No "Career Site" source is assigned by this step (tickets that already carry one are untouched). It is a designed story, not a measurement, and runs in `TenantSetup.Step`. These tickets are not in the Integration API feed (that needs `ExternalReferences`).

## Chunk 55b: Cedar Grove recruiters (2026-10-03, not compiled or run)

`DemoTenants.CedarGrove.Users` gained two recruiters, **Mara Ellison** (`mara`, Senior Recruiter) and **Devon Pike** (`devon`, Recruiter), and the jobs are split: Luis keeps ICU and Medical Assistant (and the integration-owned Locum job), Mara takes Front Desk Coordinator (filled), Travel RN and Travel Physical Therapist, Devon takes the on-hold Physical Therapist search. Jobs are created by their recruiter, so `JobRecruiterHistory` and ticket assignment (`StoryPlanner.PickAssignee`, which spreads tickets over every active recruiter) follow with no code change. Effect on the Team tab: three recruiters with different volumes and placements, and Devon with too few submittals, so his row shows N only. **What this does NOT give you:** a strong versus weak submit-to-interview contrast. Cedar Grove uses the default pipeline, which has no Assessment-milestone stage, so Submittals and Interviews share a first entry and every ratio is about 100%. A real contrast needs a credential-check stage on the Assessment milestone in Cedar Grove's pipeline; that would change every Cedar Grove story (the Assessment story code and messages are written for a take-home exercise), so it was not done blind. Adding users shifts the seeded random draws, so a re-seed gives different names and dates than before.

## Chunk 55d: Cedar Grove demand story (2026-10-03, not compiled or run)

Two extra `DemoJob`s in `Catalog/DemoTenants.cs` give the Demand tab a spread: "Registered Nurse - Med/Surg" in Vancouver, WA (150 days old, 4 openings, so the allocator has filled 3) and "Home Health Care Coordinator" at "Remote - US" (no state, so the Unknown state column; 110 days, 2 openings). With the existing jobs that is several specialties, OR and WA plus Unknown state, a no-specialty job (Front Desk, filled), and a growing Med/Surg backlog (the young Travel RN has no hires yet). Openings are created and filled through the real services, so the openings-created-vs-filled series comes from the normal timeline. Cedar Grove is kept at nine jobs on purpose: several stories switch to a "big tenant" shape at `Jobs.Count >= 10`. Not run, so the exact weekly numbers are unchecked.

## Chunk 53c: Cedar Grove licence spread (2026-10-03, not compiled or run)

`Seeding/CredentialStory.cs` gained `CompactLicence = "Compact (NLC) licence"` (a `Specs` entry; the type already exists in `CredentialTypeCatalog`, so no seeding or schema change) and `ScheduleLicenceSpread`, called from `Schedule` after `ScheduleWallets`. It picks six deterministic, non-confidential Cedar Grove applicants who have no wallet yet (its own `Rng`, seed `RandomSeed ^ 0x11CE ^ hash(tenant)`) and gives each a shape from `LicenceSpread`, uploaded as the candidate and verified by staff through the same services as the other wallets: Oregon single-state valid; Washington and Oregon; a compact licence issued in Texas; a California licence expired 45 days ago; a compact licence issued in Arizona expired 20 days ago plus a valid Oregon one; a compact licence from Idaho plus a Washington one. Cedar Grove's other applicants have no licence at all, which is the "none" case. The compact member list used to expand them is the unverified one in `NursingLicensureCompact` (see the Services.Core notes). Not run, so which six people get which shape is unchecked.


## Chunk 57a: Cedar Grove clients (2026-10-08)

`DemoTenantProfile.Clients` (`DemoClient` > `DemoFacility`, `DemoClientContact` records, Cedar Grove only) and `Seeding/ClientStory` (called from `TenantSeeder` after the setup steps, as the administrator, through `ClientService`): Cedar Grove Health (health system; 3 facilities), Columbia Gorge Health Partners (MSP; 2) and Cedar Grove Rehabilitation Centre (clinic; 1), with two to four contacts each. `SeedContext.FacilityIds` / `FacilityIdFor(name)` lets `JobStory` and `AssignmentStory` set `FacilityId` from the profile's facility names, so every job and assignment is at a facility. `SeedContext` builds `ClientService` by hand, like the other services. Brightwater has no clients (its jobs have no facility). The extra services consume random draws, so Cedar Grove's later draws moved. Built and run through the unit tests in the cloud container; the full seeder was not run against Postgres.

## Chunk 58a: the Submitted-to-client stage and ~70 submittals (2026-10-08)

- **Stage.** For a healthcare profile `TenantSetup` adds "Submitted to client" (milestone `ClientSubmitted`, TargetDays 2) and `ReorderStages` puts it before the Interview stage, so Cedar Grove's default hiring pipeline reads New, Screening, Submitted to client, Interview, Offer, Hired, Rejected, Withdrawn. Brightwater (tech) has none. The default transitions are written by `PipelineService`/`PipelineTransitionMaintenance` as for any pipeline, so the forward arrow into the stage carries the `CreateSubmittal` effect ("Submit to client").
- **Seeding.** `StageRole.Submitted` (on the active path, between the screen and the interview roles), `Outcome.Submitted` (active) and `Outcome.RejectedSubmitted`; `Outcome` allocation uses them only when the pipeline has the stage and falls back to Screening / RejectedScreen otherwise. `ApplicationStory.PlanSubmittal` picks the client contact (`SeedContext.SubmittalContactIds`, filled per facility by `ClientStory` from the hiring-manager, nurse-manager, medical-director and MSP-coordinator contacts, the facility's own first) and a note, and passes it as `MoveTicketStageModel.Submittal` on the move into the stage, so the REAL effect writes the row. `ScheduleSubmittalResponses` then schedules the client's answer (`SubmittalService.UpdateStatus` at a simulated time: interview requested, accepted, declined or still reviewing) and leaves about half of those still in the stage unanswered for 3 to 5 days (the "awaiting" case 58b needs). `SeedContext.Submittals` is a real `SubmittalService`, also handed to the `TransitionEffectExecutionService` the seeder builds.
- **Time.** `SubmittedAt` and `ClientRespondedAt` use `DateTime.UtcNow` inside a timeline step, which `SimulatedTimeInterceptor` rewrites to the simulated time, so they land on the right days with no extra code.
- **Result on a real Postgres (2026-10-08, local server in the cloud container):** Cedar Grove gets 73 submittals on 73 tickets (14 still Sent, 1 reviewing, 35 interview requested, 7 declined, 16 accepted; five unanswered for 5 days, five sent today; notes on all, no rates presented), Brightwater none; one `CreateSubmittal` effect on the one forward arrow; audit entries for every create and update. The plan said about 40; the funnel produced more.
- **Fixed on the way:** `AssignmentStory.OpenRedeploymentJobs` passed `DateOnly.ToDateTime(TimeOnly.MinValue)` (Kind Unspecified) as a job start date, which Npgsql refuses for `timestamptz`, so the whole seeder failed at "record a placement ending soon" on a real database (also at HEAD). It now passes `DateTimeKind.Utc`. Nobody had run the full seeder since 54c.

## Chunk 58b: submittals list (2026-10-09)

- Seeded companies set `SubmittalFeedbackHours = 48` (`Seeding/Finishing.cs`, `BoardStory.cs`). `Finishing` adds an inactive demo automation rule "Note when a client has not answered a submittal" (trigger `SubmittalAwaitingFeedback`, action AddNote) beside the other demo rules. The five submittals left unanswered for about 5 days by 58a are what the list, the desk group and the summary show as "No reply". The full seeder was not re-run against PostgreSQL after this change.

## Chunk 57c: client credential requirements (2026-10-09)

`Seeding/CredentialStory`: two new credential types (`Orientation`, `FacilityTb`) and a `ClientRequirements` table (Cedar Grove Health client-wide: Consent required, HepB nice to have; Riverside: Orientation and FacilityTb required; Columbia Gorge client-wide: W9; Vancouver Clinic: Orientation). A timeline step "Clients: set credential requirements" runs 20 minutes before the first job is created through `ClientCredentialRequirementService`. Candidate wallets are built from `EffectiveRequirements(ctx, title, facility)`, so the seeded readiness pills include the client rows.

## Chunk 58c: duplicate demo (2026-10-09)

- `Seeding/DuplicateStory` (Cedar Grove only; called after `BoardStory.Schedule`): picks, with no random draws, a candidate submitted 3 to 45 days ago and still in play and gives them a second card on another open posted job of the same client (a different facility first), and a second candidate record with the same name and email plus a card on another open job of the client. Both are created by timeline steps on the last weekday evening through `CandidateService.Create` / `TicketService.Create`, so the drawer and the submit dialog show "Already submitted to Cedar Grove Health by ... (... job)" on day one. A run found Caleb Ivanova (Medical Assistant, sent for Travel RN - Med/Surg) and Astrid Delgado (Registered Nurse - Med/Surg, second record). Nothing is created when no submitted candidate has another open job at the same client.
- Seeded companies copy `SubmittalOwnershipDays` (90) and `BlockDuplicateSubmittals` (off); turn the switch on under Company to demo the refusal.
- **Seeder time-of-day crash fixed.** `ApplicationStory.Plan` (active branch) now clamps every planned entry to the start of the application window and keeps them in order. Before, a run before 16:00 UTC could place a career-site application before its job was posted (`EntityNotFoundException 'Submit'` at "Leila Holloway applies to Locum Family Medicine Physician"); it failed the same way at HEAD at 01:40 UTC. Full seeder passed at 01:4x UTC after the fix.

## Chunk 59a: grid columns on seeded views (2026-10-09)

`Seeding/BoardStory` sets the grid state through `ctx.SavedView.SaveGridState` after the shared views are created: the admin's "Credential screening queue" / "Screening queue" view gets candidate, job, facility, stage, daysInStage, readiness, licenceStates, availability, assignee with sort `daysInStage:desc`; "Interviewing now" gets candidate, job, client, facility, daysInStage, submittal, assignee, lastActivity with sort `lastActivity:desc`. No other seeding changed.

## Chunk 59b: hotlists on Cedar Grove (2026-10-09)

- `Seeding/HotlistStory` (healthcare tenants only, after `BoardStory`, before the integrations): the admin's shared "Hot ICU RNs - available Nov" (15 candidates, ICU applicants first, the ICU job and a contact), the admin's private "Call this week" (3 candidates, a job, 2 contacts) and a recruiter's shared "Weekend float pool". It reads the lists back through `List` and a searched `ListItems` page and logs a "Hotlists:" line, so a seed run proves those queries on PostgreSQL.
- `SeedContext.Hotlists` is a real `HotlistService` built from the context's services. Pick rows by text (the ICU jobs, a contact's title) in memory: the tenant columns use the non-deterministic `hirehub_ci` collation, which PostgreSQL cannot `LIKE`.

## Chunk 60a: SLA clock on the seeded board (2026-10-09)

- No new data: the stage entry times and target days the stories already create give a mix of clocks (Cedar Grove: 23 late, 7 due within 24 hours, 37 on track, 52 tickets with no clock). `BoardStory.Run` logs it ("SLA clock: ...") using `SlaClock` and the wall clock, and the admin's Screening queue view shows the Due column and opens with the sort `due` ("Due first").

## Chunk 60b: queues on the seeded board (2026-10-09)

- `Seeding/QueueStory` runs after `HotlistStory` in `Finishing`: it pins the admin's "Interviewing now" and the screening saved view as queues, builds `QueueService` by hand and logs the counts. Cedar Grove (admin): not contacted 3, awaiting client 6, past target 23, interviews not scheduled 8, feedback owed 4, credentials 6, ending soon 1; pinned screening queue 11, "Interviewing now" 19. Brightwater has none of the three healthcare queues. The "mine" counts are 0 for the admin (the story assigns no tickets to the admin).
- Rows are built with the StageTime colour mode. Evaluating the company colour rules there crashed on PostgreSQL (fixed in `TicketFilterEvaluator`).

## Chunk 62a: the spread story (2026-10-09)

- `Seeding/SpreadStory.cs` (called after `AssignmentStory.Schedule`; RNG-free so existing seed content does not shift) adds 12 hired assignments: Telemetry/Riverside (luis) 4, ED/Gresham (mara) 3, Acute Care PT/Rehab Centre (devon) 2, Clinic/Vancouver (luis) 3, with a spread of margins including thin deals and a weekly-rate one, and three rate changes made through the real `Extend` at an extension. Tickets move Interview, Offer, Hired because the workflow disallows New to Hired; the assignment is created by hand when the hire effect (configured in `Finishing`, later) has not.

## Chunk 62b: the targets story (2026-10-09)

- `Seeding/RecruiterTargetStory.cs` (called from `Finishing` after `QueueStory`; healthcare tenants only; RNG-free) builds `RecruiterTargetService` by hand and, as the administrator, adds the team defaults (submittals 8 from 16 weeks ago then 10 from 8 weeks ago, and 12 from next Monday; interviews 5, offers 2, starts 1, spread 3,000) and personal targets (Mara 14 submittals, Devon 6 submittals, Luis 7 interviews and 4,500 spread), all dated from Mondays. It reads them back through the service and `RecruiterTargetQueries.Load` and logs "Targets: 11 rows, 9 in force; Luis today: submittals 10, interviews 7, spread 4500". Other tenants have no targets.

## Chunk 61: the calendar story (2026-10-09)

- `CalendarStory` (Cedar Grove only, called from `Finishing` after `RecruiterTargetStory`) adds no data: it reads the current month back through `CalendarService` as the admin and as Luis, logs the count per kind and the unscheduled counts, and warns when a kind is empty. Existing stories already put all six kinds in the month (interviews, offer options, submittals, starts, ends, credential expiries); if a seeder change empties one, the warning names it.

## Chunk 63d: DigestStory (2026-10-09)

- `Seeding/DigestStory.cs` (healthcare only, after `RecruiterTargetStory` in `Finishing`) builds a real service graph and seeds three weekly digests (mara Mon 08:00 e-mail; admin Fri 16:00 e-mail with spread; admin Mon 09:00 chat when a chat channel exists). It marks the current slot as passed, so seeding never sends anything.

## 2026-10-20: demo-video tuning (not compiled or run)

Cedar Grove only. Targets raised (`RecruiterTargetStory`: interviews 8, offers 6, starts 6, Luis submittals 5); healthcare employers (`Pools.HealthcareCompanies`, picked through `Pools.CompaniesFor`, same array length so draws do not shift); `ScheduleWallets` cap 28 to 40 (extra wallets default to AllVerified); `SpreadStory` hire renamed Hannah Brandt. Seeded interview and calendar times are UTC business hours 16:00-23:00 meant as US Pacific; screen-record with timezone `America/Los_Angeles`. Open: ending-soon count, ghosted-list role mix, feedback-owed queue, source-yield contrast, Team tab variety.

`AssignmentStory` (2026-10-20): `others` takes 5; the 4th and 5th get `RecordEndingIn` (ends in about 9 and 17 days). Open: feedback-owed queue was 0 live, ghosted role mix, source-yield contrast, Team tab variety.

`SpreadStory` (Chunk 64a, 2026-10-29): seven requisitions now. Added Respiratory Therapist - Critical Care (Riverside, devon, started 70 days ago, 2 hires), RN Med/Surg (Gresham, mara, 50 days ago, 2 hires, Isabel Ortega extended to +70 days) and RN PACU (Riverside, luis, 200 days ago, 4 hires, three extended) for the 12-month extension history. Read back through `AnalyticsService` on a fresh seed: 16 live assignments with rates, 15 ending inside 13 weeks, 6 ended in the last year with 3 extended (rate 0.5), not suppressed; heads on billing 27 clinicians. Only ended assignments count toward the extension rate. `DigestStory` adds `DigestSectionConstants.BookedGp` to the admin's digest. To read an analytics service back after a seed without an API, add a temporary Timeline step at `ctx.Latest` that builds `new AnalyticsService(ctx.ServiceConfig, ctx.JobAuth)` after `ctx.As(ctx.AdminKey)`, and remove it afterwards. Tenant tables in Postgres are snake_case (`t_<guid>.assignment`, `assignment_extension`).


`ClientScorecardStory` (Chunk 65a, 2026-10-29; healthcare tenant, after `EngagementStory`, no random numbers): 7 requisitions and 50 candidates through the real services. Cedar Grove Health: fast and converting (3 requisitions, 18 submittals, 6 hires); Columbia Gorge: slow and ignoring (2 requisitions of 4 openings, 26 submittals of which 16 answered 4-7 days late and 10 never, 5 openings closed unfilled, 3 hires on bill 64); Cedar Grove Rehabilitation Centre: high GP, low volume (bill 98, 5 hires on 8-week contracts, 40 hours). Its placements are ENDED contracts so the 64a live count stays 16; they do add to the ended/extended counts: the 64a extension rate is now 7 of 20 (0.35), no longer 3 of 6. A story must outweigh `ApplicationStory`'s baseline (10 to 42 submittals per client in the trailing 90 days) for median figures to move. Workflow: a ticket cannot go New -> Submitted; the story moves New -> Screening -> Submitted. `Timeline.At` runs each step at one instant: response times need separate steps with days-ago offsets from `ctx.Latest`. Read-back (90 days): every figure has a value except Columbia Gorge's extension rate (4 ended, suppressed); Cedar Grove Health's submittal to start (0.17) is level with the agency because the baseline seeds 42 submittals with 4 starts. Re-check after a reseed when changing `ApplicationStory`.


`CredentialStory.Bench.cs` (Chunk 66a, 2026-10-29; `CredentialStory` is now `partial`, `ScheduleBench` runs after `ScheduleAvailability`, healthcare tenant only): 17 bench people (talent-pool candidates with a wallet and an availability row), 2 stale (confirmed more than 30 days ago), 1 busy (the spread-story Telemetry hire, assignment to today+55). Read-back at 30 days: bench 38 (17 + 21 existing), 17 openings, surplus cell Critical Care (ICU) x TX 7 vs 0, gap cell Med/Surg x WA 0 vs 1; the spec's Med/Surg x OR "near balance" is not reachable (6 vs 3). Most seeded cells are under 5 and withheld, so ICU x TX and the zero-supply gap cells are the demo cells. The seed is time-of-day sensitive for some existing figures (e.g. Brightwater).


Chunk 66b (2026-10-29): `CredentialStory` / `CredentialStory.Bench.cs` gained `PtPrivilege` (Omar Haddad-Nelson and Priscilla Okonkwo, the WA physical therapists, each hold a Verified "PT Compact privilege" for OR expiring with their WA licence) and one more Med/Surg bench nurse appended LAST (NLC licence home TX, prefers OR) so no other bench row shifts; Rosalind Tavares has an expired OR Med/Surg licence (30 days ago). Read-back of licence reach: Travel RN - Med/Surg, Portland OR 7 / 0 / 1 / 30; RN Med/Surg, Vancouver WA 0 / 1 / 0 / 37; Travel PT Outpatient Orthopedics, Portland OR 7 / 2 / 0 / 22. The 66a grid moved with it (bench 44; Med/Surg x OR 7 vs 3; Outpatient Orthopedics x OR 8 vs 3).

## Chunk 67a (2026-10-29)

- `FallOffStory` (runs right after `SpreadStory`): 6 back-dated one-nurse requisitions, 4 cancelled (3 before start by clinician/facility/clinician, 1 agency) and 2 ended early, each through a `SimulatedAssignmentService` (`Today()` from the simulation clock) with reasons looked up by name; plus the existing Census low end-early = 7 of 45 due to start (15.6%) until the 67c history lands. Start dates are relative to the run date. `AssignmentStory.RecordEndedEarly` passes who and reason.

## Chunk 67b-1 (2026-10-29)

- `EvaluationStory` (after `FallOffStory`): 22 evaluations (saved by each placement's recruiter, the two DNRs by the admin): Facility DNR for Calista Moreau at Riverside, Client DNR for Yara Jensen (Columbia Gorge), a new open PACU job at Riverside with Calista's ticket in Screening; the staged submit and the move to Submitted-to-client are caught and logged. Gotcha: a stale RestApi process (`Nullref.HireHub.RestApi`, not `.dll`) can hold the port and DB; `startapi.sh` pkill misses it.

## Chunk 67c (2026-10-29)

- `RetentionStory` (right after `SpreadStory`, before `FallOffStory`/`EvaluationStory`): 37 clinicians / 57 assignments over about 12 months anchored to calendar months back from the run month (cohort sizes stay stable whatever day it is seeded), e-mails end `.retention@example.com` (`EvaluationStory`'s client-DNR pick skips them). It moved the earlier read-backs (fall-offs 7 of 101, booked GP, heads). `AssignmentStory` now ignores hires planned within the last 12 simulated minutes (fixes a seeder crash before about 16:00 UTC).

## Chunk 68a (2026-10-29)

- `GeographyStory` runs from `Finishing` just before `BoardStory.Run` as a post-pass over all candidates (sorted by e-mail; weighted ZIP tables in `DemoTenants`, FNV hash of the e-mail, no RNG, so earlier read-backs do not move): `i % 61 == 11` gets the unknown ZIP 99999, `i % 9 == 4` no ZIP. New client "Summit Travel Health Network" (Seattle, Boise, Sacramento, Phoenix, Austin facilities + a Mobile Clinic Unit with no ZIP); 68d staffs it. Company settings copies keep `LocalRadiusMiles`.

## Chunk 68b (2026-10-29)

- `TravelDemandStory` (from `Finishing` right after `GeographyStory`, before `BoardStory`): five open orders at the Summit facilities through the real `JobService` (create, request openings, admin approves, Approved/Opened/Posted), no applicants, no RNG. Use the exact specialty spelling "Critical Care (ICU)". `CredentialStory.LicenceSpread` grows from 6 to 16 rows (appended, so the first six people are unchanged); the pool of Cedar Grove applicants without a wallet limits it to 14 people. Reseeding unmodified code gives bench 43 and slightly different grid cells than the 66a notes: do not treat those cells as exact.

## Chunk 68c (2026-10-29)

- `RadiusStory` (from `Finishing` right after `TravelDemandStory`): re-homes 8 live applicants of the ICU job (Riverside 97201) and the Hood River Locum job at 12/49/50/51/53/485 mi and 41/53 mi through `CandidateService.SetHomeLocation` (no new rows, no RNG). `BoardStory` adds the shared TicketBoard view "Lives within 50 mi" (`WithinMilesOf <= "50"`). Reseeds read heads on billing 72 and bench 45 since 68a: earlier notes quoting 71 and 43 are stale.

## Chunk 68d (2026-10-29)

- `TravelPlacementStory` (LAST in `Finishing`, after `Integrations.Run`, so no later story picks the new clinicians): 11 back-dated 13-week requisitions at the Summit facilities, 26 clinicians (home states via `CandidateService.SetHomeLocation`), one confidential placement at Barton Bluff, the Mobile Clinic Unit unmapped. Demo read-backs moved (booked GP live 52, heads 98, fall-offs 7 of 128). The seed varies by one head between runs; `RadiusStory` depends on the bench exclusion and can re-home fewer than 8 applicants (see PROGRESS.md "Chunk 68d").

## Chunk 64b (2026-10-29)

- `ClearToStartStory` (after `SpreadStory`): two scheduled starts (Telemetry in 5 days, Step-down in 12) with new hires `zz.first.last@example.com` (sorts last so GeographyStory/RadiusStory positions do not shift) and the SpreadStory Telemetry nurses given OR licences (Hannah Brandt's expires 14 days before her end). `CredentialStory`'s `Kit/BuildFile/Details` helpers are now internal. Both starts belong to Luis (no ViewRates), so only his desk shows the tile.

## Chunk 69: source spend (2026-10-29)

`Seeding/SourceSpendStory.cs`, healthcare tenant only, called LAST in `Finishing.Run` (after `TravelPlacementStory`, so no earlier story's simulated timing shifts; it adds no candidates or tickets and uses no Rng). As admin, through a hand-built `SourceSpendService`, it saves six months of spend ending with the current month (fixed numbers): Northwind Therapy 22,960 (56 starts, $410 each), Harborside Nursing 28,050 (17 starts, $1,650 each), Locum Tenens 11,440 over 4 of the 6 months ($520), Summit Physicians 600 a month (6 applications, no start: spend and no starts), text source Referral 150 a month and text source Indeed Sponsored 900 for the last 2 months (no applications, listed first). It then reads `AnalyticsService.GetSourceRoi` back and throws if Northwind Therapy's cost per start is not below Harborside Nursing's. The per-source counts come from `TicketSources` patterns; if those change, re-tune the amounts (the log prints one `ROI row` line per source). Summit Physicians has 6 applications, so it is NOT small-N suppressed; only Event (2) is.

## Chunk 70: personnel-file completeness (2026-10-29)

`Seeding/FileCompletenessStory.cs`, healthcare tenant only, LAST in `Finishing.Run` (after `SourceSpendStory`; no Rng). Every step is entered at a simulated instant in the past with `TenantSetup.Step` (the report judges by upload/review dates; about 6 audit rows end up out of sequence order). Phases: (1) five "Per diem" requisitions at Riverside / Gresham with 10 hires (`zz.first.last@example.com`, all ended, no rates); (2) a back-dated job-level BLS requirement on 53 jobs whose merged requirements were empty; (3) for every placement of the last 13 months a skills checklist, background check and every non-licence document, then deliberate gaps by `MonthPlan`; (4) "Fit test (N95)" added at Cascade Sound on 14 September; (5) read-back that throws unless last month's strata both have 5+ placements and a rate of 0.75 to 0.95. Seeded: Sep Travel 61 of 68, Per diem 6 of 8; 9 incomplete files; 4 Permanent unclassified. Side effects: heads on billing 100 to 110, fall-offs 7 of 138. Re-tune `MonthPlan` if the placement set changes. `ShowHcssMeasureIds` stays off.
