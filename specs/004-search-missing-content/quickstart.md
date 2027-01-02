# Validate Search - missing content after implementation

Use a disposable Linux x64 checkout, Bash, .NET SDK 10.0.405, Node 22 with Yarn Classic on PATH, Python 3, Chrome and matching ChromeDriver. Start at the repository root with no real profile or database overrides. The integration harness can stop existing Runarr processes and uses ports starting at 9797. Finish the suites before starting the manual host.

## Build and test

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
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~Job|FullyQualifiedName~SearchMissingContent|FullyQualifiedName~ApplicationConnectionFixture'
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'FullyQualifiedName~Job'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'FullyQualifiedName~MainPagesTest'
```

Require nonzero matching tests and the new cases below. Repeat database checks with an isolated PostgreSQL role permitted to create and drop test databases. Set PG_TEST_PASSWORD privately.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
```

## Exercise a mixed job without real downloads

Use free loopback ports 29797 and 29898. In terminal A start a disposable Arr stub. It records commands on stdout, delays each reply by one second and never contacts a provider. It exposes one shared movie and one shared season with different local IDs. Optionally set `QUEUED=r2,s1` in this terminal before restarting the stub to add paused queue entries.

```bash
python3 -u - <<'PY'
import json, os, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit

ids = {"r1":11, "r2":12, "s1":21, "s2":22}
queued = os.getenv("QUEUED", "").split(",")
def page(rows):
    return dict(page=1, pageSize=100, totalRecords=len(rows), records=rows)

class Arr(BaseHTTPRequestHandler):
    def reply(self, value, status=200):
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(json.dumps(value).encode())
    def do_GET(self):
        app, route = urlsplit(self.path).path[1:].split("/api/v3/")
        n = ids[app]
        if route == "system/status":
            return self.reply(dict(version="9.1.0"))
        if route == "queue":
            row = dict(movieId=n) if app.startswith("r") else dict(seriesId=n, seasonNumber=2)
            return self.reply(page([dict(row, id=n, status="paused")] if app in queued else []))
        if route == "wanted/missing" and app.startswith("r"):
            return self.reply(page([dict(id=n, tmdbId=9001, title="Film X", monitored=True,
                                         isAvailable=True, hasFile=False, movieFileId=0)]))
        if route == "series" and app.startswith("s"):
            stats = dict(episodeFileCount=n-21, episodeCount=10, totalEpisodeCount=12)
            season = dict(seasonNumber=2, monitored=True, statistics=stats)
            return self.reply([dict(id=n, tvdbId=8001, title="Show Y", monitored=True, seasons=[season])])
        self.send_error(404)
    def do_POST(self):
        if not self.path.endswith("/api/v3/command"):
            return self.send_error(404)
        print("START", self.path, self.rfile.read(int(self.headers["Content-Length"])).decode())
        time.sleep(1)
        print("REPLY", self.path)
        self.reply(dict(id=1), 201)

ThreadingHTTPServer(("127.0.0.1", 29898), Arr).serve_forever()
PY
```

In terminal B start Runarr with a fresh temporary profile. Complete local authentication at `http://127.0.0.1:29797/`.

```bash
set -euo pipefail
umask 077
work=$(mktemp -d)
printf 'Disposable profile: %s\n' "$work"
Runarr__Server__BindAddress=127.0.0.1 Runarr__Server__Port=29797 \
dotnet _output/net10.0/Runarr.dll -nobrowser -nosingleinstancecheck -data="$work"
```

1. In Settings → Apps create Radarr r1 and r2, Sonarr s1 and s2. Use `http://127.0.0.1:29898/r1` and substitute each other name in the path. Use dummy key `0123456789abcdef0123456789abcdef`. Only status checks should reach the stub.
2. Add **Search - missing content**, select all four and keep the interval blank. Reopen it. Verify defaults and help per the [browser contract](contracts/jobs.md#browser-contract). Expect zero commands.
3. Use Run Now for each combination below. Wait for completion before the next run. Match request bodies against the [Arr contract](contracts/arr.md). A movie must use 11 or 12 and a season must use 21 or 22 with season number 2. Check four History rows per run.

| Scope | Concurrent Searches off | Concurrent Searches on |
| --- | --- | --- |
| One per provider | One r and one s | Both r and both s |
| One combined draw | One r or one s | Both r or both s |
| One random provider | One r or one s | Both r or both s |

4. For each concurrent pair verify two START lines before its first REPLY. Confirm History shows submitted or skipped using the right instance and no invented download success. Restart terminal A with `export QUEUED=r2,s1`. With One per provider and concurrency on, only r1 and s2 receive commands. Repeat with all four names queued. Expect no commands and successful queue skips. Stop the stub and repeat to verify failed reads.
5. Restore the stub with `unset QUEUED`. Set a one-minute interval and close the browser. Observe a scheduled run, reopen History and verify the trigger. Disable the interval, confirm Run Now still works and review older rows after a job edit. Stop both hosts with Ctrl+C. Discard the disposable profile.

## Deterministic fixture checks

| Coverage | Required proof |
| --- | --- |
| SC-001, SC-006 | Supply controlled index choices in the core tests. For X on A+B and Y on A, enumerate both keys and recipient choices to prove 25%, 25%, 50%. With 90 distinct eligible movies and 10 eligible seasons, enumerate the 100 combined indexes and both provider indexes. Verify a season is selected in 100%, 10% and 50% of runs for the three scopes respectively. Avoid pass criteria based on a random sample. |
| SC-002, eligibility | Exercise 0/0, 0/10, 9/10, 10/10 and 4/4 of 10 planned episodes, season zero, unmonitored series and seasons, unavailable and unmonitored movies. Include different local IDs, identical titles, duplicated listings and different missing episodes within a shared season. |
| SC-003 | Queue 100 of 101 distinct items everywhere. Then queue all 101. Check termination, unchanged weight for a partially queued item and fallback to the only nonempty provider. Include later pages, season packs, duplicate download IDs, all statuses and unreadable or shifting pages. |
| SC-004 | In JobsFixture, hold the first HTTP response until the second request arrives with a bounded timeout. Assert one request per recipient and no replacement after a rejection or lost reply. Complete out of ordinal order and verify separate checkpoints. |
| SC-005, compatibility | Verify per-app reasons, malformed identity warning, partial versus failed runs, redaction, anonymous denial, invalid saves, old latest-attempt shapes, unmodified scan GETs, busy conflicts, restart without replay and expiry. Round-trip both fields through migration and checkpoints. Verify keyboard access, 375 px layout, URL base, translated labels, draft restoration and switching types. |
