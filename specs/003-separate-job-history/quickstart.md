# Validate Jobs and History after implementation

Use an isolated Linux x64 checkout and Bash from the repository root. Have .NET SDK 10.0.405, Node 22, Yarn Classic, Python 3, curl, jq, Chrome and a matching ChromeDriver available. Keep real Runarr profiles, credentials and database overrides out of this environment. Run tests before starting the manual host. The integration harness can stop other Runarr instances and uses ports starting at 9797.

## Build and exercise the fixtures

```bash
set -euo pipefail
dotnet --version
yarn install --frozen-lockfile
yarn lint
yarn run build --env production
dotnet build src/Runarr.sln -c Debug -p:Platform=Posix \
  -p:RuntimeIdentifiers=linux-x64 -p:AppendRuntimeIdentifierToOutputPath=false
test -f _output/UI/index.html
test -f _output/net10.0/Runarr.dll
dotnet test _tests/net10.0/Runarr.Core.Test.dll \
  --filter 'FullyQualifiedName~Job|FullyQualifiedName~ApplicationConnectionFixture'
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'TestCategory!=ManualTest'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'TestCategory!=ManualTest'
```

Require passing, nonzero runs including the new History, migration and browser cases. Repeat the database suite with a disposable PostgreSQL role allowed to create and drop test databases. Set `PG_TEST_PASSWORD` privately.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
```

## Start a disposable host and two synthetic Radarr connections

Use free loopback ports 29797, 29898 and 29899. Run in terminal A. Keep this terminal open. The services use only temporary files and dummy data.

```bash
set -euo pipefail
umask 077
work=$(mktemp -d)
printf 'work=%q\n' "$work"
mkdir "$work/data"
for port in 29898 29899; do
  api="$work/$port/api/v3"
  mkdir -p "$api/system"
  printf '%s\n' '{"version":"9.1.0"}' > "$api/system/status"
  printf '%s\n' '{"page":1,"pageSize":100,"totalRecords":1,"records":[{"id":1,"downloadId":"pack1","title":"Example","status":"completed","trackedDownloadState":"importBlocked"}]}' > "$api/queue"
  printf '%s\n' '[{"downloadId":"pack1","path":"/private/0123456789abcdef0123456789abcdef.mkv"}]' > "$api/manualimport"
done
python3 -m http.server 29898 --bind 127.0.0.1 --directory "$work/29898" &
first=$!
python3 -m http.server 29899 --bind 127.0.0.1 --directory "$work/29899" &
second=$!
trap 'kill "$first" "$second" 2>/dev/null || true' EXIT
export Runarr__Server__BindAddress=127.0.0.1 Runarr__Server__Port=29797
export Runarr__Auth__ApiKey=$(python3 -c 'import secrets; print(secrets.token_hex(16))')
printf 'X-Api-Key: %s\n' "$Runarr__Auth__ApiKey" > "$work/header"
dotnet _output/net10.0/Runarr.dll -nobrowser -nosingleinstancecheck -data="$work/data"
```

1. Open `http://127.0.0.1:29797/` and finish local authentication setup. Open Add Job with no apps. Verify the type dropdown, prefilled name, manual default, disabled Save and Settings → Apps link.
2. In Settings → Apps save two Radarr instances named Films A and Films B at `http://127.0.0.1:29898` and `http://127.0.0.1:29899` with dummy keys. Use Add Job to save a manual job named Pair selecting A then B. Save a second manual job named Solo targeting A. Avoid scheduled runs during the count checks.
3. Reopen both tables. Expect two jobs and zero history. Only connection tests should have reached the stubs. Opening or saving a definition, refreshing and viewing History must issue no queue or import requests.

## Exercise a split run and two pages

In terminal B paste the printed `work=...` assignment. Temporarily make the second queue return 404.

```bash
set -euo pipefail
base=http://127.0.0.1:29797
header="${work:?}/header"
jobs="$base/api/v1/jobs"
curl -fsS -H "@$header" "$base/docs/v1/openapi.json" |
  jq -e '.paths["/api/v1/jobs/history"].get != null'
curl -fsS -H "@$header" "$jobs?includeLatestAttempt=false" > "$work/jobs.json"
jq -e 'length == 2 and all(.[]; has("latestAttempt") | not)' "$work/jobs.json"
pair=$(jq -er '.[] | select(.name == "Pair") | .id' "$work/jobs.json")
solo=$(jq -er '.[] | select(.name == "Solo") | .id' "$work/jobs.json")
queue="$work/29899/api/v3/queue"
mv "$queue" "$queue.off"
```

