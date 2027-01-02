---
description: "Implementation tasks for Queue - remove downloads from the wrong series"
---

# Tasks — Queue - remove downloads from the wrong series

**Inputs** · [Plan](plan.md) · [Specification](spec.md) · [Research](research.md) · [Data model](data-model.md) · [Jobs contract](contracts/jobs.md) · [Remote contract](contracts/remotes.md) · [Validation guide](quickstart.md)

Paths start at the repository root. [P] marks tasks that can run together in the groups below. [US1]–[US3] refer to the specification. Each checkpoint uses synthetic data. Never point this workflow at a real queue.

Field links use the model’s JSON names. `SonarrSettings` is the Sonarr application, `Cleanup` is the stored cleanup object, `Item` is an entry in its items array and `Episode` is an entry in the item's episodes array. Working fields refer to the named observations in the model.

## Phase 1 — Setup

**Goal** — Establish an isolated baseline for the current scan, search and job runner.

- [X] T001 Follow the build and isolation instructions in `specs/005-remove-wrong-series-downloads/quickstart.md` for `src/Runarr.sln` and `package.json`. Confirm existing Jobs fixtures run, record the current scan's GETs from `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs` and identify the strict HTTP double and disposable database setup in `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs`.

## Phase 2 — Foundation

**Goal** — Prepare shared configuration, evidence and runner inputs before integrating any cleanup behavior.

