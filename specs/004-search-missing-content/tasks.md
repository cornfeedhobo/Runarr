---
description: "Implementation tasks for Search - missing content"
---

# Tasks — Search - missing content

**Inputs** · [Plan](plan.md) · [Specification](spec.md) · [Research](research.md) · [Data model](data-model.md) · [Arr contract](contracts/arr.md) · [Jobs contract](contracts/jobs.md) · [Quickstart](quickstart.md)

All three stories are P1. Paths start at the repository root. Each task has a sequential ID. [P] marks work that can run alongside the other tasks in its group once prerequisites are complete. [US1], [US2] and [US3] refer to the stories in the specification.

The [selection model](data-model.md#run-local-selection) maps each in-memory field to its source. Run the automated fixtures at each phase checkpoint. The first public registration is T031.

Use the [fixture checks](quickstart.md#deterministic-fixture-checks) as acceptance criteria for each increment. Use controlled indexes to prove probabilities and loopback providers for all commands.

## Phase 1 — Setup

Establish a safe local baseline before changing either job.

- [X] T001 Prepare the disposable checkout and build environment in `specs/004-search-missing-content/quickstart.md`. Confirm the current scan builds in `src/Runarr.sln`, the UI builds from `package.json` and the loopback ports are free. Keep the integration host isolated from running installations. Trace the existing scan filters and GET requests in `src/NzbDrone.Core/Jobs/ArrQueueReader.cs` and `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs` to establish the compatibility baseline.

## Phase 2 — Foundation

Complete this phase before integrating any provider. Keep all scheduling, persistence and state transitions under the existing job lifecycle.

### Definition and reporting

- [X] T002 Add database tests in `src/NzbDrone.Core.Test/Datastore/Migration/049_search_settingsFixture.cs`, `src/NzbDrone.Core.Test/JobTests/JobWriteFixture.cs` and `src/NzbDrone.Core.Test/JobTests/JobRepositoryFixture.cs` for the 048 → 049 upgrade, existing rows, settings insert and edit, claim, guarded checkpoints and scan conversion on SQLite and PostgreSQL. Use a fixture handler for service validation until T031.
- [X] T003 [P] Add migration 049 in `src/NzbDrone.Core/Datastore/Migration/049_search_settings.cs` for [`Job.SearchScope`](data-model.md#persisted-definition) and [`Job.ConcurrentSearches`](data-model.md#persisted-definition). Preserve existing rows on both database engines.
- [X] T004 [P] Map [`Job.JobType`](data-model.md#persisted-definition), [`Job.SearchScope`](data-model.md#persisted-definition) and [`Job.ConcurrentSearches`](data-model.md#persisted-definition) in `src/NzbDrone.Core/Jobs/Job.cs`. Carry the settings through the explicit guarded SQL in `src/NzbDrone.Core/Jobs/JobRepository.cs` for edits, claims and checkpoints.
- [X] T005 [P] Add [`AppEvidence.Search`](data-model.md#evidence-and-status) in `src/NzbDrone.Core/Jobs/LatestAttempt.cs` with the [outcome and target shapes](contracts/jobs.md#history-and-compatibility). Project it through JobHistoryDetail and both Latest result shapes in `src/NzbDrone.Core/Jobs/JobHistoryRepository.cs`. Preserve metadata-only listings and existing scan evidence.
- [X] T006 Apply the [definition contract](contracts/jobs.md#definition-and-execution) in `src/NzbDrone.Core/Jobs/JobService.cs`. Normalize and validate [`Job.SearchScope`](data-model.md#persisted-definition) and [`Job.ConcurrentSearches`](data-model.md#persisted-definition) by [`Job.JobType`](data-model.md#persisted-definition) before mutation. Preserve checks on [`Job.Name`](data-model.md#persisted-definition), [`Job.ApplicationIds`](data-model.md#persisted-definition) and [`Job.IntervalMinutes`](data-model.md#persisted-definition), guarded edits and existing scan callers.
- [X] T007 Extend JobSettingsResource, JobResource.From and Save in `src/Runarr.Api.V1/Jobs/JobResource.cs` and `src/Runarr.Api.V1/Jobs/JobController.cs`. Handle create, full replacement, get and list with either latest-attempt option. Preserve legacy applicationId input, host boolean conversion, omitted scan settings, validation errors and side-effect-free saves.

### Execution and transport

- [X] T008 [P] Split execution from type discovery in `src/NzbDrone.Core/Jobs/IJobHandler.cs` and move `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsWithHashFilenames.cs` to the per-app interface. Define the [run-level contract](data-model.md#run-lifecycle) for resolved targets, settings, destination checks, cancellation and streamed results indexed by ordinal. Keep the existing handler registry.
- [X] T009 [P] Share request setup, safe GET handling and page validation between `src/NzbDrone.Core/Jobs/ArrQueueReader.cs` and `src/NzbDrone.Core/Jobs/ArrSearchClient.cs` per the [read contract](contracts/arr.md#read-set). Check page progression, sizes, totals, row counts, repeated pages and queue row IDs before provider filtering. Preserve scan flags, status checks, download grouping and preview behavior.
- [X] T010 [P] Define the transient per-instance observations, candidate keys, local references, blocked memberships and recipients from the [selection model](data-model.md#run-local-selection) in `src/NzbDrone.Core/Jobs/MissingContentSelector.cs`. Use the application ID and ordinal from [`JobRunApp.ApplicationId`](data-model.md#run-local-selection) and [`JobRunApp.Ordinal`](data-model.md#run-local-selection). Keep identities separate from display labels and retain enough information to explain skips.
- [X] T011 Add the run-level branch in `src/NzbDrone.Core/Jobs/JobRunner.cs`. Keep guarded manual and scheduled claims, busy and unavailable-target handling and sequential scan execution. Validate saved settings before remote work, checkpoint starts serially, resolve connections and provide a callback to recheck application ID, provider and base URL before each send.
- [X] T012 Consume results in completion order in `src/NzbDrone.Core/Jobs/JobRunner.cs`. Account for missing apps and each supplied ordinal once. Serialize guarded checkpoints and finish with the last outstanding result. Extend `src/NzbDrone.Core/Jobs/JobRepository.cs` to write [`JobRunApp.State`](data-model.md#evidence-and-status) independently of [`JobRun.State`](data-model.md#evidence-and-status) on [coordinator failure](data-model.md#coordinator-failure). Preserve committed rows, sync notifications, shutdown, lost ownership and recovery without replay. Cover mixed results, all-failed, stale revisions and restart in `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs`.
- [X] T013 Implement the common single-provider draw in `src/NzbDrone.Core/Jobs/MissingContentSelector.cs`. Merge consistent memberships, flag and remove conflicting mappings, subtract local queue matches and drop empty groups in one pass. Use a supplied bounded index picker backed by the platform RNG for distinct keys and recipient selection under [`Job.ConcurrentSearches`](data-model.md#persisted-definition). Handle empty pools without drawing.
- [X] T014 Implement fixed-route command delivery in `src/NzbDrone.Core/Jobs/ArrSearchClient.cs` using the existing HTTP client and [delivery rules](contracts/arr.md#failure-and-delivery-contract). Preserve URL bases, auth, timeout, cancellation and log suppression. Disable redirects and retries, accept valid command acknowledgements and separate refusal, pre-send failure and uncertain delivery. Keep command bodies internal to the job. Implement the [display title fallback](contracts/arr.md#display-titles) for both readers before any evidence or logging.

**Checkpoint** · Run T002 and T012 fixtures on both engines. Simulate one committed success followed by two unfinished apps. Require two runnerFailure rows, a partial parent and unchanged success evidence. Confirm the public catalogue still lists only the scan. Verify existing scan requests, busy conflicts, scheduled skips and interruption recovery still work. The shared code must never keep run data in singleton fields or hold a transaction across HTTP requests.

## Phase 3 — US1 · Search for a missing movie (P1)

**Goal** · Give every distinct eligible movie equal weight. Allow one or all eligible Radarr instances to search it.

**Independent check** · Invoke SearchMissingContent directly with Radarr fixtures containing X and Y on A and X on B. Enumerate choices with concurrency off to obtain X on A 25%, X on B 25%, Y on A 50%. Queue X on B, then both, and expect only A for X, then only Y. With only X, run twice while clear, then queue it everywhere and finally mark it present. History must distinguish both no-send cases.

### Implementation

- [X] T015 [P] [US1] Read all monitored Missing pages in `src/NzbDrone.Core/Jobs/MissingMovieReader.cs` per the [Radarr checks](contracts/arr.md#read-set). Evaluate availability and file indicators. Map [`Movie.TmdbId`](data-model.md#run-local-selection), [`Movie.LocalId`](data-model.md#run-local-selection) and isolate duplicate or malformed records. Use the shared [display title rules](contracts/arr.md#display-titles).
- [X] T016 [P] [US1] Implement Radarr queue membership and the typed MoviesSearch request in `src/NzbDrone.Core/Jobs/ArrSearchClient.cs`. Include unknown movie rows, use every queue status across all pages and submit only the recipient's own movie ID in the [movie command](contracts/arr.md#only-permitted-mutation).
- [X] T017 [P] [US1] Add the job name, help, outcome, warning and failure translations in `src/NzbDrone.Core/Localization/Core/en.json` per the [report contract](contracts/jobs.md#history-and-compatibility). Explain automatic downloads and possible delay bypass. Distinguish acceptance from a completed download.
- [X] T018 [P] [US1] Extend `frontend/src/Jobs/JobHistoryTypes.ts`, `frontend/src/Jobs/JobHistoryDetailsModal.tsx` and `frontend/src/Jobs/JobResult.tsx` to render the recorded job type and search evidence before scan formatting. Show the movie, timing, reason, coverage and active or interrupted states. Preserve historical scan reports across type changes.
- [X] T019 [P] [US1] Create deterministic selection tests in `src/NzbDrone.Core.Test/JobTests/MissingContentSelectorFixture.cs` for SC-001 and SC-003. Enumerate distinct keys and recipients, duplicates, partial and full queue exclusion, both concurrency settings, fresh repeat draws and termination with 100 or 101 of 101 items blocked.
- [X] T020 [US1] Implement collection in `src/NzbDrone.Core/Jobs/SearchMissingContent.cs`. Read each Radarr library then its queue. Isolate failed reads, retain partial coverage for invalid records, keep only safe display values and wait for all usable inputs before drawing. Rebuild the pool each run without consulting History.
- [X] T021 [US1] Implement per-app outcomes and dispatch in `src/NzbDrone.Core/Jobs/SearchMissingContent.cs`. Distinguish noMissing, allQueued, queued, notSelected and incompleteCoverage per the [report contract](contracts/jobs.md#history-and-compatibility). Recheck each destination, launch all sends for the winner before awaiting replies, yield results as completed and observe started work on cancellation. Never substitute recipients or poll for downloads.
- [X] T022 [US1] Create `src/NzbDrone.Core.Test/JobTests/SearchMissingContentFixture.cs` and exercise the concrete handler with Radarr responses. Cover monitored and available flags, file indicators, differing local IDs, changing or truncated pages, malformed records, queue statuses, command bodies and repeat runs. Assert safe Unicode survives and blank, control-character and path titles use the TMDB fallback. Leave the handler outside discovery.

**Checkpoint** · Verify SC-001 and SC-003, including 100 blocked movies plus one clear movie, then all 101 blocked. An unreadable queue excludes that app. An unavailable, unmonitored or already present title gets no request. Check each returned target and reason. Verify the catalogue still omits search.

## Phase 4 — US2 · Search a season with missing episodes (P1)

**Goal** · Give each incomplete monitored season one chance, regardless of the number or identity of missing episodes.

**Independent check** · Invoke the run-level handler with only Sonarr targets and controlled indexes. Give A seasons at 0/10, 9/10 and 10/10. Give B a different gap in season 2. Only seasons 1 and 2 can win, each with probability 1/2. With concurrency on, hold the first reply for season 2 until both requests arrive. Queue an episode in A and expect B only. Add a pack in B and expect season 1.

### Implementation

- [X] T023 [P] [US2] Implement one series GET per Sonarr instance in `src/NzbDrone.Core/Jobs/MissingSeasonReader.cs`. Inspect every season using both monitoring flags and the [counted-episode comparison](contracts/arr.md#read-set). Map [`Season.TvdbId`](data-model.md#run-local-selection), [`Season.SeasonNumber`](data-model.md#run-local-selection), [`Season.LocalSeriesId`](data-model.md#run-local-selection) from the parent series and season. Apply [display title rules](contracts/arr.md#display-titles), flag malformed records and avoid episode lookups.
- [X] T024 [P] [US2] Implement Sonarr queue filtering and the typed SeasonSearch command in `src/NzbDrone.Core/Jobs/ArrSearchClient.cs`. Follow the [queue identity table](contracts/arr.md#queue-identities) for episodes, packs, missing fields and conflicting pairs. Use the recipient's local series ID and the winning season even for a single gap.
- [X] T025 [P] [US2] Add translated series and season target formatting in `src/NzbDrone.Core/Localization/Core/en.json` and `frontend/src/Jobs/JobResult.tsx`. Include season zero and explain in job help that Sonarr may consider existing episodes when searching a season.
- [X] T026 [US2] Connect the Sonarr read, queue and send paths in `src/NzbDrone.Core/Jobs/SearchMissingContent.cs`. Reuse collection, selection, recipient checks and reporting for TVDB series and season groups. Keep provider-specific local references separate. Extend `src/NzbDrone.Core.Test/JobTests/SearchMissingContentFixture.cs` to exercise the concrete handler with Sonarr. Cover SC-002, the full queue identity table, conflicts affecting only one instance, season zero, the TVDB fallback and overlapping season requests. Keep discovery disabled until T031.

**Checkpoint** · Verify SC-002 and SC-003 with season zero, unmonitored series and seasons, 0/0, 4/4 of 10 planned, shared download IDs, later queue pages and identical season numbers in different series. Confirm every outbound search is a SeasonSearch. Assert that a disagreement blocks both implicated seasons, preserves unrelated seasons and eligible peers, and reports incomplete coverage.

## Phase 5 — US3 · Control how many instances search (P1)

**Goal** · Save and schedule one job for either or both providers. Let the user control item selection independently of how many eligible instances receive each winner.

**Independent check** · Use the [four-instance walkthrough](quickstart.md#exercise-a-mixed-job-without-real-downloads) with one movie and one season, each shared by two instances. Saving and reopening sends zero commands. Compare Run Now and interval starts. Expect two requests with concurrency off and four with it on for One per provider. Each single-item scope yields one or two respectively. Hold one reply in each pair and check that both requests started.

### Implementation

- [X] T027 [P] [US3] Extend `src/NzbDrone.Core/Jobs/MissingContentSelector.cs` for [`Job.SearchScope`](data-model.md#persisted-definition) using the [three draw algorithms](data-model.md#run-local-selection). Apply scope after queue exclusion. Keep movie and season keys distinct, cover empty providers and apply the recipient draw independently to each winner. Extend `src/NzbDrone.Core.Test/JobTests/MissingContentSelectorFixture.cs` to prove SC-006 for both provider orders and all scopes, including a sole surviving pool.
- [X] T028 [P] [US3] Add translated labels for Search scope, its choices and Concurrent Searches in `src/NzbDrone.Core/Localization/Core/en.json`. Explain the difference in odds for uneven libraries, the effect of local queues and how many requests each choice permits.
- [X] T029 [P] [US3] Extend JobSettings and the editor in `frontend/src/Jobs/EditJobModal.tsx` with the [browser contract](contracts/jobs.md#browser-contract) using SelectInput and CheckInput. Initialize, restore and clear settings on type changes, keep compatible IDs and custom names, show the help and include both values in the explicit search payload even when concurrency is off.
- [X] T030 [US3] Keep Add Job on the hash scan regardless of registry order. Preserve existing changes and restore both fields in edit and draft handling in `frontend/src/Jobs/Jobs.tsx`. Preserve edits across failed validation, refresh, reconnect and navigation to application settings. Keep the common interval, action and refresh paths intact.
- [X] T031 [US3] Connect both providers to the mixed selector in `src/NzbDrone.Core/Jobs/SearchMissingContent.cs` after all reads complete. Process winners separately, overlap sends within each winner and preserve results across failures. After T026–T030, implement the run-level interface here to register [`Job.JobType`](data-model.md#persisted-definition) once with the [two-provider descriptor](contracts/jobs.md#definition-and-execution). Keep the handler independent of JobService. Verify both triggers use the same path.

### Automated integration checks

- [X] T032 [US3] Add execution coverage in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs` for manual and scheduled launches and all six combinations. Hold the first response with a bounded timeout, finish out of order and check independent History results. Exercise refusal, lost replies, changed destinations and no replacement sends. Use `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs` for deterministic timing and ownership cases.
- [X] T033 [P] [US3] Add API and History tests in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs`, `src/NzbDrone.Integration.Test/ApiTests/JobHistoryFixture.cs` and `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs`. Check a single two-provider descriptor, authorization, invalid saves, defaults, legacy input, busy conflicts, both latest-attempt shapes, SC-005, coverage warnings, redaction, retention and old reports after type changes.
- [X] T034 [P] [US3] Extend `src/NzbDrone.Automation.Test/MainPagesTest.cs` for editor defaults, preservation of false values, switching types, draft recovery, keyboard access, narrow layout, URL bases and translated History. Assert no commands on open, edit or save. Verify both providers and the existing scan through Jobs.

**Checkpoint** · Verify SC-004 and SC-006. Enumerate the 90-movie, 10-season case to prove season inclusion of 100%, 10% and 50% in contract order. Reverse provider order, block all movies and repeat. Check refusal, lost replies, a changed destination, duplicates and out-of-order completion. Verify exactly one result per selected app and no replacement sends.

## Phase 6 — Polish and cross-cutting checks

- [X] T035 [P] Refresh `src/Runarr.Api.V1/openapi.json` from the debug host and compare Jobs settings, History detail and both latest-attempt shapes with the [Jobs contract](contracts/jobs.md). Keep legacy scan responses compatible.
- [X] T036 [P] Check the completed editor and History dialog against the [browser contract](contracts/jobs.md#browser-contract). Resolve any keyboard, focus return, 375 px layout or URL-base regressions in `frontend/src/Jobs/EditJobModal.tsx` and `frontend/src/Jobs/JobHistoryDetailsModal.tsx` while preserving existing table layouts.
- [X] T037 Run `specs/004-search-missing-content/quickstart.md` end to end. Confirm nonempty suite results, both database engines, the six scope and concurrency combinations, scheduled and manual triggers, migration and recovery, redaction, access controls and legacy compatibility. Use disposable profiles and synthetic providers only. Keep the suites and the manual host separate.

**Release check** · For SC-005, distinguish no missing content, all queued, unreadable queue and uncertain delivery from History alone. Check partial versus failed runs, retained evidence after edits or deletion, expiry and absence of secrets, paths and raw replies. Back up the main database before migration and deploy the API and UI together. Local rollback cannot cancel an accepted Arr command.

## Dependencies and execution order

```text
Setup (T001) → Foundation (T002–T014)
  → US1 (T015–T022) → US2 (T023–T026) → US3 (T027–T034)
  → Polish (T035–T037)
```

This is the completion order. After setup and T002, finish T003–T005 together, then T006 and T007. Finish T008–T010 before T011–T014. Within the remaining phases, follow task order except for the independent groups below.

| Story | Parallel example | Integration point |
| --- | --- | --- |
| US1 | T015 reads movies, T016 handles the queue, T017 adds translations, T018 renders History and T019 tests selection in separate files. | T020–T022 combine and exercise Radarr directly. |
| US2 | T023 reads series, T024 handles the queue and T025 adds season presentation in separate files. T023 can start after the foundation. | T026 reuses the US1 coordinator and extends its fixtures. |
| US3 | T027 adds mixed selection, T028 translates controls and T029 builds the editor. | T030 follows T029. T031 publishes the completed job. Finish T032 before editing the same fixture in T033. T033 and T034 can be authored together. |

Run the integration and browser suites separately on isolated hosts. T035 and T036 can proceed together after the US3 checks. Finish both before T037.

## Implementation strategy

1. **Radarr** · Verify movie searches directly through the concrete handler. Keep it out of the public job catalogue.
2. **Sonarr** · Repeat with only Sonarr targets and verify the two queue identity sources.
3. **First public release** · Publish both providers together with the editor in T031. Exercise each single-provider path again through Jobs, then run the mixed and release checks.

## Coverage guide

| Requirements | Implementation | Automated checks |
| --- | --- | --- |
| FR-001, FR-002 | T003–T007, T011, T028–T031, T035–T036 | T002 database, T032 execution, T033 API, T034 browser |
| FR-003, FR-004, FR-006 | T009–T010, T013–T016, T020, T023–T026 | T019 selection, T022 Radarr, T026 Sonarr |
| FR-005, FR-007, FR-010 | T013, T020–T021, T026–T027, T031 | T019 and T027 selection, T022 and T026 providers, T032 execution |
| FR-008, FR-009 | T005, T008, T011–T012, T014, T017–T018, T020–T021, T025, T031 | T012 recovery, T032 execution, T033 API and History, T034 browser |

T001 establishes the baseline. T037 runs the [quickstart](quickstart.md) and all six success criteria.