Choose Run Now for Pair. Wait for completion. Use its History shortcut and open each Details dialog. Expect a Partial group, A Succeeded with one flagged filename, and B Failed with an invalid response. Confirm no `/private/`, dummy keys or raw server text. Restore B in terminal B.

```bash
mv "$queue.off" "$queue"
```

Run Pair once more. Verify both apps succeed and the older failure still opens by its original ID. From terminal B run Solo 17 times, waiting for each accepted request to finish.

```bash
for attempt in {1..17}; do
  curl -fsS -H "@$header" -X POST "$jobs/$solo/run" >/dev/null
  for poll in {1..100}; do
    state=$(curl -fsS -H "@$header" "$jobs/$solo" | jq -er '.state')
    case "$state" in waiting|running) sleep 0.2 ;; *) break ;; esac
  done
  test "$state" = succeeded
done
curl -fsS -H "@$header" "$jobs/history" > "$work/first.json"
curl -fsS -H "@$header" "$jobs/history?page=2" > "$work/last.json"
jq -es '.[0].totalRecords == 21 and (.[0].records|length) == 20 and
  (.[1].records|length) == 1 and
  (map(.records[]) | unique_by(.id) | length) == 21 and
  (map(.records[]) | unique_by(.runId) | length) == 19 and
  .[0].records[-1].runId == .[1].records[0].runId and
  .[1].records[0].ordinal == 1' "$work/first.json" "$work/last.json"
curl -fsS -H "@$header" "$jobs/history?jobId=$pair&sortDirection=ascending" |
  jq -e '.totalRecords == 4 and [.records[].ordinal] == [0,1,0,1] and
    [.records[].runState] == ["partial","partial","succeeded","succeeded"]'
```

- Verify the last page repeats Pair's group with a continuation marker. Reverse Date and check A stays before B. Close Details and confirm filter, sort, page and focus. Clear the filter. Compare both tables with the [browser contract](contracts/browser.md).
- Rename Pair and Films A, then delete Pair after checking its confirmation. Remove Films B. The four original rows retain their names and evidence. Recreate Pair with A and verify its shortcut opens empty History. The old ID still filters four rows.
- Stop Runarr with Ctrl+C and exit terminal A to stop both stubs. Discard the disposable workspace and temporary directory after inspection.

## Required fixture results

Use deterministic clocks and a controllable Arr response in the suites above. Keep time changes inside the fixtures.

| Check | Expected result |
| --- | --- |
| SC-001, SC-002 | At 1280 × 800 and 100% zoom measure at least ten visible job rows at 34–42 px. A 100-finding report or 20 apps changes height by 0 px. Add and Edit stay within 820 × 420 px at identical closed sizes for two and 20 apps. |
| SC-003 | At desktop and 375 px, reach Details in two actions. Check keyboard sorting, overflow, focus return, independent column settings, narrow editing, URL base and reconnect. A hard reload retains the draft or selected unexpired result. |
| SC-004, SC-005 | Reproduce 19 groups and 21 rows, tied times, duplicate names and the two Pair outcomes. Block a scan, reject a second start, edit and delete with 409. Other jobs remain usable. Checkpoint A, interrupt B and restart. Preserve A and interrupt B without replay. |
| SC-006 | Upgrade a 047 database with a recent single, recent double and expired attempt. Expect three unchanged definitions and schedules, three rows and zero scans. Reopen twice. Also exercise the 046 upgrade path, undated records, changed targets, rollback on malformed reports and subsequent ID allocation on both engines. |
| SC-007 | Delete a job on day 29. Read both results just before and exactly at 720 hours. Expect both to change from 200 to 404, total down two, open evidence cleared, nearest page selected and newer rows intact. Repeat before and after housekeeping. |
| Regression | Check scheduled cadence, skipped slots, all-missing starts, unchecked downloads, all-app failure, stale responses, Retry and interrupted recovery. Verify anonymous 401, invalid queries 400, retired routes 404, unchanged commands, sync-only notifications, v1 compatibility and [API](contracts/jobs-api.md) agreement with Debug OpenAPI. |