- [X] T002 [P] Add advanced fields and validation in `src/NzbDrone.Core/Applications/Sonarr/SonarrSettings.cs` for [`SonarrSettings.nzbDavClientName`, `SonarrSettings.nzbDavBaseUrl`, `SonarrSettings.nzbDavApiKey`](data-model.md#saved-configuration). Reuse URL checks from `src/NzbDrone.Core/Applications/ApplicationSettingsValidator.cs` and the existing private field mask. Cover invalid combinations and the unchanged connection test in `src/NzbDrone.Core.Test/Applications/ApplicationConnectionFixture.cs`.
- [X] T003 [P] Define [`AppEvidence.cleanup`, `JobRunApps.Evidence`, `Cleanup.items[]`, `Cleanup.removed`, `Cleanup.kept`, `Cleanup.failed`, `Cleanup.unconfirmed`](data-model.md#stored-evidence) and their item records in `src/NzbDrone.Core/Jobs/LatestAttempt.cs`. Derive totals from the ordered results. Round-trip old and new JSON in `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs` without schema changes.
- [X] T004 Implement the [NZBdav binding rules](contracts/jobs.md#optional-nzbdav-verification) in the application mapper used by `src/Runarr.Api.V1/Applications/ApplicationController.cs` before `src/Runarr.Api.V1/ProviderResource.cs` restores masked values. Cover create, omitted legacy edits, partial edits, clearing, same-binding masks and changed destinations in `src/Runarr.Api.V1.Test/ClientSchemaTests/SchemaBuilderFixture.cs`. Reject reuse of a masked secret after rebinding, including on forced saves.
- [X] T005 Pass the [mutation boundary’s attempted set and current-target check](data-model.md#per-app-working-data) from `src/NzbDrone.Core/Jobs/JobRunner.cs` through `src/NzbDrone.Core/Jobs/IJobHandler.cs`. Resolve the saved app again for the callback and compare provider, destination and credentials including verifier settings. Update `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsWithHashFilenames.cs` and `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs` for the signature. Branch on cleanup evidence before scan counts for the [app state](data-model.md#transitions-and-aggregation). Preserve the scan request sequence and search path.

**Checkpoint** — Build the backend and UI. Verify masked values stay private and old settings, reports and handlers still work. Keep per-run state out of singleton fields.

## Phase 3 — US1 · Clear confirmed mismatches (P1)

**Goal** — Prove the complete removal path for one independently confirmed episode per transfer. Keep multi-member transfers until US2.

**Independent test** — With the [two reference releases](research.md#how-can-runarr-tell-the-shows-apart), run the concrete handler against fake services. Require two correctly flagged Sonarr deletes, both entries absent on both sides, an unchanged library and no writes on a second run.

### Implementation

- [X] T006 [P] [US1] Build the full [Sonarr read set](contracts/remotes.md#sonarr-reads) in `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs` using ArrReader from `src/NzbDrone.Core/Jobs/ArrQueueReader.cs`. Populate [`Snapshot.rows`, `Snapshot.rowId`, `Snapshot.client`, `Snapshot.downloadId`, `Snapshot.outputPath`, `Transfer.client`, `Transfer.downloadId`, `Transfer.rowIds`, `Transfer.title`, `Transfer.outputPath`, `Transfer.size`, `Transfer.seriesId`, `Transfer.tvdbId`, `Transfer.episodeIds`, `Transfer.status`, `Transfer.importState`, `Transfer.previews`, `Transfer.previews[].path`, `Transfer.previews[].size`, `Transfer.previews[].episodes`](data-model.md#per-app-working-data). Validate all pages before filtering. Keep unknown rows and unfiltered preview paths and sizes. Initially skip any group with multiple rows or candidates.
- [X] T007 [P] [US1] Parse release and preview leaves in `src/NzbDrone.Core/Jobs/WrongSeriesMatcher.cs` using [`Match.show`, `Match.season`, `Match.number`, `Match.title`, `Match.tvdbId`, `Match.tvmazeId`](data-model.md#per-app-working-data) and the [episode rules](contracts/remotes.md#episode-evidence). Handle media plus stream extensions, preserve digits and compare normalized exact tuples. Veto any intended match across all seasons. Require agreement with one independent alternative and check exact local alternatives for conflicts.
- [X] T008 [P] [US1] Implement [TVmaze search, aliases and episode reads](contracts/remotes.md#episode-evidence) in `src/NzbDrone.Core/Jobs/TvmazeLookup.cs`. Isolate public requests from app credentials, validate the extracted query and numeric IDs, enforce the host limiter and 429 backoff, and cache responses and failures per app run. Distinguish no matching listing from an incomplete lookup.
- [X] T009 [P] [US1] Implement [NZBdav preflight and verification](contracts/remotes.md#nzbdav-verification) in `src/NzbDrone.Core/Jobs/NzbDavVerifier.cs`. Use only the matching saved binding and its own header. Check complete active and filtered history views, GUID, name, category when available and transfer bytes. Keep absent binding, contradictory data and unreadable data distinct. Never send a downloader write.
- [X] T010 [US1] Enforce [output isolation](contracts/remotes.md#sonarr-reads) in `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs` before accepting any candidate. Compare remote path components against library roots, series paths and all other transfers. Reject unsafe or overlapping outputs and escaped previews. Cover Unix and Windows cases, numeric suffixes and the two stream pointers in `src/NzbDrone.Core.Test/JobTests/WrongSeriesClientFixture.cs`.
- [X] T011 [US1] Add the single-row [Sonarr deletion and confirmation protocol](contracts/remotes.md#the-only-write) to `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs`. Verify the four flags, empty body, cancellation, URL base, credential separation, timeout, disabled redirects, suppressed logging and zero retry or fallback writes in `src/NzbDrone.Core.Test/JobTests/WrongSeriesClientFixture.cs`. Include lost replies and stale presence.
- [X] T012 [US1] Compose T006–T011 in `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs` without attaching the discovery interface yet. Process original groups sequentially. Serialize final rechecks and dispatch across cleanup jobs with the [planned gate](plan.md#phase-1--design-and-validation). Recheck settings, identity, eligibility, paths, preview, match, bound verifier and final queue membership. Honor cancellation, mark attempted before dispatch and release the gate on all exits.
- [X] T013 [US1] In `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs` reconcile independent observations into [`Item.sonarr`, `Item.downloader`, `Item.outcome`, `Item.reason`](data-model.md#stored-evidence) using the [outcome table](data-model.md#transitions-and-aggregation). Retain known evidence when the other read fails. Stop on an incomplete full queue, isolate individual failures and distinguish a missing verifier from a failed configured precheck.
- [X] T014 [US1] Add the [job descriptor and warning](contracts/jobs.md#jobs) to `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs` and `src/NzbDrone.Core/Localization/Core/en.json`. Use existing validation in `src/NzbDrone.Core/Jobs/JobService.cs` for [`Job.name`, `Job.jobType`, `Job.applicationIds`, `Job.intervalMinutes`](data-model.md#saved-configuration). In `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs` use a fixture-only handler binding and the real runner with strict fake responses to exercise both reference matches manually and on schedule. Assert no writes on save or repeat.

**Checkpoint** — Exercise malformed metadata, ambiguous aliases, incomplete NZBdav pages, wrong GUIDs, 429 responses and unavailable verification. Verify the exact requests and observations from the independent test. Include the original Star Trek outside the library and the existing copy of The Big Sleep. The concrete handler remains unavailable to production jobs.

## Phase 4 — US2 · Preserve ambiguous downloads (P1)

**Goal** — Evaluate a whole transfer, including packs, without discarding usable, ambiguous or changed content.

**Independent test** — Run the [35-transfer scenario](quickstart.md#prove-the-workflow) with the same warning on every item. Keep all 29 Rocko and four Cowboy Bebop downloads. Separately remove one fully proven pack once and keep every mixed or changed variant.

### Implementation

- [X] T015 [P] [US2] Extend `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs` to assemble complete [snapshot groups](data-model.md#per-app-working-data) across pages. Track missing identities separately. Reject cross-client ID collisions, mixed states, unknown members, inconsistent targets and conflicting paths. Verify grouping and page changes in `src/NzbDrone.Core.Test/JobTests/WrongSeriesClientFixture.cs`.
- [X] T016 [P] [US2] Extend `src/NzbDrone.Core/Jobs/WrongSeriesMatcher.cs` to reconcile season-pack labels, queued episode numbers and every file or segment under the [episode evidence contract](contracts/remotes.md#episode-evidence). Require the same unique alternative for the entire transfer. Cover translated names, aliases, alternate order, combined segments, incomplete evidence and conflicting TVDB IDs in `src/NzbDrone.Core.Test/JobTests/WrongSeriesMatcherFixture.cs`.
- [X] T017 [US2] Replace the single-member restriction in `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs` only after T015 and T016. Compare original and fresh member sets and preview multisets independently of order. Apply [`Mutation boundary.attempted`](data-model.md#per-app-working-data) across selected apps and send one request for an unchanged qualifying group. Never enqueue replacements observed during rechecks.
- [X] T018 [US2] Exercise the guarded path in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs` against the full SC-001 sample and SC-002 variants from [quickstart.md](quickstart.md#prove-the-workflow). Change membership, status, row identity, preview, target and credentials between reads. Simulate overlapping definitions, cancellation and a shared download after a lost reply. Check every remote write and verify the gate releases.

**Checkpoint** — Require two removals, 33 retained and zero library changes. Require no writes for active, incomplete, unsafe, stale or mixed transfers. Repeat the successful run and verify zero new writes.

## Phase 5 — US3 · Verify cleanup in History (P2)

**Goal** — Explain every decision and each system's result, including uncertainty. Expose the job with the completed warning and report.

**Independent test** — Give one instance an unreadable queue and let another clear a Sonarr entry without downloader confirmation. Require a Failed app, a Partial app and a Partial run. From History alone distinguish those results from a successful empty check, an intentional skip and a rejection.

### Implementation

- [X] T019 [P] [US3] Populate and sanitize [`Item.reference`, `Item.title`, `Item.client`, `Item.intended`, `Item.alternative`, `Item.episodes[]`, `Episode.season`, `Episode.number`, `Episode.title`, `Episode.intendedTitle`](data-model.md#stored-evidence) in `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs`. Retain [`Item.intended.title`, `Item.intended.tvdbId`, `Item.alternative.title`, `Item.alternative.tvdbId`, `Item.alternative.tvmazeId`](data-model.md#stored-evidence) and match evidence on failure. Guarantee one result per blocked transfer, including skipped groups. Keep display fallbacks separate from identity checks.
- [X] T020 [P] [US3] Project cleanup through JobHistoryDetail and both latest-attempt shapes in `src/NzbDrone.Core/Jobs/JobHistoryRepository.cs` per the [History contract](contracts/jobs.md#history-and-latest-attempt). Preserve light list rows. Check null legacy evidence, per-app isolation, retained reports after edits and expiry in `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs`.
- [X] T021 [P] [US3] Map the [History detail response](contracts/jobs.md#history-and-latest-attempt) in `frontend/src/Jobs/JobHistoryTypes.ts` and select the recorded cleanup type label in `frontend/src/Jobs/JobHistoryDetailsModal.tsx`. Preserve prior job types and absent evidence.
- [X] T022 [P] [US3] Supply localized labels for every [reason and side state](contracts/jobs.md#history-and-latest-attempt), counters, interrupted runs, NZBdav settings and TVmaze attribution in `src/NzbDrone.Core/Localization/Core/en.json`. Reuse existing labels where their meanings match.
- [X] T023 [US3] Complete [`AppEvidence.reason`](data-model.md#stored-evidence) and [app aggregation](data-model.md#transitions-and-aggregation) in `src/NzbDrone.Core/Jobs/JobRunner.cs` and `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs`. Preserve earlier evidence on a later queue failure. Cover initial and subsequent read failures, missing targets, refusal, unknown confirmation, zero results, remaining work, interruption and recovery without replay in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs`.
- [X] T024 [US3] Render the [cleanup report](contracts/jobs.md#history-and-latest-attempt) in `frontend/src/Jobs/JobResult.tsx` with counts, expandable per-item evidence, both side states and distinct empty, unavailable and interrupted messages. Add TVmaze attribution, terms and safe links. Check keyboard handling and wrapping at 375 px in `frontend/src/Jobs/JobHistory.css`.
- [X] T025 [US3] Attach `IAppJobHandler` in `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs` and remove the fixture-only binding in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs`. Verify discovery exposes exactly one Sonarr-only descriptor. Use the existing picker in `frontend/src/Jobs/Jobs.tsx` and `frontend/src/Jobs/EditJobModal.tsx`. Confirm the scan default, hidden search controls, invalid selection handling and visible deletion, external lookup and verification warnings.
- [X] T026 [US3] Exercise the [authenticated Jobs and History flows](contracts/jobs.md) in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs` and `src/NzbDrone.Integration.Test/ApiTests/JobHistoryFixture.cs` using loopback apps with an unparseable release. Verify access denial, invalid saves, busy conflicts, both triggers, redacted details, latest results and sync-only events. Require one kept item and zero writes or public calls.

**Checkpoint** — Verify SC-003, the two positive explanations, old report rendering and correct totals after job edits. Check that neither credentials nor full paths appear in API output, logs or notifications.

## Phase 6 — Polish and cross-cutting checks

- [X] T027 [P] Refresh `src/Runarr.Api.V1/openapi.json` from the disposable debug host's `/docs/v1/openapi.json`. Compare detail and both latest-attempt shapes to [contracts/jobs.md](contracts/jobs.md#history-and-latest-attempt). Check older scan and search responses remain compatible.
- [X] T028 [P] Extend `src/NzbDrone.Automation.Test/MainPagesTest.cs` for the [browser workflow](quickstart.md#prove-the-workflow). Check advanced secret masking, warning before save, job type changes, keyboard access, URL bases, narrow layouts and History. Use loopback data only.
- [X] T029 Run `specs/005-remove-wrong-series-downloads/quickstart.md` against the completed `src/Runarr.sln` and `package.json` builds. Require matching tests in each suite, SQLite and isolated PostgreSQL results, passing lint, passing scan and search regression checks, and all three success criteria. Run host suites separately and record any unavailable check.

## Dependencies and execution order

```text
Setup T001 → Foundation (T002 + T003) → T004 → T005
  → US1 (T006 + T007 + T008 + T009) → T010–T014
  → US2 (T015 + T016) → T017–T018
  → US3 (T019 + T020 + T021 + T022) → T023–T026
  → Polish (T027 + T028) → T029
```

Follow numeric order outside the parallel groups. US2 builds on US1's guarded single-transfer path. US3 can use prepared evidence for isolated UI checks. Its public registration waits for both P1 checkpoints and the finished report. T027 and T028 can be authored together. Run the debug host and browser harness separately.

### Parallel examples by user story

| Story | Independent work | Join |
| --- | --- | --- |
| US1 | T006 reads Sonarr, T007 matches tuples, T008 reads TVmaze and T009 verifies NZBdav. | T010–T011 finish the Sonarr client before T012 composes all four components. |
| US2 | T015 assembles whole transfers while T016 reconciles episode sets. | T017 enables packs only after both controls pass. |
| US3 | T019 prepares safe evidence, T020 projects it, T021 types the response and T022 supplies translations. | T023–T024 finish outcomes and rendering before T025 registers the job. |

## Implementation strategy

1. **Internal MVP** — Complete T001–T014 and demonstrate both reference removals against simulated services. Keep the descriptor out of production discovery.
2. **Safety checks** — Finish T015–T018 and prove that all 33 controls survive. A matching warning or ambiguous file never authorizes removal.
3. **Public delivery** — Complete T019–T029 and ship the API and UI together. No live cleanup is part of validation. Remote file deletion cannot be reversed by rolling back Runarr.

| Specification | Implementation and checks |
| --- | --- |
| FR-001 | T002, T004, T014, T025–T028 |
| FR-002, FR-003 | T006–T008, T015–T018 |
| FR-004, FR-005 | T005, T009–T012, T017–T018 |
| FR-006, FR-007, FR-008 | T003, T005, T009, T011–T013, T019–T024, T026–T028 |
| SC-001, SC-002, SC-003 | T014, T018, T023, T026, T028–T029 |
