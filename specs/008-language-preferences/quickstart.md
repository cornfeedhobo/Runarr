# Validate the remediation

Run after implementation from a disposable Linux checkout with .NET 10, Node 22, Yarn Classic, Chrome and a matching ChromeDriver. Install FFmpeg to generate the media fixtures. For the stream tests, put an `ffprobe` build with `-/i`, `-max_redirects` and the `libcurl` protocol on PATH. The Runarr image includes one at `/usr/local/bin/ffprobe`. Use local fake Sonarr and NZBdav services, temporary directories and a fresh database. Keep the integration and browser harnesses separate from running Runarr instances.

```bash
set -euo pipefail
ffmpeg -version
ffprobe -version
yarn install --frozen-lockfile
yarn lint
yarn run build --env production
dotnet build src/Runarr.sln -c Debug -p:Platform=Posix \
  -p:RuntimeIdentifiers=linux-x64 -p:AppendRuntimeIdentifierToOutputPath=false
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'FullyQualifiedName~JobTests|FullyQualifiedName~RootFolder'
dotnet test _tests/net10.0/Runarr.Api.V1.Test.dll
dotnet test _tests/net10.0/Runarr.Integration.Test.dll --filter 'FullyQualifiedName~JobsFixture|FullyQualifiedName~JobHistoryFixture|FullyQualifiedName~RootFolderFixture'
dotnet test _tests/net10.0/Runarr.Automation.Test.dll --filter 'FullyQualifiedName~MainPagesTest'
```

Require nonzero test counts and verify FFmpeg cases actually ran. Repeat storage tests against disposable PostgreSQL with a role allowed to create test databases.

```bash
Runarr__Postgres__Host=127.0.0.1 Runarr__Postgres__Port=5432 \
Runarr__Postgres__User=runarr_test Runarr__Postgres__Password="${PG_TEST_PASSWORD:?}" \
dotnet test _tests/net10.0/Runarr.Core.Test.dll --filter 'TestCategory=DbTest&(FullyQualifiedName~JobTests|FullyQualifiedName~RootFolder)'
```

## Acceptance matrix

Extend [the existing media fixture](../../src/NzbDrone.Core.Test/JobTests/LocalizedRunnerFixture.cs#L23) with silent labeled tracks, explicit ownership and a normal English series title. Start with one completed import-blocked transfer. Give every case valid isolation, grabs, profile and client settings unless it tests a failure. Select English to keep and Spanish titles to remove when applicable.

| Scenario | Expected outcome |
| --- | --- |
| English title, Spanish audio only | Audio only is eligible. Both title modes skip. |
| Spanish translation, Spanish default and English secondary | Both audio modes keep. Swapping track order gives the same decision. Title only retains its current behavior. |
| One wanted track in the last file of a pack | Keep the entire pack. No queue write, blocklist or replacement. |
| Japanese track explicitly favored by Sonarr, Spanish title, English wanted | Both audio modes keep. Identify Japanese and the protecting format. Include Original, regional, negative, negated, except, zero-score and malformed rule cases. |
| Local media or a trusted `.strm` URL | Apply the same track and profile rules. A changed pointer stops removal even if the languages match. |
| Unknown or conflicting metadata, invalid pointer, redirect, symlink, out-of-root path, missing probe, timeout | Zero writes. Keep paths, signed URLs and process output out of History. |
| Missing series, wrong download, duplicate path or episode, missing or extra candidate, conflicting association | Audio only keeps the transfer. Changing any binding on recheck also vetoes dispatch. |
| Same IDs in different order, then add or remove a language or change method | Reordering preserves confirmation. A changed selection clears it in UI and direct PUT. Reload and verify. A separate unchanged save can confirm. |
| Existing confirmed job with no roots | Save preview while retaining both lists and schedule. Reject attempts to enable and manual starts. No scheduled claim. |
| Delete last root, re-add before next tick, restart | Under the proposed safety policy, confirmation stays off. Exercise concurrent saves, two root deletions and an in-flight run. Removing a nonfinal root leaves unaffected jobs unchanged. |
| Old title-only and combined payloads, historical records, wrong-series job | Same effective method and prior results. No invented audio fields, false title counts or new local probe for title only. |
| Settings, roots, profile or audio change mid-run | No dispatch based on stale evidence. An existing pending claim still blocks duplicates. |

Exercise both manual and scheduled runs. Preview sends zero writes. Confirm the successful case against the fake only and require one queue action with the selected flags. Inspect History after editing the job, verify keyboard operation at desktop and 375 px, and compare generated OpenAPI with the [contract](contracts/jobs.md).

## Validation record for 2026-12-27

Linux with .NET SDK 10.0.405, Node 22.23.4, FFmpeg and ffprobe 4.4.7, and Chrome and ChromeDriver 158. Reused installed dependencies and pointed the build at the matching ChromeDriver. The baseline solution build, ESLint and production webpack build passed. The baseline Core selection passed 267 tests with no failures or skips.

| Final check | Result |
| --- | --- |
| Debug solution build | Passed with zero errors and warnings |
| ESLint, TypeScript with `--skipLibCheck` and production webpack | Passed |
| Core jobs and root folders on SQLite | 292 passed |
| PostgreSQL 19 storage selection | 147 passed |
| API v1 | 4 passed |
| Jobs, History and root folder integration | 15 passed |
| MainPagesTest in headless Chrome | 4 passed |

No tests were skipped in these runs. Integration finished before browser automation started. The database selections overlap. The generated schema matched the debug host and added only `matchMethod` and `protectingLanguage` to the working copy.

The fixtures exercised manual and scheduled jobs, wrong-series regression cases, old payloads and reports, preview resets, simultaneous root deletion and confirmation, rollback, restart and inaccessible mounts. Real FFmpeg fixtures covered secondary tracks, a wanted track in the last file, video without audio and changed track boundaries on recheck. Tests also covered ownership, profile vetoes, pending actions, report redaction and keyboard use at desktop and 375 px.

All remote services were local fakes. Live Sonarr and NZBdav versions, actual downloader removal, network mounts and mislabeled media remain unverified. The disposable PostgreSQL server was stopped after testing.
