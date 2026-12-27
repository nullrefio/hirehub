# AGENTS.md

## What this is

The console host for `Nullref.HireHub.MockData`: reads configuration, calls
`MockDataSeeder.Seed`, prints the tenants, counts and logins. All seeding logic, what gets seeded, and
how history is backdated, lives in the library; see `../Nullref.HireHub.MockData/AGENTS.md`.
(Before 2026-09-26 this project was the seeder itself: one inline `Program.cs` creating "TestTenant"
with 7 candidates. That tenant is purged as a legacy demo tenant.)

## Running it

Run order against a new database: the migrations runner first, then this.

```
cd src
dotnet run --project Nullref.HireHub.DataStorage.Migrations
dotnet run --project Nullref.HireHub.MockData.TestHarness
```

Configuration (`StandardConfig`: appsettings.json → appsettings.development.json in Debug →
command line → environment; last wins):

| Key | Default | Meaning |
|---|---|---|
| `ConnectionString` | localhost/hirehub/postgres | Needs rights to create/drop schemas and roles |
| `MockData:Purge` | `true` | Drop + re-create the demo tenants (only those) |
| `MockData:Tenants` | all | Comma-separated subset, e.g. `"Cedar Grove Health"` |
| `MockData:RandomSeed` | 20260926 | Same seed = same shape of data |
| `MockData:ResumeStoragePath` | empty (off) | Set to the RestApi's `ResumeStoragePath` to seed PDF resumes |
| `MockData:EmailOutboxPath` | temp folder | Where the stories' candidate e-mails are written |
| `MockData:TokensFile` | `demo-integration-tokens.json` in the harness build output | Where the plaintext demo job-board API tokens (Cedar Grove) are saved; also printed at the end. Regenerated every run; gitignored |
| `MockData:DataProtectionKeysPath` | empty (machine default ring) | RestApi's `DataProtection:KeysPath`, so it can decrypt the seeded chat webhook addresses |

e.g. `dotnet run --project Nullref.HireHub.MockData.TestHarness -- --MockData:ResumeStoragePath=C:\hirehub\resumes`

Takes ~35 s. Exit code 0 on success, 1 on failure (the failing simulation step and its simulated time
are logged). Restart a running RestApi afterwards (it caches e-mail → tenant for a minute).

Logins: every staff account, password `test123456`, e.g. `alex.morgan@brightwater.example` (Admin),
`riley.chen@brightwater.example` (Recruiter), `priya.raman@brightwater.example` (Hiring manager),
`helen.brooks@cedargrove.example` (second tenant's Admin). The harness prints the full list.
