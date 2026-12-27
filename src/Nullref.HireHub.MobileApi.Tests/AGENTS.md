# AGENTS.md — Nullref.HireHub.MobileApi.Tests

xunit tests over the REAL `Nullref.HireHub.MobileApi` `Program` (`WebApplicationFactory<Program>`, real JWT schemes and fallback policy) against in-memory Admin
and Tenant databases.

> Keep this file current (see `src/AGENTS.md`).

- References ONLY the MobileApi project, never RestApi (both expose a global `Program`).
- `MobileApiFactory` swaps the Npgsql contexts for in-memory ones, sets the `Mobile:*` config and adds this assembly as an application part so `ProbeController`
  (test-only, no authorization attribute, hidden from Swagger, `api/v1/probe`) can prove the fallback policy.
- `HostEndpointTests`: app-config, ping and health are anonymous; the probe is 401 (with no token and with a garbage Bearer).
- `ArchitectureTests`: controllers derive from `ApiControllerBase`; the anonymous controller list; no hosted services; no RestApi reference.
- `OpenApiDocumentTests.OutputApi` writes `src/Nullref.HireHub.MobileApi/openapi-v1.json` (Debug rewrites it, Release fails if it is stale).

## M2

`MobileAuthTestSupport` builds a factory per test (in-memory DBs, Development JWT keys: install-time config is read before the factory's configuration). `AuthEndpointTests` (login, refresh rotation, reuse, logout, deactivated user, lockout, cross-side 401) and `RecruiterEndpointTests`. Unmatched routes return 401 (fallback policy), so cross-side candidate checks wait for M3 routes.
