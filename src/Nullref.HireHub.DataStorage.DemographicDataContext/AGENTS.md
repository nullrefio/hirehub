# AGENTS.md

## What this is (Chunk 3, 2026-09-21)

A second, deliberately separate `DbContext` for one entity: `CandidateDemographic` — a
candidate's voluntary self-identification responses (TIER0-CHUNK3-SPEC.md §5, FEATURES.md §8.4).
It exists as its own project, own `DbContext`, own Postgres **schema** (`d_{tenantId:N}`, see
`SchemaNameFor` — parallel to `TenantDataContext.SchemaNameFor`'s `t_` prefix, same tenant id),
rather than as one more table in `TenantDataContext`, on purpose: this is a structural/permission
segregation boundary, not just a table. See `CandidateDemographic.cs`'s own doc comment for the
full segregation contract; the short version:

- Reachable ONLY through `Services.Core`'s `IDemographicDataService`, which deliberately does
  **not** derive from `ServiceBase`/take `IServiceConfiguration` — it constructs this context
  directly from a `DbContextOptions<DemographicDataContext>` singleton, injected only into that
  one service. No ordinary `ServiceBase`-derived service has a constructor path to this context
  at all — see `Services.Core/AGENTS.md`.
- `CandidateDemographic.CandidateId` is a plain, **unconstrained** `Guid` — deliberately not an
  EF foreign key (EF can't declare one across two `DbContext`s/schemas anyway, so this gets the
  "no FK reachable from any recruiting-role view" property FEATURES.md §8.4 asks for for free).
- **No per-tenant encryption key exists for this schema — repeated here because it's the single
  biggest open gap.** Nothing in this codebase does encryption at rest or key management of any
  kind yet. This delivers structural/permission segregation only, not cryptographic segregation.
  Real EEO self-identification data should not go into this store in production before that is
  designed and reviewed by someone with the authority to accept that risk.

## Mirrors `TenantDataContext` almost exactly

`.csproj`, `DemographicDataContext.cs` (constructor, `Create` factory, `OnConfiguring`,
`ConfigureConventions`, `OnModelCreating`, the `IModelCacheKeyFactory` implementation, the
`UseHireHubDemographicNpgsql<T>` extension), and `Entity/Migration.cs` are all deliberate
line-for-line mirrors of the equivalent `TenantDataContext` file, per the existing pattern of one
`Migration` entity copy per `DbContext` (confirmed against both `TenantDataContext` and
`AdminDataContext` before writing this one). Diverge from the mirror only for a reason specific
to this schema (the class name, the schema prefix, the migrations-assembly name) — anything else
drifting apart across the two contexts without a reason is a bug waiting to surprise the next
person who compares them.

## `CandidateDemographic.CandidateId` — set via constructor, not the property

`[PrimaryKeyExtended(clustered: false)] public Guid CandidateId { get; internal set; }` — the
`internal` setter means `Services.Core` (a different assembly) cannot assign it directly with an
object initializer (`CS0200`, caught by the build the first time `DemographicDataService`
actually constructed one). Fixed with a public constructor,
`public CandidateDemographic(Guid candidateId) : this() => CandidateId = candidateId;`, the same
pattern `AdminDataContext.Tenant`'s `Tenant(Guid id) : this() => Id = id.ThrowIfEmpty();`
already establishes for internal-set PK properties (CONVENTIONS.md §6) — keep using that pattern
for any future internal-set property another assembly needs to populate, rather than widening
the setter to `public`.

## `ResponsesJson` needs `[MaxLengthUnbounded]`

`ContextBase.CreateMappings` requires every string property to carry `[MaxLength]` or
`[MaxLengthUnbounded]` (the same validator `TenantDataContext/AGENTS.md` documents for a
different failure mode — nullability, on `AuditEntry.SequenceNumber`/`Hash`). `ResponsesJson` is
free-form jsonb text of unbounded length, so `[MaxLengthUnbounded]`, not a fixed `[MaxLength(N)]`.
Without it: `ContextConfigurationException: The entity CandidateDemographic must have all string
properties decorated with 'MaxLengthAttribute' or 'MaxLengthUnboundedAttribute'` — thrown from
`DemographicDataContext.OnModelCreating`, so it broke every test that disposed a `TestBase`
(which opens and `EnsureDeleted()`s this context too), not just demographic-specific ones. Same
"only a real context construction proves this, not a build" lesson as the sibling note in
`TenantDataContext/AGENTS.md`.

## Migrations: not yet generated (open item, see root AGENTS.md / ROADMAP.md)

The `Migrations/` folder here is empty. `dotnet ef` does not work against this repo from a Linux
shell (stale `obj/project.assets.json` from Windows) — the initial migration for this schema
must be generated on the actual Windows machine, the same limitation already true for
`TenantDataContext.Migrations`/`AdminDataContext.Migrations` (see `src/AGENTS.md`'s Linux build
workaround section). Flagged here explicitly so this doesn't drift the way Chunk 2's equivalent
note did.

## 2026-09-26 — no collation on the `jsonb` column

`ConfigureConventions` puts the `hirehub_ci` collation on every string property, including
`CandidateDemographic.ResponsesJson` (`jsonb`), and Postgres rejects that outright ("collations are
not supported by type jsonb"). So the `InitialCreate` migration could never apply, and **every real
tenant signup failed** at the demographic step. Fixed with `.UseCollation(null)` on that property, and
by correcting `InitialCreate` (+ Designer + snapshot) in place. Editing the migration is safe
because it could never have been applied anywhere. Found by the MockData seeder's first real-Postgres run.
Any future `jsonb` string property here (or in TenantDataContext) needs the same `UseCollation(null)`.
