# Running HireHub end to end in the cloud workspace (Linux)

The shell on the user's machine has no .NET, no Postgres and a full disk, so the build, database, API, website and tests run in the cloud workspace on a copy of the repo. Verified 2026-10-25.

## Setup
1. .NET 10: `dotnet-install.sh --channel 10.0 --install-dir /opt/dotnet`; Postgres 16 from apt (`initdb`, port 5439, user postgres/postgres); `create collation hirehub_ci (provider=icu, locale='und-u-ks-level2', deterministic=false)` in `template1`.
2. Copy `src/` (without `Nullref.HireHub.Mobile`, `node_modules`, `bin`, `obj`, `dist`) into the workspace, with the pinned `Nullref.Docuparse.*` `.nupkg` files from `C:\code\nullref-nuget`; point `nullref-local` in `src/nuget.config` at the copied folder. The other `Nullref.*` packages restore from `https://nuget.nullref.io`.
3. `dotnet build src/Nullref.HireHub.slnx`; migrate (run `Nullref.HireHub.DataStorage.Migrations` FROM ITS OWN FOLDER with `ConnectionString` in the environment), then run `Nullref.HireHub.MockData.TestHarness` the same way.

## Linux gotchas (these were the long-standing "baseline" failures)
- The repo's settings files are `appsettings.development.json` (lowercase). Linux does not load them as `appsettings.Development.json`, so `FakeAws=true`, `EmailOutboxPath` and the JWT signing keys never apply. For the tests set `FakeAws=true` in the environment (the in-memory test config is applied too late for installers that read it at registration). For the API set `Jwt__SigningKey`, `Jwt__CandidateSigningKey`, `EmailOutboxPath` and `ConnectionString` as environment variables, or copy the file to `appsettings.Development.json` in the workspace copy ONLY for RestApi (copying it for a project that already ships the lowercase file gives NETSDK1022 duplicate Content items, and a copy left in RestApi breaks the Services.Core.Tests build).
- Never `pkill -f <pattern>` with a pattern that appears in your own command line; it kills the calling shell.
- Without `FakeAws=true`: IntegrationApi.Tests 78 failed, MobileApi.Tests 36, RestApi.Tests 26.

## Browser pass
`stack.sh` starts Postgres, the RestApi (56186) and `ng serve` (4200, proxying `/api`). `e2e.mjs` (playwright-core + the pre-installed Chromium in `/opt/pw-browsers`) signs in as `alex.morgan@brightwater.example` / `test123456`, visits every staff route, opens a candidate and a job, checks the board, checks the signed-out redirect and records any API response >= 400.
