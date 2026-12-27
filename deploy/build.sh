#!/usr/bin/env sh
# Publishes the .NET apps and builds the website into deploy/out/. Run from anywhere.
# Needs the .NET 10 SDK, Node.js 24 and the Nullref.* NuGet packages (see src/nuget.config).
set -eu
here=$(cd "$(dirname "$0")" && pwd)
src="$here/../src"
out="$here/out"
rm -rf "$out"

publish() {
  dotnet publish "$src/Nullref.HireHub.$2/Nullref.HireHub.$2.csproj" -c Release -o "$out/$1"
  # Local settings files can hold secrets. Never ship them.
  rm -f "$out/$1"/appsettings.[Dd]evelopment.json "$out/$1"/appsettings.[Rr]elease.json
}

publish api RestApi
publish integrationapi IntegrationApi
publish mobileapi MobileApi
publish migrations DataStorage.Migrations
publish mockdata MockData.TestHarness

site_domain=$(sed -n 's/^SITE_DOMAIN=//p' "$here/.env" 2>/dev/null | tr -d '\r')
cd "$src/Nullref.HireHub.Website"
npm ci
SITE_BASE_URL="https://${site_domain:-localhost}" npm run build
cp -R dist/Nullref.HireHub.Website/browser "$out/web"
echo "Done. Next: docker compose up -d --build (from $here)"
