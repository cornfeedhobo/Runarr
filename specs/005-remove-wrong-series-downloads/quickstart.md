# Validate wrong-series cleanup after implementation

Use a disposable Linux x64 checkout with .NET SDK 10.0.405, Node 22, Yarn Classic, Chrome and matching ChromeDriver. Use isolated test databases with no production overrides. The integration harness may stop running Runarr processes and uses ports starting at 9797. Never point these tests at a real queue.

## Build

From the repository root in Bash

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
```

## Run isolated checks

The new fixtures below are implementation deliverables. Require nonzero matching tests in each run. Keep test traffic local. Use the existing strict HTTP test double in the core runner tests for all three services, including deterministic TVmaze responses. Run the separate host and browser suites against loopback apps with deliberately unparseable releases so they never need public metadata. No external requests, custom certificates or production endpoint overrides are required. Fail on unexpected requests.

```bash
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~WrongSeries'
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~Job|FullyQualifiedName~ApplicationConnectionFixture|TestCategory=DbTest'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'FullyQualifiedName~Job'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'FullyQualifiedName~MainPagesTest'
```

Repeat the database checks using an isolated PostgreSQL role with permission to create and drop test databases.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
```

## Prove the workflow

In the new WrongSeries runner fixture, use the real handler, runner and test database with synthetic Sonarr, TVmaze and NZBdav responses following the [remote contract](contracts/remotes.md). Record requests and update the fake queues only on the expected Sonarr DELETE. Use distinct dummy keys and URL bases. No production dumps or filesystem deletes.

1. **SC-001** — Seed 35 completed blocked transfers with one common ID warning. Use the [two reference matches](research.md#how-can-runarr-tell-the-shows-apart), 29 localized Rocko transfers including paired segments, and the four reordered Cowboy Bebop episodes. Include a preexisting copy of The Big Sleep, omit the original Star Trek from Sonarr and use 191-byte stream pointers for the two positives. Split the queue across pages.
2. Save a Sonarr app with the matching verifier and a manual job using the [Jobs contract](contracts/jobs.md). Run it with **Confirm enabled** unchecked. Verify the preview identifies the matches and sends no writes. Check **Confirm enabled**, select **Remove from Download Client** and **Do not Blocklist**, then save. Verify zero mutations before Run Now. Trigger the job, wait for a terminal History row and inspect both simulated systems. Expect two single-row DELETEs with all four flags, 33 transfers left in each system, zero other writes and unchanged library snapshots. Check History shows two removed and 33 kept with the correct evidence. Repeat for zero writes. Reset the fixture, advance the scheduler to a one-minute due time and require the same results.
3. **SC-002** — Exercise all nine removal and blocklist combinations. Verify the flags, no downloader deletion for Ignore Download or Change Category, and no write if category changes are unsupported. Test a confirmed multi-row pack across pages, then add an unknown member, a conflicting client ID, shared output, active member or intended episode. Expect one deletion only for the fully proven pack. Change the candidate path, size, target, credentials, membership or status immediately before dispatch. Expect no write. Include duplicate starts and overlapping definitions.
4. **SC-003** — Fail a queue page on one app while another succeeds. Exercise empty results, ambiguous aliases, conflicting TVDB IDs, malformed listings, 429, absent binding, configured verifier failure, refused deletion, accepted request with stale state, lost response and shutdown. Compare each side and app state with the [outcome table](data-model.md#transitions-and-aggregation). Verify no repeat write after uncertainty or restart. Inspect logs, History and notifications for secret or path leakage.
5. In JobsFixture repeat the manual and scheduled flow over the authenticated API with one blocked, unparseable item on the loopback Sonarr. Assert one kept result, zero writes and correct History after both runs. Exercise the editor at desktop and 375 px widths using the keyboard. Confirm the warning, Sonarr-only selection, hidden search controls, secret masking and type changes. Confirm History after editing the job, restart and expiry. Compare the debug host's `/docs/v1/openapi.json` with the checked-in schema. Verify existing scan and search fixtures still pass.

## Optional manual smoke test

After the automated suites stop, launch a disposable host with no saved apps.

```bash
umask 077
work=$(mktemp -d)
Runarr__Server__BindAddress=127.0.0.1 Runarr__Server__Port=29797 \
dotnet _output/net10.0/Runarr.dll -nobrowser -nosingleinstancecheck -data="$work"
```

At `http://127.0.0.1:29797/` complete local authentication. Open Add Job, check the scan remains the default, select the cleanup type and confirm the warning and disabled Save without targets. Cancel and stop the host. This smoke test requires no real connections.
