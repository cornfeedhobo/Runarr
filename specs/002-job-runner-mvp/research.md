# Research for the job runner MVP

The [specification](spec.md) sets the detection rule. The decisions below cover how to obtain reliable evidence, persist it and run the same scan from two triggers.

## Which queue entries count?

**Decision.** Read all pages, including unidentified series or movies. Group by the saved app and download ID. Require completed transfers in the import pending or import blocked state. Fetch candidates only after validating the full queue. Use the [outbound contract](contracts/arr.md) for ambiguous or changing data.

**Rationale.** The [Sonarr queue](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Queue/QueueController.cs) and [Radarr queue](https://github.com/Radarr/Radarr/blob/develop/src/Radarr.Api.V3/Queue/QueueController.cs) have different switches for unknown items. Both support sorting by title. The completion services in [Sonarr](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Download/CompletedDownloadService.cs) and [Radarr](https://github.com/Radarr/Radarr/blob/develop/src/NzbDrone.Core/Download/CompletedDownloadService.cs) distinguish pending, blocked and in-progress imports. A queue row can represent part of a pack.

**Alternatives considered.** Scanning the first page misses work. Warning text, zero bytes remaining and release titles cannot establish import readiness. Grouping by title merges unrelated transfers. Paging is not a snapshot. Fail on detectable gaps or changes rather than claiming full coverage.

## Where do filenames come from?

**Decision.** Request the manual import preview by download ID with existing files filtered out. Keep rejected media candidates. Use only the last path component and remove one extension for comparison. Require at least one candidate and check every stem using the specified lengths and ASCII hex digits.

**Rationale.** Both [Sonarr](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs) and [Radarr](https://github.com/Radarr/Radarr/blob/develop/src/NzbDrone.Core/MediaFiles/MovieImport/Manual/ManualImportService.cs) resolve the tracked download on their own host. An empty response can reflect a missing transfer or unavailable storage. The [Sonarr resource](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/ManualImport/ManualImportResource.cs) and [Radarr resource](https://github.com/Radarr/Radarr/blob/develop/src/Radarr.Api.V3/ManualImport/ManualImportResource.cs) carry paths and rejection details. The result describes the app's reported candidates. A successful response cannot reveal silently omitted files.

**Alternatives considered.** The output folder can have a readable name while every file is obfuscated. Direct storage and download-client access would add permissions. Excluding rejected files would remove precisely the evidence this job needs.

## How should requests be isolated?

**Decision.** Use a single scan reader for both implementations. Resolve the current definition through `IApplicationsRepository`. Use the existing `IApplicationSettings`, `HttpRequestBuilder` and asynchronous `IHttpClient` with finite request timeouts. Follow `src/NzbDrone.Core/Applications/ApplicationBase.cs` for base paths, optional basic authentication and suppression of redirects and sensitive diagnostics. Allow only the two GET operations in the contract.

**Rationale.** App Test already checks credentials and records connection health. Running Test during every scan adds a request and changes unrelated state. Strict mocks in `src/NzbDrone.Core.Test/Applications/ApplicationConnectionFixture.cs` give a pattern for asserting the exact request set.

**Alternatives considered.** Per-provider copies duplicate behavior. Extending every app provider would affect five unrelated types. Avoid raw exception logging because response text and paths can appear in exceptions.

## How do starts, schedules and restarts interact?

**Decision.** Use one lifecycle-managed runner for the Runarr process. Run a non-overlapping 30-second due check, following the lifecycle hooks in `src/NzbDrone.Core/Jobs/Scheduler.cs`. Both triggers must win the same conditional database update before starting work. Keep time arithmetic separate from I/O so tests can supply UTC instants. Track active scans separately from the timer.

**Rationale.** The existing `TaskManager.cs` prunes unknown maintenance definitions and schedules relative to completion. `Messaging/Commands/CommandQueueManager.cs` requeues waiting work after restart and `CommandRepository.cs` trims old results. The [transition rules](data-model.md#run-transitions) prevent a short manual scan crossing a due time from causing an immediate second scan.

**Alternatives considered.** Using maintenance rows or generic commands would change their semantics and expose extra start or cancellation paths. A new scheduling package, distributed queue and calendar syntax add no required behavior.

## How much data and UI infrastructure are needed?

**Decision.** Keep one job row with a revision, queryable schedule and state, and a typed embedded latest attempt. Use the existing migration, Dapper and embedded document conventions in `src/NzbDrone.Core/Datastore/`. Serve authenticated v1 resources and invalidate the mounted Jobs page over the existing SignalR connection.

**Rationale.** One atomic update replaces stale findings, and a single delete removes everything owned by the job. SQLite and PostgreSQL support conditional writes. `frontend/src/Utilities/pagePopulator.js` already handles refreshing the active page. Reloading authoritative data also handles reconnects.

**Alternatives considered.** Run history and per-file tables require retention and cleanup rules. Sending full result objects in broadcasts duplicates sensitive data. Browser timers cannot schedule unattended scans.

## How should one job target multiple apps?

The job type dropdown uses the same registered handlers as the runner. Each type supplies its label, description and supported providers. Saving explicit app IDs makes the selection stable when another instance is added. An attempt checks each selected app independently under the same job claim. Download IDs only identify a transfer within a single app. A failed app contributes a reason and no counts, so a partial scan cannot imply that the failed queue was empty.

## Evidence limits

Review used the local checkout and upstream v3 source. A local Radarr 6.2.0.10390 instance returned real queue and import previews for synthetic files in a watched folder. Sonarr coverage uses test responses. Keep the existing connection version policy. Treat missing required queue fields as a failed scan and unsupported candidate retrieval as unchecked, with a safe explanation. Never fall back to filesystem access.
