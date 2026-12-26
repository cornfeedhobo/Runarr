# Validation guide

Use an isolated Linux x64 checkout after the build paths in [the plan](plan.md) are fixed. Run commands from the repository root in Bash. Use .NET SDK 10.0.405, Node 22, Yarn Classic, Python 3, curl, jq and Chrome with a compatible ChromeDriver. The automation harness can stop other Runarr processes and uses port 9797. Use a disposable environment without real app credentials or reachable production services.

## Build and run the suites

Start with no Runarr database environment overrides. Keep ports 9797 and 19797 free. Build Debug with the paths expected by the test runner and the UI mapper.

```bash
set -euo pipefail
test -f src/Runarr.sln
dotnet --version
yarn install --frozen-lockfile
yarn lint
yarn run build --env production
dotnet build src/Runarr.sln -c Debug -p:Platform=Posix \
  -p:RuntimeIdentifiers=linux-x64 -p:AppendRuntimeIdentifierToOutputPath=false
test -x _output/net10.0/Runarr
test -f _output/UI/index.html
test -f _tests/net10.0/Runarr.Core.Test.dll
dotnet test _tests/net10.0/Runarr.*.Test.dll \
  --filter 'TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=AutomationTest&TestCategory!=IntegrationTest'
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'TestCategory!=ManualTest'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'TestCategory!=ManualTest'
```

Require passing tests and a nonzero test count for each intended suite. Inspect the migration, provider, command, housekeeping, API and Jobs cases specifically. The existing `test.sh` exit code alone cannot establish success.

For PostgreSQL, use a disposable server and a test role allowed to create and drop temporary databases. Provide the role password through the environment. Keep test logs private. The database fixtures create unique names and drop their test databases.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
```

Confirm the new migration fixture actually ran against each engine. Compare its assertions to the [upgrade fixture](data-model.md).

## Start a fresh host

Use a temporary data directory. The following exports are for this shell and its child process. Leave this terminal open. Stop the instance with Ctrl+C before restarting against the same directory.

```bash
umask 077
data=$(mktemp -d)
export Runarr__Server__BindAddress=127.0.0.1 Runarr__Server__Port=19797
export Runarr__Auth__ApiKey=$(python3 -c 'import secrets; print(secrets.token_hex(16))')
printf 'X-Api-Key: %s\n' "$Runarr__Auth__ApiKey" > "$data/test-header"
printf 'Test directory %s\n' "$data"
_output/net10.0/Runarr -nobrowser -data="$data"
```

In a second terminal at the repository root, set `data` to the printed directory. Use the following checks after startup and any required initial sign-in setup. The key is read from the private header file.

```bash
set -euo pipefail
base=http://127.0.0.1:19797
header="${data:?Set data to the printed test directory}/test-header"
curl -fsS -H "@$header" "$base/api/v1/system/status" | jq -e '.version != null'
curl -fsS -H "@$header" "$base/api/v1/applications/schema" |
  jq -e 'map(.implementation) | unique | length == 7'
curl -fsS -H "@$header" "$base/docs/v1/openapi.json" > "$data/openapi.json"
jq -e '.paths | has("/api/v1/applications/testall")' "$data/openapi.json"
diff -u <(jq -S '.paths | keys' src/Runarr.Api.V1/openapi.json) \
        <(jq -S '.paths | keys' "$data/openapi.json")
for path in indexer indexerproxy indexerstats indexerstatus appprofile search history \
            downloadclient config/downloadclient customfilter indexer/1/newznab indexer/1/download; do
  test "$(curl -sS -H "@$header" -o /dev/null -w '%{http_code}' "$base/api/v1/$path")" = 404
done
for name in ApplicationIndexerSync IndexerDefinitionUpdate CleanUpHistory ClearHistory; do
  test "$(curl -sS -H "@$header" -H 'Content-Type: application/json' \
    -d "{\"name\":\"$name\"}" -o /dev/null -w '%{http_code}' "$base/api/v1/command")" = 400
done
```

Check the complete [surface contract](contracts/surface.md) against the published paths and schemas. Include numeric feed and download aliases in an authenticated browser session. Confirm neither produces HTML success. Invalid commands must never enter the queue.

## End-to-end acceptance

1. **SC-001 and SC-002** — Open the root on desktop and mobile. Sign in if prompted. Confirm the empty Jobs heading, active menu and logo return. Open and refresh all five retired bookmarks with query parameters. Check missing-page navigation and shortcut help. Restart with `Runarr__Server__UrlBase=/runarr` and repeat under `/runarr`.
2. **SC-003** — With network recording on the test doubles, exercise startup, reconnect, key rotation, health checks, housekeeping, a full scheduled cycle and a second start. Use controlled due times in the scheduler fixture. Verify zero retired requests, tasks, messages, remote writes or repeated queued work. Confirm normal maintenance still runs.
3. **SC-004** — Open all five listed settings categories and six System destinations. Save a UI preference, reload, sort Apps and filter Events. Simulate an offline app. Jobs and other pages must load. Check the browser console and request log for stale references.
4. **SC-005** — Repeat on a disposable pre-change 044 installation seeded as in the [data model](data-model.md). Use a stopped copy with synthetic data. Compare tag protection, notification delivery, UI preferences and update history after migration and restart. Check new app creation as well as edits.
5. **SC-006** — For each [provider](contracts/connections.md), use a controlled responder with valid and invalid credentials. Add, edit, tag, test, reload and remove a temporary connection. Include previously disabled, invalid and unreachable rows in Test All. Confirm one result per ID, only allowed status reads, masked secrets and no remote writes. Check logs and failures for the synthetic secret without printing it.
