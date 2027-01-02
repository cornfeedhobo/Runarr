# Validate localized release cleanup after implementation

## Prepare a disposable environment

Use .NET SDK 10.0.405, Node 22, Yarn Classic, Chrome and matching ChromeDriver on Linux x64. Run from the repository root in Bash. Keep development and production instances separate. The integration harness may stop Runarr processes and needs local ports starting at 9797. Clear production overrides and run against isolated test databases only.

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

## Run the checks

The localized fixtures are implementation deliverables. Require nonzero matches for every test filter. Use strict fake HTTP responses in core tests and loopback services for integration and browser tests. Fail on unexpected destinations or methods. Never substitute a real Sonarr instance.

```bash
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~Localized'
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~Job|FullyQualifiedName~ApplicationConnectionFixture|TestCategory=DbTest'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'FullyQualifiedName~Job'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'FullyQualifiedName~MainPagesTest'
```

Repeat migration, claim and evidence tests with a disposable PostgreSQL role allowed to create test databases. Leave the ordinary SQLite run enabled.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest'
```

## Reproduce the 49-transfer example

1. In `LocalizedRunnerFixture` reuse the real job service, runner and test database pattern in [QueueRemoveDownloadsFromTheWrongSeriesFixture](../../src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs). Seed synthetic Sonarr data for 129 series. Include English-original Rocko with translation ID 3, the original Total Drama with the Spanish translation “Total Drama Island”, the 2023 remake, Cowboy Bebop, The Next Generation and The X-Files. Fill the remaining catalog with unrelated names. Use the [recorded English/original profile example](research.md#what-counts-as-an-explicit-sonarr-preference).
2. Seed 29 Rocko transfers, one conflicting Total Drama grab, 13 remake releases, four *Kauboi bibappu*, one *Star Trek* and one *The X-Files*. Use distinct IDs, isolated paths, verified episode associations, complete matching grabbed events, enabled redownload, small stream pointers and a bound fake NZBdav verifier. Include “I Have No Son”, paired stories and a transfer spanning queue pages. Return a valid smaller page size to force pagination. Record requests and simulate state changes only on the expected Sonarr queue operation.
3. **SC-001** — Create the [Spanish preview](contracts/jobs.md) with the test app's ID. Check 49 transfers, 29 matches, one title conflict, 19 others, 29 eligible, 49 kept and zero attempts. Reverse the input order and repeat with a scheduled start. Require identical decisions and no writes. Confirm the job makes no TVmaze requests.
4. **SC-002** — Enable confirmation and save. Check no action until Run Now. Require exactly 29 single-row queue DELETEs with the [specified flags](contracts/remotes.md#action-and-verification), zero search commands and zero downloader mutations from Runarr. Check the original 29 disappear from both fakes and History reports 29 removed and 29 replacement requests. The other 20 and library snapshots remain unchanged. Re-run with an active replacement and expect zero additional sends. Reset and repeat through the scheduler.
5. **SC-003** — Vary one factor at a time using the cases below. Verify at most one send per eligible transfer, no writes for protected transfers and no retries of uncertain sends.
6. **SC-004** — Inspect History without the request log. Identify the translation, language, affected episodes, profile protection, preview or skip reason, each side's observed state, rejection and replacement request. For a failed shared read require one operation and status, known or unknown totals and no misleading success. Compare the explanation to recorded requests. Check snapshots after editing and deleting a job.

## Failure and regression cases

| Variation | Expected observation |
| --- | --- |
| Exact normalized title versus a substring, removed accent, invented year, second owner, same label in two languages, Spanish original or missing original language | Only the unique selected translation qualifies. |
| Positive Spanish, penalty for absent Spanish, regional preference, exception flag, conflicting or broken format, removed selection during execution | Protect or fail closed. A score of zero alone has no effect. Test all four rows of the [profile decision table](contracts/remotes.md#profile-decision) with both score signs. |
| Missing grab, extra episode, disabled automatic or interactive redownload, HTTP 403 on history | Zero writes for the affected transfer. Distinguish missing evidence, disabled settings and failed reads. Do not require history or redownload settings for Do not Blocklist. |
| Active or mixed member, changed files or settings, isolated path violation, unsupported category or failed configured verification | Skip the whole transfer. No fallback delete. Exercise all nine removal and blocklist combinations on eligible inputs. |
| One unreadable catalog, another healthy instance, empty queue, timeout, missing verifier or stale client after acceptance | Isolate failures. No false claim of full removal. Keep secrets, raw URLs, file paths and response bodies out of logs, notifications and reports. |
| Two jobs target one transfer, restart before send or after response loss, claim survives history expiry, later reconciliation or new download ID | Verify [claim transitions](data-model.md#dispatch-claims) on both databases. Unchanged language arrays survive reload. Changed bindings cannot bypass a pending claim. New IDs require fresh evidence. |
| Upgrade a database at migration 050, open old result, switch job types | Preserve old job behavior. Wrong-series cleanup still defaults to Do not Blocklist and needs no new Sonarr reads. Scan and missing-content search are unaffected. |

## UI and contract acceptance

Exercise the authenticated save, manual run, scheduled run and detail routes in `JobsFixture` and `JobHistoryFixture` against loopback services. Test invalid choices, duplicate IDs, incompatible apps, cancellation, busy conflicts and permission failures. Compare the debug host's `/docs/v1/openapi.json` with the regenerated schema. Validate the [example request](contracts/jobs.md) with a real test app ID.

In `MainPagesTest` use keyboard navigation at desktop and 375 px widths. Confirm no language starts selected, Save requires a choice, preview is visible, and warnings explain wanted audio, deletion and search. Check that reopening preserves the selection, changing type clears confirmation and the History link opens the correct evidence. Verify all option labels and operator documentation match the actual behavior.

## Isolated validation results

The Linux x64 run used .NET SDK 10.0.405, Node 22.23.4 and Yarn 1.22.22 with the existing dependencies. The Debug solution build finished with zero warnings and zero errors. Lint and the production UI build passed.

| Check | Passed |
| --- | ---: |
| Localized filter | 53 |
| Core jobs, connections and SQLite database filter | 333 |
| Disposable PostgreSQL database filter | 199 |
| API project | 4 |
| Jobs integration | 9 |
| Main pages browser automation | 3 |

Filters overlap. The 49-transfer fixture produced 29 eligible, one shared title and 19 outside scope. Both triggers sent zero writes in preview. Enabled runs each sent 29 queue removals with search requested. A repeat sent none. The successful run used 88 complete queue reads (one initial read and three per action) and 58 manual import reads. The tests checked that queue summaries omit evidence and error details omit secrets and paths.

All 60 OpenAPI routes were unchanged. The three contract examples and four guide request bodies validated against the generated schema. All 39 local documentation links and anchors resolved in rendered HTML.

These checks used synthetic data and loopback servers. They establish no current live queue counts, proxy permissions, audio languages, physical file deletion or successful replacement grabs.
