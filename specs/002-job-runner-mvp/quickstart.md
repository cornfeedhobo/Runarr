# Validate the job runner after implementation

Use a disposable Linux x64 checkout with .NET SDK 10.0.405, Node 22, Yarn Classic on PATH, Python 3, curl, jq, Chrome and a matching ChromeDriver. Run Bash from the repository root. Keep real app credentials and database overrides out of this environment. Run the suites before starting a manual host. The test harness can stop other Runarr processes and uses ports 9797 and up.

## Build and test

```bash
set -euo pipefail
dotnet --version
yarn install --frozen-lockfile
yarn lint
yarn run build --env production
dotnet build src/Runarr.sln -c Debug -p:Platform=Posix \
  -p:RuntimeIdentifiers=linux-x64 -p:AppendRuntimeIdentifierToOutputPath=false
test -x _output/net10.0/Runarr
test -f _output/UI/index.html
dotnet test _tests/net10.0/Runarr.Core.Test.dll \
  --filter 'FullyQualifiedName~Job|FullyQualifiedName~ApplicationConnectionFixture'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'TestCategory!=ManualTest'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'TestCategory!=ManualTest'
```

Require passing tests and nonzero counts for the new job fixtures. Confirm fresh creation, upgrade from 045 and persistence tests ran on SQLite. Repeat the database tests with a disposable PostgreSQL role allowed to create and drop test databases.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
```

## Local read-only smoke test

In terminal A serve synthetic data on loopback. This static fixture returns the same preview for every ID. Use the integration fixtures for request validation and multi-download cases.

```bash
set -euo pipefail
umask 077
work=$(mktemp -d)
api="$work/stub/api/v3"
mkdir -p "$api/system" "$work/data"
printf 'work=%q\n' "$work"
printf '%s\n' '{"version":"9.1.0"}' > "$api/system/status"
printf '%s\n' '{"page":1,"pageSize":100,"totalRecords":1,"records":[{"id":1,"downloadId":"pack1","title":"Example S01","status":"completed","trackedDownloadState":"importBlocked"}]}' > "$api/queue"
printf '%s\n' '[{"downloadId":"pack1","path":"/private/0123456789abcdef0123456789abcdef.mkv","rejections":[{"reason":"Unmapped"}]}]' > "$api/manualimport"
python3 -m http.server 19898 --bind 127.0.0.1 --directory "$work/stub"
```

In terminal B paste the printed `work=...` assignment. Start a fresh instance. For restarts reuse this directory and environment.

```bash
umask 077
export Runarr__Server__BindAddress=127.0.0.1 Runarr__Server__Port=19797
export Runarr__Auth__ApiKey=$(python3 -c 'import secrets; print(secrets.token_hex(16))')
printf 'X-Api-Key: %s\n' "$Runarr__Auth__ApiKey" > "${work:?}/header"
_output/net10.0/Runarr -nobrowser -data="$work/data"
```

1. Open `http://127.0.0.1:19797/` and complete local sign-in setup. Follow the Jobs link to Settings → Apps. Save a Sonarr connection to `http://127.0.0.1:19898` with a dummy key. Expect only a status check during connection validation.
2. On Jobs add a manual job targeting the saved app. Reload and confirm Never run. Select Run Now. Expect one queue GET and one preview GET in terminal A. Verify succeeded, one checked, one flagged, zero unchecked and only the leaf filename displayed. Repeat with a Radarr connection and verify the provider flag in the [Arr contract](contracts/arr.md).
3. In terminal C paste the same `work=...` assignment. Check the [Jobs API](contracts/jobs.md) and replace the preview with a mixed pack.

```bash
set -euo pipefail
base=http://127.0.0.1:19797
header="${work:?}/header"
api="$work/stub/api/v3"
curl -fsS -H "@$header" "$base/api/v1/jobs" |
  jq -e 'any(.[]; .state == "succeeded" and .latestAttempt.counts.flagged == 1)'
curl -fsS -H "@$header" "$base/docs/v1/openapi.json" |
  jq -e '.paths | has("/api/v1/jobs") and has("/api/v1/jobs/{id}/run")'
printf '%s\n' '[{"path":"/private/0123456789abcdef0123456789abcdef.mkv"},{"path":"/private/Example.S01E02.mkv"}]' > "$api/manualimport"
```

4. Run again. Expect one checked and zero flagged. Write `printf '[]\n' > "$api/manualimport"` in terminal C and rerun. Expect partial with one unchecked and a reason. Stop terminal A and rerun. Expect failed, with no stale counts. Restart the same responder and confirm recovery. Verify Runarr logs and responses contain neither the dummy key nor `/private/`.
5. Enable a two-minute interval. Close the browser and observe requests in terminal A. Reopen Jobs after each due time to verify scheduled timestamps. Run manually between intervals and check that cadence holds. Restart terminal B against the same data and verify the last report survives. Remove the target and verify Run Now is blocked, then reassign and delete the idle job. Other jobs, Apps and System → Tasks must be intact.

## Multiple apps

Save two compatible connections and create one job. Check the job type dropdown against `GET /api/v1/jobs/types`. Exercise Select all, Clear, individual checkboxes and an edit after reload. Run with the same download reference in each app. Both findings should have their own app name. Stop the first responder and rerun. Expect Partial, the first failure reason and the second result. Delete the first connection and rerun. Expect a missing app and fresh results from the second. Remove the missing ID in Edit Job, save, and verify the earlier report still identifies both targets.

## Acceptance matrix

Run the following cases in the new fixtures with controlled time, synthetic responses and a request recorder. Use both providers and the configured URL base.

| Spec | Evidence required |
| --- | --- |
| SC-001 | Save and scan the three-download example in under two minutes. Verify the correct title, reference and filenames on desktop and mobile. Verify keyboard access, field errors and missing target behavior. |
| SC-002 | Split the mixed pack across pages. Assert exactly six eligible, four checked, two flagged and two unchecked, with one preview per eligible ID. Cover both path separators, rejected candidates, sidecars, mixed case, 32/40/64 digits, near misses, suffixes and hash-like folders. |
| SC-003 | Allow only the two [outbound reads](contracts/arr.md) after setup. Assert ten unrelated Arr events cause zero starts, no writes or client requests occur and no credentials or full paths reach reports, broadcasts or diagnostics. Check unauthorized access and invalid input. |
| SC-004 | Observe five due starts within 60 seconds each. Race manual and scheduled starts, cross a due instant between ticks, reject busy edits and deletion, and restart after three missed intervals. Match the [transition rules](data-model.md#run-transitions). |
| SC-005 | Compare empty, partial, failed and interrupted attempts. Break page two, simulate 401, timeout, invalid JSON, disappearing candidates and a restart during a held read. Verify safe reasons, no replay, recovery, and refreshed results after reconnect. |
| SC-006 | Verify independent per-app results, aggregate counts and recovery as described in Multiple apps. Upgrade a single-app job from migration 046 on both databases. |
