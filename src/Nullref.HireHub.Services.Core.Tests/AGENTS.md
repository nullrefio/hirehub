# AGENTS.md — Nullref.HireHub.Services.Core.Tests

Phase 2 addition. xunit test project for `Services.Core`, mirroring
`Nullref.Reference.DataStorage.Services.Core.Tests` (`C:\code\reference-app\src`) — same
package set (xunit, EF Core InMemory, Microsoft.NET.Test.Sdk, coverlet), same `TestBase` +
`GetService<T>()`/`SignInAs()` shape.

## What's different from northwindtherapy's version

- **Two databases, not one.** `IServiceConfiguration`/`ServiceConfiguration` here take
  `DbContextOptions` for BOTH `TenantDataContext` and `AdminDataContext` and open their own
  context instances from them (see `Services.Core/ServiceBase.cs`). `TestBase` builds two named
  EF Core InMemory databases up front (`tenant-{guid}` / `admin-{guid}`) and hands their
  `DbContextOptions` to `ServiceConfiguration` — every context anyone opens against those same
  options (including ServiceConfiguration's own internally-created ones) shares the same
  in-memory data. Use `OpenTenantContext()`/`OpenAdminContext()` to arrange fixture rows or
  assert on raw entity state from a test.
- **No MockData project.** HireHub has no `Nullref.HireHub.MockData` (northwindtherapy's
  `MockDataSeeder` equivalent) yet. `TestBase` seeds only what every test needs — the Permission
  catalog + default Roles, via the REAL `TenantSeedDataService.SeedAsync` (the same seeding a
  brand-new tenant gets at signup) — and exposes `AdminRoleId`/`RecruiterRoleId` for tests that
  need a role to assign. Anything beyond that (a Candidate, a Job, a Ticket, a second
  UserAccount, an existing Tenant/UserMapping row to collide with) is arranged by the test
  itself. A `MockData` project big enough to be worth factoring out is a follow-up, not done here.
- **`TenantProvisioningService.CreateTenantAsync` is only partially testable.** It calls the
  `DataStorage.Migrations` runner's `MigrateTenantAsync`, which needs a real Postgres connection
  — not available in this InMemory-only suite. Its Phase 2 validation/duplicate-rejection all
  runs BEFORE that call, though (see the method body), so
  `Features/Tenant/Services/TenantProvisioningServiceValidationTests.cs` covers every failure
  path directly; a true happy-path create is left for an integration-test pass against a real
  database (not attempted here).
- **`CheckPermissionFilter` is covered directly**, not through a full HTTP
  request/`WebApplicationFactory`. This project references `Nullref.HireHub.RestApi` (no cycle —
  RestApi does not reference this test project back) specifically to reach
  `Attributes/HasPermissionAttribute.cs`'s `CheckPermissionFilter`, constructed with a minimal
  hand-built `ActionExecutingContext` and a fake `IUserAccountService`. See
  `Attributes/CheckPermissionFilterTests.cs`.

## Status

35 tests, all passing (`dotnet test`), covering: Ticket status transitions across every
pipeline stage, CustomFieldValue create/update/get round-trips through Ticket, Ticket
`AssignedTo` filtering, TenantSeedDataService's Permission-catalog/Role seeding (including that
Admin gets every permission and Recruiter does not get management permissions),
TenantProvisioningService's validation + duplicate-tenant/duplicate-email rejection,
UserAccountService's UserMapping mirroring / password-policy / duplicate-email rejection /
effective-permission union / inactive-user lockout, RoleService's built-in-role edit guard, and
CheckPermissionFilter's four branches (no user, no tenant, lacks permission, has permission).

Run with:
```
cd Nullref.HireHub.Services.Core.Tests
dotnet test
```

## Messaging tests

`Features/Message/Services/MessageServiceTests.cs` covers both services (threads, dedupe, unread, archive,
author-only delete, 403/404, confidential jobs, notification throttle). `RetentionPurgeServiceTests` gained
a messaging-purge test. Written without a dotnet SDK, then run in the cloud workspace: full
`Services.Core.Tests` 835/835.

## Integration-client tests (Chunk 46b, 2026-09-30)

