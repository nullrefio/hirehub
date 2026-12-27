# Deploying HireHub

A starting template using Docker Compose. Adapt it to your own host.

## You need

- On the build machine: .NET 10 SDK, Node.js 24, and the `Nullref.*` NuGet packages (see `src/nuget.config`). The build fails without them.
- On the server: Docker with Compose.
- For a public site: DNS records for `yourdomain`, `integration.yourdomain` and `mobile.yourdomain`, and ports 80 and 443 open.

## Steps

```bash
cd deploy
cp .env.example .env    # then fill it in
./build.sh              # Windows: run in Git Bash
docker compose up -d --build
```

To build on one machine and run on another, copy the whole `deploy/` folder (including `out/`) to the server.

## Demo data (optional)

Set `DEMO_PASSWORD` in `.env`, then:

```bash
docker compose run --rm --build demo-data
```

This drops and re-creates the demo workspaces only.

## Before real use

- Keep `DEMO_SITE=false`.
- Back up the `pgdata` and `appdata` volumes.
- Postgres is not published outside Docker. Leave it that way.
- The Integration API rate-limits by client address and trusts only local proxies, so behind Caddy all callers share one limit. Set the known proxy network if that matters.
