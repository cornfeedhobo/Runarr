# Validate Media Management after implementation

Use a disposable Linux x64 development environment as an unprivileged user. Run from the repository root in Bash with .NET SDK 10.0.405, Node 22, Yarn Classic, Chrome and matching ChromeDriver, curl, jq and OpenSSL. Clear production Runarr overrides. The integration harness uses local ports starting at 9797 and can stop other Runarr processes. Keep real libraries, credentials and connected apps out of this test.

## Build and run focused checks

```bash
set -euo pipefail
dotnet --version
yarn --version
yarn install --frozen-lockfile
yarn lint
yarn run build --env production
dotnet build src/Runarr.sln -c Debug -p:Platform=Posix \
  -p:RuntimeIdentifiers=linux-x64 -p:AppendRuntimeIdentifierToOutputPath=false
test -f _output/UI/index.html
test -f _output/net10.0/Runarr.dll
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~RootFolder'
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~QueueRemoveDownloadsFromTheWrongSeriesFixture|FullyQualifiedName~LocalizedRunnerFixture'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'FullyQualifiedName~RootFolderFixture'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'FullyQualifiedName~MainPagesTest'
```

Require nonzero test counts, including the new root folder cases. Exercise the empty install and upgrade from the preceding migration, then race two submissions on SQLite. Repeat the database tests with a disposable PostgreSQL role allowed to create test databases.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~RootFolder&TestCategory=DbTest'
```

Verify a clean empty list, unchanged pre-existing jobs, one winning insert, one duplicate and one row. Test the [path rules](data-model.md#validation-and-identity) on Windows as well as Linux.

## Run an isolated manual check

Use the same shell for these blocks. Keep port 19797 free. The second folder denies writes by mode. Repeat against a real read-only test mount when available.

```bash
sandbox=$(mktemp -d)
mkdir "$sandbox/config" "$sandbox/movies" "$sandbox/tv" "$sandbox/denied"
printf 'keep me\n' > "$sandbox/tv/sample.txt"
sha256sum "$sandbox/tv/sample.txt" > "$sandbox/before.sha256"
chmod 0555 "$sandbox/tv"
chmod 0000 "$sandbox/denied"
test ! -w "$sandbox/tv"
test ! -r "$sandbox/denied"
printf '%s\n' "$sandbox/movies" "$sandbox/tv"
base=http://127.0.0.1:19797
key=$(openssl rand -hex 16)
start_test_runarr() {
  Runarr__Server__BindAddress=127.0.0.1 Runarr__Server__Port=19797 \
  Runarr__Auth__ApiKey="$key" dotnet _output/net10.0/Runarr.dll \
    -nobrowser -data="$sandbox/config" > "$sandbox/runarr.log" 2>&1 &
  runarr_pid=$!
  curl --retry 20 --retry-delay 1 --retry-connrefused -fsS \
    -H "X-Api-Key: $key" "$base/api/v1/rootfolder" | jq -e 'type == "array"'
}
start_test_runarr
curl -fsS "$base/docs/v1/openapi.json" | jq -e \
  '.paths["/api/v1/rootfolder"] | has("get") and has("post")'
```

1. **SC-001** — Open `http://127.0.0.1:19797` and finish first-run authentication if prompted. From Settings, time an operator adding the two printed paths through the [page](contracts/settings.md) without coaching. Expect both within one minute. Test picker cancellation, keyboard access, the sidebar and a 375 px viewport. Restart with the same data directory.

```bash
kill -TERM "$runarr_pid"
wait "$runarr_pid" || true
start_test_runarr
curl -fsS -H "X-Api-Key: $key" "$base/api/v1/rootfolder" |
  jq -e --arg a "$sandbox/movies" --arg b "$sandbox/tv" \
    'map(.path) | sort == ([$a, $b] | sort)'
```

2. **SC-003** — Submit blank input, a relative path, a missing path, the denied directory, the sample file and the existing TV path with a trailing slash. Require a reason and an unchanged list. Verify unauthenticated requests fail. Compare the [API contract](contracts/rootfolder.md) and generated schema for both routes.

