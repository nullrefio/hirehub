# AGENTS.md — Nullref.HireHub.Geo

Pure class library (no HireHub project reference, no EF, no network) created in Chunk 68a (`DATA-INSIGHTS-CHUNK68-SPEC.md`).
It turns a US ZIP into a point and two points into a distance. Referenced by `Nullref.HireHub.Services.Core` only; the hosts
get it transitively and `Include<IZipCentroids>()` it so the installer scan reaches this assembly.

> Keep this file current (see `src/AGENTS.md`). Record progress in `ROADMAP.md`.

## Contents

| File | What |
|---|---|
| `GeoPoint` | `readonly record struct (Latitude, Longitude)` in degrees |
| `GeoMath` | `EarthRadiusMiles` 3958.8, `DistanceMiles(a, b)` (haversine), `RoundMiles` (away from zero), `BoundingBox(center, miles)` (lat/lon SQL pre-filter; the exact test is `DistanceMiles`; no antimeridian wrap, whole globe in longitude near a pole) |
| `UsZip` | `Normalize` (`12345` / `12345-6789`, accepts `123456789`, trims; else null), `Zip5` (the 5-digit key, also from free text such as `Facility.PostalCode`), `IsWellFormed`. Shape `^\d{5}(-?\d{4})?$`, ASCII digits only |
| `IZipCentroids` | `Find(string? zip)` (`GeoPoint?`: null when malformed or not a ZCTA), `Count`, `SourceVintage` |
| `ZipCentroids` | `Shared` (lazy, `ExecutionAndPublication`), `FromStream(gzipCsv)` (tests and the loader; throws `InvalidDataException` on a malformed or duplicate line or a row count that disagrees with the header). Storage: `Dictionary<int, (float, float)>` keyed by the 5 digits as an int |
| `GeoInstaller` | `IServiceInstaller` (not `ServiceInstallerBase`, which lives in Infrastructure): `AddSingleton<IZipCentroids>(ZipCentroids.Shared)` |
| `Data/zcta-centroids.csv.gz` | the embedded resource (logical name `Nullref.HireHub.Geo.zcta-centroids.csv.gz`) |

## The data

- Source: Census **2026 ZCTA Gazetteer**, `2026_Gaz_zcta_national.txt` from
  `https://www2.census.gov/geo/docs/maps-data/data/gazetteer/2026_Gazetteer/2026_Gaz_zcta_national.zip` (952,131 byte zip, txt dated 2026-09-08). Public domain (US government work).
- Pipe-delimited in 2026 (older vintages tab-delimited). Columns `GEOID|GEOIDFQ|ALAND|AWATER|ALAND_SQMI|AWATER_SQMI|INTPTLAT|INTPTLONG`; used: `GEOID`, `INTPTLAT`, `INTPTLONG`. **No city, no state**: a ZIP gives coordinates only.
- Resource: **33,791** ZCTAs (50 states, DC, Puerto Rico), 341,599 bytes gzipped, five decimals (about 1 m), built 2026-10-29. Header line: `# source=… url=… rows=33791 built=2026-10-29`.
- Rebuild: `python3 -I scripts/geo/build_zcta_centroids.py <zip or txt> [output]` (default output is this project's `Data/zcta-centroids.csv.gz`). Keep the download in its own empty folder, never run the script inside it. Output is sorted, gzip mtime 0, so the same input gives a byte-identical file. Update the numbers above when the vintage changes. `*.gz` is `binary` in `.gitattributes`.

## Rules and gotchas

- A well-formed ZIP that is not a ZCTA (PO-box-only ZIPs, `99999`) returns null: callers treat it as "Unknown location". No nearest-ZIP or prefix guess.
- ZCTAs are not USPS ZIPs, and a centroid-to-centroid distance can be off by several miles in a large rural ZCTA. Distances are straight-line, never driving.
- `ZipCentroids.Shared` is the one instance; existing hand-built services use it statically (the `FacilityLookup` precedent), new services take `IZipCentroids` by injection.
- Tests: `Nullref.HireHub.Geo.Tests` (checked distances from Portland 97201, bounding box, normaliser table, loader failures, installer).

## Wiring notes (2026-10-29, lead)

- Lives in `src/Nullref.HireHub.Geo`; the build script is `scripts/geo/build_zcta_centroids.py` at the repo root (run with `python3 -I`; the ZCTA Gazetteer zip is not committed). Ship the `.gz` as a binary: the cloud shipping script rewrites line endings, so binaries are committed directly.
