#!/bin/bash
PGB=/usr/lib/postgresql/16/bin
pg_isready -h localhost -p 5439 >/dev/null || (su postgres -c "$PGB/pg_ctl -D /opt/pgdata -o '-p 5439' -l /opt/pgdata/server.log start" >/dev/null 2>&1; sleep 2)
export AWS_REGION=us-east-1 DOTNET_ROOT=/opt/dotnet PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:56186
export ConnectionString="Host=localhost;Port=5439;Database=hirehub;Username=postgres;Password=postgres"
export Jwt__SigningKey="example-staff-signing-key-not-a-secret-replace-before-any-real-use-000000" Jwt__CandidateSigningKey="example-candidate-signing-key-not-a-secret-replace-before-any-real-use-000"
cd /work/hh/src/Nullref.HireHub.RestApi && (setsid nohup dotnet run --no-build --no-launch-profile > /work/out/api.log 2>&1 &)
cd /work/hh/src/Nullref.HireHub.Website && (setsid nohup node node_modules/@angular/cli/bin/ng.js serve --port 4200 --host localhost > /work/out/ng.log 2>&1 &)
for i in $(seq 1 60); do curl -s -o /dev/null -m 2 http://localhost:56186/api/v1/auth/login && break; sleep 2; done
for i in $(seq 1 90); do grep -q -E "Local:|Error" /work/out/ng.log && break; sleep 2; done