```bash
for path in "" relative "$sandbox/missing" "$sandbox/denied" "$sandbox/tv/sample.txt" "$sandbox/tv/"; do
  code=$(curl -sS -o "$sandbox/error.json" -w '%{http_code}' \
    -H "X-Api-Key: $key" -H 'Content-Type: application/json' \
    --data "$(jq -cn --arg path "$path" '{path:$path}')" "$base/api/v1/rootfolder")
  test "$code" = 400
  jq -e '.[0].errorMessage | length > 0' "$sandbox/error.json"
done
test "$(curl -sS -o /dev/null -w '%{http_code}' "$base/api/v1/rootfolder")" = 401
curl -fsS -H "X-Api-Key: $key" "$base/api/v1/rootfolder" | jq -e 'length == 2'
```

3. **SC-002** — Rename the empty movies directory with `mv "$sandbox/movies" "$sandbox/offline"`. Refresh. Verify its full path is marked Unavailable while TV remains usable. Restore with `mv "$sandbox/offline" "$sandbox/movies"`. The next refresh clears the warning. In the focused fixture, hold one of three read checks past the deadline. Verify the other two remain manageable within ten seconds, repeated requests share blocked work, and releasing the probe permits recovery. Separately stall only free-space lookup and compare unknown with zero.
4. **SC-004** — Cancel removal of TV, then confirm. Check that only TV disappears. Repeat for movies while renamed. Reload and restart to verify persistence. In the cleanup fixtures compare the same protected transfer before and after registration and removal. Expect identical outcomes, even when Sonarr’s root read fails. Use loopback fakes only.
5. **Failure handling** — In browser developer tools block the list request, then unblock and retry. Repeat for create and delete. Check distinct errors, no false success, no duplicate requests on repeated Enter, and recovery after refresh. Compare the test directory contents and checksum.

```bash
sha256sum -c "$sandbox/before.sha256"
test "$(find "$sandbox/tv" -mindepth 1 | wc -l)" -eq 1
kill -TERM "$runarr_pid"
wait "$runarr_pid" || true
chmod 0700 "$sandbox/denied" "$sandbox/tv"
```

Keep the temporary data directory only for inspection in the disposable environment.

## Validation results on 2026-12-27

Ran on Linux x64 with the installed dependencies. The baseline sandbox build failed during ChromeDriver setup. The solution built outside the sandbox. Browser runs used a local ChromeDriver 158 via `-p:ChromeDriverSrcPath` to match Chrome 158. The project dependency remains at 159.

| Check | Result |
| --- | --- |
| Build | Debug solution passed with no warnings. Production webpack and frontend ESLint passed. |
| Core and API | 350 core tests including 15 root folder cases, 4 API tests and 13 integration tests passed. The four root folder integration cases also passed after the schema update. |
| Storage | All four database cases passed on SQLite and again on disposable PostgreSQL 19. Covered migration 052, preserved jobs and apps, and concurrent insertion. |
| Browser | All four main page tests passed. Verified Settings and sidebar navigation, typing, browsing, Tab, cancellation, duplicate feedback, offline status, restoration, focus and removal across reloads. |
| Narrow layout | At 375 × 812, long paths and unavailable rows fit. Blocking list, add and delete requests produced distinct errors. Retry recovered the saved state. Repeated Enter sent one request per action. Two scripted additions took 1.37 seconds from the loaded page. |
| Persistence and safety | A separate host retained both IDs after restart, rejected all six invalid submissions with reasons and recovered after a rename. Removing online and offline entries survived another restart. Directory listings and sample file contents matched. Cleanup decisions stayed unchanged with fake Sonarr responses. |
| Timing | Concurrent lists with blocked read and space probes finished within the nine-second test limit. Healthy paths remained usable. A later check recovered after release. |
| Schema | All four contract examples validated against the generated request and response schemas. Both paths and all four operations had the expected status codes. |

Windows drive and UNC behavior still need a Windows host. Read-only coverage used mode `0555`. A real read-only mount, a stalled network mount and an uncoached operator timing trial remain unverified.