`Features/IntegrationClient/Services/`: `IntegrationClientServiceTests` (create/update/deactivate/activate, slug rules, duplicate slug, pipeline and recruiter
validation, tokens and last-seen from the Admin DB, a second tenant cannot see or change the first tenant's client and cannot collide on a slug),
`IntegrationClientCacheTests` (TTL, absolute not sliding, eviction, keyed by tenant and client, sweep), `IntegrationClientResolverTests` (active only, positive
results only cached). `TestBase.SeedIntegrationClient` seeds a client; the ApiToken tests bind every token to one and cover the new bound/unbound/unknown-client
paths. Full `Services.Core.Tests`: 972 passing (was 904).

## Integration job, posting and company tests (Chunk 46c, 2026-09-30)

`Features/Integration/Services`: `IntegrationServiceTestBase` (two clients "board-a"/"board-b", an Admin tenant row with slug `acme`, a services factory per
client with its own context object like the middleware does, `Push(...)` builder, seeds for native jobs, tickets and questions, and `BuildOtherTenant()` for
second-tenant isolation), `IntegrationJobServiceTests` (create/replace/replay, case-sensitive ids, `sourceUpdatedAt` stale/equal/newer/omitted, status to event
mapping, posting rules and the two coded 422s with nothing written, validation, isolation between clients, native ids and tenants, feed paging, status filter,
`updatedSince`, live application counts, `careerSiteUrl`), `IntegrationPostingServiceTests` (opt-in 403, visibility, `ownedByYou`, tombstones, questions,
paging; plus `IntegrationCompanyServiceTests`), `IntegrationExternalJobTests` (staff guard 409s, `IntegrationClientName` on Get/List, public list/detail
fields, the Indeed feed URL, `Submit` 409 `apply_on_source_site`). `IntegrationClientServiceTests` gained the `CanReadPostings` cases. Full run: 1055 (was 983).
EF InMemory ignores unique indexes and SQL translation: the feed queries and the create race were checked on real Postgres separately (see `src/AGENTS.md`).

## Integration candidate and audit-hash tests (Chunk 46d, 2026-09-30)

`Features/Integration/Services/IntegrationCandidateServiceTests` (create with source and reference, no automation fired via a recording trigger, email match and case, two clients
sharing one person, oldest of duplicates, replay writes no audit, last write wins across clients, phone not cleared, `sourceUpdatedAt` rules, email change and the 409, validation,
per-client views, 404 isolation for GET/resume/DELETE, a second tenant, delete and re-link, audit actors, resume types/sizes/file name). The base gained `Candidates(clientId)`, `TokenA/B` and
`RecordingTrigger`. `Features/Audit/Utilities/AuditEntryHasherTests` pins the back-compat rule (the pre-46d payload and a literal hash, old chains, mixed chains, tampering with actor columns,
sub-microsecond tolerance) and `Features/Audit/Services/AuditServiceActorTests` covers what `AuditService` writes. InMemory gives every audit row sequence number 0, so those tests
number rows by reflection. Full run: 1128 (was 1055); 1239 after Chunk 46e.

## Integration services are tested through the batch methods

The IntegrationApi writes only through batch routes, so the service tests of `Features/Integration/Services` should drive `UpsertBatch`, `DeactivateBatch`, `ReactivateBatch`, `SendInviteBatch`, `UnlinkBatch`, `UploadResumeBatch` and `WithdrawBatch` (a single item is a batch of one) and assert the per-item result (`Status` Created/Updated/Ignored/Failed, `Error.Code` and `Error.Status`) instead of an exception from the single-item method. The internal single-item methods (`Upsert`, `Deactivate`, `Withdraw`, ...) are what the batch falls back to when its one save is refused; call them directly only to exercise that fallback.

## Integration application tests (Chunk 46e, 2026-09-30)

`Features/Integration/Services/IntegrationApplicationServiceTests` (create, replay, conflicts, job/answer/blocklist rules, posting opt-in, feed, withdraw, status mapper against the DB
expression for every kind and milestone, candidate `applications` array, a second tenant, and the automation tests: `NoAutomationFires_...`, the rules still work for native
tickets, the time-based trigger is skipped) and `Features/Ticket/Services/TicketServiceIntegrationFieldsTests`. `IntegrationServiceTestBase` has `Applications(...)` and
`ApplicationViewBuilder()`; `Candidates()` now needs the view builder. The InMemory provider ignores unique indexes, so the create race is only covered on a real Postgres.

## Setup and template tests (Chunk 48, 2026-09-30)

`Features/Setup/Services/SetupServiceTests` (each status flag on its own: company logo/headline, another pipeline, a template pipeline made default, and every kind of edit to the
default pipeline; job created/posted through the real `JobService`; active-user count; `CareerSiteUrl` with and without `PublicSiteBaseUrl`, using an Admin tenant row and a real
`IntegrationCareerSiteLinks`) and `Features/Pipeline/Services/PipelineTemplateTests`. Full `Services.Core.Tests`: 1273.

## Chunk 51 -- email actions for hiring managers (2026-09-30)

`Features/StaffAction`: `StaffActionTestBase`, `StaffActionTokenServiceTests` and `StaffActionNotifierTests` cover hash-at-rest, expiry, replay, only-newest-link, forged/cross-tenant tokens, wrong user, revoked permission, deactivated user, separation of duties, confidential jobs, fail-closed on action failure, advance preconditions, recipient selection and no compensation in emails. Note: InMemory has no `ExecuteUpdate` or unique indexes, so the claim runs the load-and-save branch here.

## Chunk 50a -- reminders for overdue interview feedback (2026-09-30)

`Features/Feedback/Services/FeedbackReminderServiceTests.cs` (26 tests): the clock is the `nowUtc` argument, so each test names its own "now" relative to `End`. Covers not due / exactly due / repeat runs / many runs between the two due times / final reminder and no third / worker down past 3N / catch-up window / custom delay / disabled / no company / re-enable / Submitted vs Draft / cancelled / no kit / Hired-Rejected-Withdrawn / OnHold / deleted ticket / inactive user / recruiter copy / no base URL / failed send retried. InMemory ignores unique indexes, so the race path (`DbUpdateException`) is only covered by the real-Postgres check recorded in `PROGRESS.md`. `AutomationPollingBackgroundServiceTests` gained 3 tests for `PollFeedbackRemindersOnce` (independent of the other flags, one tenant failing does not stop the next, uncreated tenants skipped). `RetentionPurgeServiceTests` deep-tree test now includes a `FeedbackReminder` row; `CompanyServiceTests` +7.

## Chunk 50b tests (2026-09-30)

`Features/Chat` has shared fakes in `ChatTestSupport.cs` (`FakeSecretProtector`, `FakeChatSender`, `InstantRetryDelay`, `RecordingChatNotifier`, `ThrowingChatQueue`). Seed rows through `OpenTenantContext` before the service loads them, otherwise the shared service context returns stale tracked entities. `TestBase.GetTicketService(IChatNotifier)` builds the ticket service with a notifier.

## Pipeline workflow tests (2026-09-30)

- `TestBase` clears the `StageTransition` rows the tenant seed persists (a pipeline with no rows uses the on-the-fly defaults, and tests count/arrange rows themselves) and hands out a
  **permissive** `TransitionRuleEvaluationService` from `GetTransitionRuleEvaluationService()` (a private subclass overriding `IsMoveAllowed`/`EnsureMoveAllowed`), so `GetTicketService()`, the
  automation executor and the staff-action/integration test bases move tickets anywhere, as before. Tests of the workflow itself use `GetEnforcingTransitionRuleEvaluationService()` /
  `GetEnforcingTicketService()`. `AllowAnyMove(pipelineId?)` replaces a pipeline's rows with an any-to-any mesh ("Any move (test)") for a test that goes through a service built without the
  permissive evaluator; call it after the test has added its stages.
- `Features/Pipeline/Utilities/PipelineTransitionDefaultsTests` (each rule, missing kinds/milestones, order independence, name independence, no duplicates), `Features/Pipeline/Services/PipelineWorkflowTests`
  (seed persistence, `GetWorkflow`, on-the-fly vs persisted resolution, `IsMoveAllowed`, template rows, stage add/update/reorder sync, `WorkflowService.Create` materialise/adopt),
  `Features/Ticket/Services/TicketServiceWorkflowEnforcementTests` (`MoveStage` refusal/allow, 409 code and extensions, hire only from Offer, Hired terminal, `BulkMoveStage` per-ticket failure,
  `GetAvailableTransitions`). `TicketServiceWorkflowTests.GetAvailableTransitions...` was updated for the materialised rows. Written without a compiler: run the suite before trusting it.

## Chunk 52a tests (2026-09-30)

`Features/BoardSignals/`: `BoardStageTimeTests` (pure boundaries, target 4: 3 Within, 4 and 6 AtTarget, 6.001 and 7 Over; NoTarget for null/0/negative targets and OnHold/Hired/Rejected/Withdrawn; `IsStalled` vs Over; the enum is a value enum), `BoardSignalsServiceTests` (a positive and an absent case per field, the permission gates, and `ListSignals` vs `ListBoard` returning the same ticket ids for admin / tenant-wide / confidential / job-scoped viewers), `BoardSignalsQueryCountTests`, and the abstract `BoardSignalsTestBase` (a fixed `Now`, `SeedWorld`/`SeedTicket`/`SeedPanel`/... helpers; every timestamp is relative to it).

**Counting queries on InMemory:** the InMemory provider runs no SQL, so there is no command to intercept. `TestBase` gained a `protected virtual ConfigureTenantOptions(DbContextOptionsBuilder<TenantDataContextType>)` hook (called from its constructor; an override must not read its own fields). `BoardSignalsQueryCountTests` overrides it to `ReplaceService<IQueryContextFactory, CountingQueryContextFactory>()` (a subclass of EF's `InMemoryQueryContextFactory`, in an Internal namespace, `#pragma warning disable EF1001`), whose `Create()` runs once per query EXECUTION and bumps a counter kept in a `ConditionalWeakTable<DbContext, QueryCounter>`; only a context the test attached a counter to is counted, so seeding is not. It has to be set for ALL contexts of the test class: a service replaced later gets its own internal service provider and therefore its own, empty, in-memory store (found the hard way; an `AsyncLocal` counter also read 0). The harness test proves the counter counts (6 single reads = 6). What it does not prove is the SQL shape: that was checked by hand against a scratch Postgres 16 seeded with the MockData harness (about 26 `execute` statements per request, all list filters batched as `= ANY($1)`, the unread counts cross-checked against hand-written SQL for a user with a party).

**Baseline numbers:** in this container Services.Core.Tests was 1555 before 52a (not the 1502 in the 50b notes) and 1635 after (+80).

## Chunk 52c tests (2026-09-30)

`Features/Ticket/Services/TicketServiceBlockTests` (block sets reason, who and when; under 3 and over 280 characters refused, exactly 3 and 280 accepted; one Ticket+Update audit entry per block and per unblock; re-block replaces the reason; unknown id and confidential job without access are 404; confidential access works; a blocked ticket can still be moved and stays blocked; `Update` does not touch the flag; unblock clears; unblock of an unblocked ticket writes nothing), `Features/BoardSignals/BoardAutoHideAndBlockedTests` (`IsBlocked`/`BlockedReason` on the signals; auto-hide boundary on the shared helper with a fixed clock (13, 13.99 and exactly 14 days shown; 14.01 and 15 hidden) and through the signals query (13 and 14 shown, 15 hidden, Hired and Rejected); OnHold and Active never hidden; null setting hides nothing; no Company row = 14; `ListBoard` and `ListSignals` agree), `Features/Pipeline/Services/PipelineStageLimitTests` (`0 <= Min <= Max` on add and update, negatives, nulls, the model `Validate`), and additions to `CompanyServiceTests` (setting round trip, null vs default), `StaleCandidateAlertServiceTests` (Blocked column) and `CandidateTimelineTests` (`TicketBlocked` event only while blocked). `BoardSignalsTestBase.SetHideClosedAfterDays(int?)` sets the company setting. `BoardSignalsQueryCountTests` now seeds blocked tickets (every third) and five old Hired tickets that are hidden; it still asserts the same query count for 50 and 200 tickets (17), and the harness assertion compares against `ids.Count` because hidden tickets are no longer part of the board. `BoardSignalsServiceTests` StageTime terminal case sets the hide setting to null (its 40-day-old Hired/Rejected tickets would otherwise be hidden).

**Numbers:** Services.Core.Tests 1635 before 52c, 1692 after (+57), all passing.

## Chunk 52d tests (2026-09-30)

`Features/BoardSignals/BoardColorRuleSignalsTests` (rules only run in Rules mode; first rule by ordinal wins; a card matching no rule has no `ColorRuleId`; the viewer's `colorMode` overrides the company's; `JobColor` comes through), `BoardColorRuleServiceTests` (CRUD, a private view of someone else is not found, your own private view is refused, the cap of 10, ordinals, reorder including the parking step, unknown ids), `BoardColourSettingsTests` (palette normalisation, pill validation, company and job models), `BoardSignalsQueryCountTests` (Rules mode adds 1 + one query per rule and never grows with the tickets); the `SavedViewService` 409 for deleting or un-sharing a view in use is in `BoardColorRuleServiceTests`. `BoardSignalsTestBase` gained `SetColorMode`, `SeedJobView`, `SeedColorRule`, and builds the service with a real `TicketFilterEvaluator`.

**Numbers:** Services.Core.Tests 1692 before 52d, 1739 after (+47), all passing.

## Chunk 52e tests (2026-09-30)

`Features/BoardSignals/BoardSavedViewTests` (7, see `Services.Core/AGENTS.md`, Chunk 52e). `TicketServiceTests`: the two `List_WithSavedViewId...ThrowsArgumentException` tests are now `...ThrowsKeyNotFoundException`. No seeding tests: no default views are seeded.

**Numbers:** Services.Core.Tests 1739 before 52e, 1746 after (+7), all passing.


## Chunk 52f tests (2026-09-30)

`Features/Analytics/Services/StageFlowTests` (36 tests counting each theory case; the `StartOfDayUtc` Kind test included): the replay (counts per stage per day in pipeline order, A -> B -> A, a ticket created mid-range or after the range, moves after `to`, a ticket already in the funnel before the range, deleted tickets, skip rows, only the requested job, UTC midnight boundary to the tick), range validation (180 ok, 181 and `from > to` throw, one day, 180 entries), an empty job, the small-N rule at 4 / 5 / 6 tickets (N always shown, tickets who all left the funnel still count), confidential-job access (404 without access, ok with `ViewConfidentialJobs` or a role on the job, an ordinary job for any `ViewAnalytics` holder), the stage-duration maths (average, target, rolling average of 10 with `null` before the 10th, open stays excluded, A -> B -> A gives two stays, range by exit date, skip rows are not stays, deleted tickets and other jobs excluded, small-N at 4 / 5, a stage without target, a stage of another pipeline, range), and the guardrails (the point model has only the four expected properties; no demographic constructor dependency). `StageFlowQueryCountTests` (2) counts queries the same way `BoardSignalsQueryCountTests` does: 3 for either report, for 5 and for 60 tickets. Existing tests changed: `AnalyticsServiceTests`, `StaleCandidateAlertServiceTests`, `BoardSignalsServiceTests` build `AnalyticsService` with `GetJobAuthorizationService()`; the catalog test skips the two new path constants; the controller reflection test now expects 13 actions.

**Numbers:** Services.Core.Tests 1746 before 52f, 1785 after (+39), all passing.

## M2

`Features/MobileAuth/MobileAuthTestBase` plus tests for MobileAuth, MobileSession, Device and `TokenServiceTests` (EF InMemory: issue, rotate, reuse detection, expiry, deactivated user).

## Chunk 54a (2026-10-03, not compiled or run)

`Features/Assignment/AssignmentRulesTests` (pure) and `AssignmentServiceTests` (create-from-hire, idempotency, no dates, extension history, edges, end early, cancel, rate stripping and 403, visibility; uses the fixed-clock subclass `FixedClockAssignmentService`). `BoardSignalsTestBase.SeedAssignment`. Radar seam tests in `CredentialExpiryRadarServiceTests` replaced the old "StaysFalse" test. `TestBase.GetTransitionEffectExecutionService` and `TransitionEffectExecutionServiceTests.BuildService` pass the new `IAssignmentService`.

Follow-up (2026-10-03, not compiled or run): `EndEarly` tests assert `PlannedEndDate` (including after an extension; null when not ended early or when cancelled); `UserAccountServiceTests` assert the built-in Admin holds every permission even when its stored list lacks `ViewRates` and that Recruiter lacks it; `TenantSeedDataServiceTests.Seed_AdminRoleHoldsEveryPermission`.

## Chunk 54b (2026-10-03, not compiled or run)

`Features/Assignment/AssignmentTimelineRulesTests` (pure) and `AssignmentTimelineServiceTests` (clock 2026-09-30 via `FixedClockTimelineService`; rows and bars, window edges, cancelled left out, early end keeps its plan, extension original end, marker placement and `DaysBeforeEnd` at the inclusive bar edges, lapsed credential, finished bars without markers, e-mail matching across candidate rows, job start marker, radar horizon, facility and recruiter filters, caps (18 months, 200 rows), confidential and job-scoped visibility, `CanExtend`, no money fields by reflection and on the JSON). The tests build `CredentialExpiryRadarService` for real.

## Chunk 54c (2026-10-03, not compiled or run)

`Features/Assignment/RedeploymentRulesTests` (pure: look-ahead 1 to 90, window edges 0/28/29/-1, ended early and cancelled excluded, start bonus at 0/1/3/21/22, licence term from `LicenceStateModel`s (Chunk 53c: valid and still valid on the last day only), effective availability, reasons) and `AssignmentRedeploymentServiceTests` (clock 2026-09-30 via `FixedClockRedeploymentService`; window edges and order, top three and ranking with the start term, no-start-bonus edge, licence ranking, own availability beats the current job's specialty, closed and current job never offered, in-pipeline marker, confidential and job-scoped visibility, no money or demographic property by reflection and on the JSON, redeploy creates one `Redeployment` ticket and audits, idempotent, same_job / job_closed / assignment_cancelled / 404, outcome logged/trimmed/audited/newest shown/500-character limit). Automation: `AutomationTriggerServiceTests` (once per ticket even after an extension, each N its own rule, cap, outside-window tickets not counted, rule validation) and `AutomationPollingBackgroundServiceTests` (fires for the edge/last day only, not ended early/cancelled/over/not started, kill switch, job scope; the spy now records the trigger kind). `RetentionPurgeServiceTests` removes the outcome rows with the assignment.

## Chunk 55a: My Desk tests (2026-10-03, NOT compiled or run)

`Features/Desk/DeskRulesTests` (pure week edges, window, trend) and `DeskServiceTests` (extends `RecruiterMobileTestBase`; builds `DeskService` with `GetService<DeskService>(GetJobAuthorizationService(), BuildUserAccounts(), BuildToday(), GetService<CredentialExpiryRadarService>(GetJobAuthorizationService()))`). Two landing-page tests were added to `Features/UserAccount/Services/UserAccountServiceTests`. The sibling count in the root AGENTS.md was not updated because none of these has run.

## Chunk 55c: job-board yield tests (2026-10-03, NOT compiled or run)

`Features/Analytics/Services/SourceYieldRulesTests` (Classify theory, SourceName, SourceKey, Summarise ordering and small-N) and `SourceYieldTests` (reach rule incl. skipped rows and rejected-after-interview, no-history ticket, source naming, same-named clients, sort order, small-N at 4 versus 5, specialty filter, date-range edges, over 366 days and backwards range, deleted tickets, empty tenant, confidential job with permission and with a role grant). Counts not stated: nothing was run.

## Chunk 55b: recruiter conversion tests (2026-10-03, NOT compiled or run)

`Features/Analytics/Services/RecruiterConversionRulesTests` (pure: `Attribute` boundaries and fallbacks, `Ratio` rounding, `Summarise` small-N, name placeholder, sort order) and `RecruiterConversionTests` (service, in-memory: seeds a pipeline, users, `JobRecruiterHistory` spans and tickets with explicit days; covers recruiter changed mid-ticket, change at the exact boundary, first entry only, entries before the range, skipped rows, small-N, team totals, date-range edges, 366-day limit, sort order, confidential jobs). Counts not stated: nothing was run.

## Chunk 55d: demand and openings-flow tests (2026-10-03, NOT compiled or run)

`Features/Job/Utilities/JobLocationStateTests`, `Features/Analytics/Services/DemandRulesTests`, `OpeningsFlowRulesTests` (pure) and `DemandFlowTests` (grouping, Unknown state, closed and reopened openings, 422s, confidential jobs, weekly series, range limits, empty tenant). `AnalyticsServiceTests` has a reflection test that counts `AnalyticsController` `[HttpGet]` actions; it was stale (13) and now says 17 with the path-constant exclusions for SourceYield, RecruiterConversion, Demand and OpeningsFlow. Nothing here was compiled or run; the .cs and .csproj files in this project have mixed line endings, so check before a scripted edit.

## Chunk 53c (2026-10-03, not compiled or run)

`Features/CandidateCredential/LicenceStateRulesTests` (pure: NLC list shape and the "not verified" guard, compact expansion, a non-member home state, expired, DEA/CDS left out, precedence, `JobLocationState` reuse), `LicenceStateServiceTests` (extends `CredentialReadinessTestBase`) and `LicenceStateFilterTests` (evaluator Equals/In/NotEquals, an expired licence excluded but still drawn, a saved view through `SavedViewTicketFilter.Apply`, a board chip through `ListSignals(Now, null, view)`, node validation, candidate list `LicensedIn`). `AssignmentRedeploymentServiceTests` gained a compact-licence case and an unverified-licence case. Not compiled or run.

## Chunk 57a (2026-10-08, run in the cloud container)

`Features/Client/ClientServiceTests` (CRUD, validation, unique name and facility per client, primary demotion, retire, list counts with confidential and visibility rules), `FacilityResolverTests` (external id, case-insensitive name, client hint, create, batch names a facility once, adopts an external id), `JobFacilityTests`, `AssignmentFacilityTests` (id wins over text, null leaves, `ClearFacility`, retired facility refused unless already chosen, suggestion copies the id), `IntegrationFacilityTests` (bare `facility` string still accepted, `facilityExternalId`, refused push stages nothing, a batch creates one facility). 47 tests, all pass. `TenantSeedDataServiceTests` expects `ManageClients` on the Recruiter role; `RetentionPurgeServiceTests` proves a candidate purge leaves clients, facilities and contacts alone. Suite at this point: 3234 tests, 7 failing, the same 7 as at HEAD.

## Chunk 58a (2026-10-08, run in the cloud container)

- `Features/Submittal/SubmittalServiceTests.cs`: create (picked contact, fallback to the facility's then the client's primary, validation codes, no-facility job), rates (stripped on read, 403 on write, dropped by `CreateFromMove`), confidential job = 404, list order and header, status stamping (answer stamps, Sent clears, Withdrawn keeps), `StageMilestoneOrder`, `SubmittalRules`, every template's stage and its effect on forward arrows only, `MoveStage` writes exactly one submittal / none when the stage is skipped or the card moves back / refuses a bad contact or a rate without ViewRates and leaves the ticket put, board signal, default transitions.
- Extended: `DeskServiceTests` and `RecruiterConversionTests` (with and without the stage), `CredentialsReadyPolicyTests` (guard on `ClientSubmitted`), `RetentionPurgeServiceTests`. `TestBase.GetTransitionEffectExecutionService` passes a real `SubmittalService` (`GetSubmittalService()`); `PipelineTemplateTests` / `StarterCatalogTests` expect the new stage.
- Results: 3275 total, 7 failed, the same 7 as at HEAD (assignment visibility, `AuditServiceLogManyTests` x2, `BoardAutoHideAndBlockedTests`, `BoardColourSettingsTests`, `IntegrationApplicationServiceTests` x2).

## Chunk 57c (2026-10-09)

New: `Features/CandidateCredential/CredentialRequirementRulesTests`, `ClientCredentialRequirementServiceTests`, `Features/BoardSignals/ClientCredentialReadinessTests` (union, precedence, facility vs client-wide, job without facility). Changed: `SummaryServiceTests` (four tests, `RequireFromClient`), `BoardSignalsQueryCountTests` (comment). The in-memory provider does not enforce the NULLS NOT DISTINCT index, so duplicate protection is tested through the service's own check.

## Chunk 58c (2026-10-09)

New: `Features/Submittal/SubmittalDuplicateTests` (and `SubmittalDuplicateRulesTests` in the same file). Changed: `CompanyServiceTests` (the two settings), `SubmittalListTests` and `TestBase.GetSubmittalService()` (the service constructor takes the transition-rule service). Tests that go through `Create`, the move or the engine seed submittals relative to the real clock; the window edges are tested on `SubmittalDuplicates.Find` with a fixed `nowUtc`.

## Chunk 59a (2026-10-09, run in the cloud container)

`Features/Ticket/TicketGridServiceTests` (19; derives from `CredentialReadinessTestBase`, uses a `FixedClockGridService` subclass that overrides `NowUtc`): grid ids equal the board's for no filter, a view, a client, a facility and view plus client; five viewer kinds (as `BoardSignalsServiceTests`, with its `GrantJobRole` helper); signal chips; the colour rule only in Rules mode; licence and availability need tenant-wide ViewCandidates. A card in a stage with target 4 is AtTarget up to 1.5x, so use 7 days for Over. A licence test needs the credential type's category set to License and `SaveChanges()`. `daysInStage` with no suffix sorts ascending. `TicketServicePatchFieldsTests`, `SavedViewGridStateTests`, `Features/Ticket/Utilities/TicketGridColumnsTests` (also the chip rules).

## Chunk 59c (2026-10-09, run in the cloud container)

- `Features/Export`: `CsvExportWriterTests` (escaping, injection guard, `Unsanitize` round trip, BOM, cap), `ListCsvTests`, `TicketGridCsvTests`, `AnalyticsReportTablesTests` (every key has a mapper; suppression text), `ExportServiceTests` (on `CredentialReadinessTestBase` with a fixed-clock `ExportService`: audit entry per export, rates only with ViewRates, confidential job left out, suppressed rows kept).
- Adding an `[HttpGet]` to `AnalyticsController` changes two pinned numbers in `AnalyticsServiceTests` (action count 18, and `ExportPath` is not a catalog path).
- The suite is 3579 tests with the same 7 failures as before 59c.

## Chunk 59b (2026-10-09, run in the cloud container)

- `Features/Hotlist/HotlistRulesTests` (one-target rule, move arithmetic, slug) and `HotlistServiceTests` (CRUD, ownership and sharing, add / remove / move, the confidential-job and job-scoped-grant visibility, email, export, the check constraint through `IDesignTimeModel`); `ExportServiceTests` gained the `IHotlistService` constructor argument and two hotlist export tests.
- Seeded rows need `SaveChanges()` before the service reads them. A tuple `Assert.Equal` with a `List` member compares the lists by reference: assert each list on its own.
- The suite is 3634 tests with the same 7 failures as before 59b.

## Chunk 60a (2026-10-09, run in the cloud container)

- `Features/BoardSignals/SlaClockTests` (pure rules and boundaries), `BoardSignalsSlaClockTests` (the signals at fixed days in stage; submittal windows), and Due first cases in `Ticket/TicketGridServiceTests`. `TicketGridCsvTests` builds every built-in column, so a new `TicketGridColumns.BuiltIn` entry changes its expected headers and cells.
- `BoardColourSettingsTests.EveryPillOfThe52bPriorityListHasAMemberWithADisplayName_InPriorityOrder` was stale (14 expected); it now expects 16 pills, so the suite is 3682 tests with 6 failures (it was 7).

## Chunk 60b (2026-10-09, run in the cloud container)

- `Features/Queue/QueueRulesTests` (pure) and `QueueServiceTests` (base `CredentialReadinessTestBase`; `FixedClockQueueService` overrides `NowUtc`; local `SeedTicketAt` / `SeedConversation` / `SeedMessage` / `SetRecruiter` helpers because `RecruiterMobileTestBase` lacks `SeedType` / `Give` / `SetEmail`): each rule's boundaries, one row per ticket, due order, counts equal list lengths for all seven queues, visibility, mine, client scope, paging and the credential/ending-soon gate. `SavedView/Services/SavedViewQueuePinTests`.
- A duration of 25 hours prints as "1d" in the detail sentence; assert the day wording.
- The suite is 3724 tests with the same 6 failures as before 60b.

## Chunk 62a (2026-10-09, run in the cloud container)

- New: `SpreadRulesTests` (pure: rate on a day, mid-assignment change, hourly vs weekly, bands, grouping), `SpreadReportTests` (DB-backed on `BoardSignalsTestBase`: small N, permission refusal, recruiter attribution, validation). Extended: `AssignmentServiceTests` (extension rates, nulling), `AssignmentTimelineServiceTests` (margin bands), `DeskServiceTests` (tile), `AnalyticsReportTablesTests`, `ExportServiceTests`.
- The suite is 3784 tests with the same 6 failures as before 62a. Do not assert a bare number inside serialized JSON (GUIDs contain digits); assert `"NewBillRate":80`.

## Chunk 62b (2026-10-09, run in the cloud container)

- New: `Features/RecruiterTarget/RecruiterTargetRulesTests` (pure: effective dating, personal over team default, zero rows, range scaling, percent, status), `RecruiterTargetServiceTests` (base `TestBase`; a `ClockedService` subclass overrides `NowUtc`; ViewRates rule for spread rows with `SignInAsUserWithPermissions`; audit rows). Extended: `DeskServiceTests` (target on the tiles, none, future row, zero row, someone else's row, spread target needs ViewRates), `RecruiterConversionTests` (range scaling, personal override, mid-range start, suppressed row keeps its target without a result, Unassigned has none).
- The suite is 3822 tests with the same 6 failures as before 62b.

## Chunk 61 (2026-10-09, run in the cloud container)

- New: `Features/Calendar/CalendarRulesTests` (window, types, titles, ordering) and `CalendarServiceTests` (each source, range limit, visibility incl. confidential jobs and ViewCandidates, mine, time zone day edges, unscheduled). Uses the `CredentialReadinessTestBase` helpers and the fixed clock 2026-09-30 12:00 UTC.
- The suite is 3848 tests with the same 6 failures as before 61.

## Chunk 63a (2026-10-09, run in the cloud container)

- New: `Features/Analytics/Services/CrossTabRulesTests` (pure) and `CrossTabTests` (base `TestBase`, one pipeline Applied/Interview/Hired, `SeedFacility`, `SignInAsUserWithPermissions` for the confidential rule). Extended: `AnalyticsReportTablesTests` (keys list and audit id ...0011, `ForCrossTab`), `ExportServiceTests` (cross-tab export audited).

## Chunk 63b (2026-10-09)

- `OpeningsFlowRulesTests` has four mean-age tests (single opening, closed opening drops out, running week uses now, nothing open is null); `AnalyticsReportTablesTests` checks the two appended openings-flow columns.

## Chunk 63c (2026-10-09)

- New: `Features/Analytics/Services/TimeToFillChartRulesTests` (pure) and `TimeToFillChartTests` (base `TestBase`; `Seed(withSubmitted)` builds Applied/[Submitted to client]/Hired; `SeedHire(world, job, applyDay, hireDay, submitDay?, skippedHire?)`; the confidential rule via `SignInAsUserWithPermissions`). Extended: `AnalyticsReportTablesTests` (keys list, audit id ...0012, `ForTimeToFillChart`), `ExportServiceTests` (export audited), `AnalyticsServiceTests` (21 actions, `TimeToFillChartPath` excluded from the catalog check).

## Chunk 63d: weekly digest (2026-10-09)

- `Features/ScheduledDigest/`: `ScheduledDigestRulesTests` (pure) and `ScheduledDigestServiceTests` (build with `GetService<ScheduledDigestService>` and a `FakeEmailSender` / `RecordingChatNotifier`; a subclass overrides `NowUtc`). `UserAccount.Email` is required, so an owner "with no e-mail" cannot be set up in a test. The poll-loop tests are in `AutomationPollingBackgroundServiceTests` (`RecordingScheduledDigestService`).

## Chunk 63e: wallboard (2026-10-09)

- `Features/Wallboard/`: `WallboardRulesTests` (pure) and `WallboardServiceTests` (built with `GetService<WallboardService>(GetJobAuthorizationService(), BuildUserAccounts(), stubQueues)`; seeds with the Desk test helpers' pattern: `AddStage` with a milestone, then a ticket with one transition). A second staff member is made with `SignInAsUserWithPermissions` and then `SignInAs(viewer)` again.

## Chunk 63f: compare (2026-10-09)

- **Four candidates (2026-10-11):** boundary tests for the 2 to 4 limit: `TheQuery_AcceptsTwoToFourDifferentTickets`, `TheLimits_AreTwoAndFour`, `TheQuery_RefusesFiveTickets`, `FourTickets_AreAllowed_InTheOrderAsked`, and five tickets in `TooFewOrTooManyTickets_AreAValidationError`.
- `Features/TicketCompare/`: `TicketCompareRulesTests` (pure) and `TicketCompareServiceTests` (extends `BoardSignalsTestBase`; builds `TicketCompareService` from `TicketGridService` + `SubmittalService`; `ScorecardSubmission` needs a `Scorecard.Name`; `SeedPanel` makes the kit and the participants, `SeedRatedScorecard` adds the ratings).

## Retention, locks and kiosk tests (2026-10-11)

Retention contact tests live in `RetentionPurgeServiceTests` (backdate via `RetiredAt`, not ModifiedTimestamp). `DistributedLockServiceTests` covers the in-memory lock; digest tests register a singleton lock. `WallboardKioskServiceTests` asserts hash-only storage and 404s. Spy `IQueueService` stubs must implement `GetKioskCounts`.
