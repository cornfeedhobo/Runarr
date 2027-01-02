---
description: "Implementation tasks for the Runarr job runner MVP"
---

# Tasks: Job runner MVP

**Input** — [Specification](spec.md), [plan](plan.md), [research](research.md), [data model](data-model.md), [Arr reads](contracts/arr.md), [Jobs API and UI](contracts/jobs.md) and [quickstart](quickstart.md).

## Format and paths

Paths start at the repository root. Create files named below when absent. Follow task order unless the [dependency graph](#dependencies-and-execution-order) allows parallel work. Each `[P]` group uses separate files. Keep the plan's fixture coverage with the change it verifies. The old files in `src/NzbDrone.Core.Test/JobTests/` are commented out.

Field citations link to the defining section. `Job` refers to the stored job. The embedded attempt and its nested records use the field names from the [resource example](contracts/jobs.md#authenticated-runarr-api) in C# casing.

## Phase 1: Setup

**Goal** — Establish an isolated baseline before changing the schema or UI.

- [X] T001 Build `src/Runarr.sln` with the SDK in `global.json` and the Debug output flags in `specs/002-job-runner-mvp/quickstart.md`. Confirm `_output/net10.0/Runarr` and the test assemblies resolve. Record baseline failures separately.
- [X] T002 Install the locked dependencies from `yarn.lock` with Yarn Classic. Run the lint and production build scripts in `package.json` and verify `_output/UI/index.html`. Use a disposable environment for host and browser checks.

**Checkpoint** — The existing Jobs home page and Settings → Apps load. Keep production credentials and databases out of the fixtures.

## Phase 2: Foundational prerequisites

**Goal** — Give all three stories a common job record, target lookup and safe write path.

- [X] T003 [P] Add migration 046 in `src/NzbDrone.Core/Datastore/Migration/046_add_jobs.cs` using [data-model.md — `Job.Id`, `Job.Name`, `Job.ApplicationId`, `Job.IntervalMinutes`, `Job.NextDueUtc`, `Job.State`, `Job.LatestAttempt` and `Job.Revision`](data-model.md#stored-job). Cover fresh creation and upgrade from 045 without changing existing apps, commands or maintenance rows in `src/NzbDrone.Core.Test/Datastore/Migration/046_add_jobsFixture.cs`.
- [X] T004 [P] Define the embedded document in `src/NzbDrone.Core/Jobs/LatestAttempt.cs` per [data-model.md — `LatestAttempt.ApplicationId`, `LatestAttempt.ApplicationName`, `LatestAttempt.Trigger`, `LatestAttempt.StartedAt`, `LatestAttempt.FinishedAt`, `LatestAttempt.Reason`, `LatestAttempt.Counts`, `LatestAttempt.Findings` and `LatestAttempt.Unchecked`](data-model.md#latest-attempt). Model the nested [data-model.md — `Counts.Eligible`, `Counts.Checked`, `Counts.Flagged`, `Counts.Unchecked`, `Finding.Reference`, `Finding.Title`, `Finding.Filenames`, `Finding.Reason`, `UncheckedDownload.Reference`, `UncheckedDownload.Title` and `UncheckedDownload.Reason`](data-model.md#latest-attempt) using the registered embedded document converter.
- [X] T005 Define `Job` and its state enum in `src/NzbDrone.Core/Jobs/Job.cs` from the [stored job](data-model.md#stored-job). Register the Jobs table in `src/NzbDrone.Core/Datastore/TableMapping.cs` using the existing UTC and embedded document converters.
- [X] T006 [P] Implement `src/NzbDrone.Core/Jobs/JobRepository.cs` with BasicRepository and parameterized, revision-checked writes for edits, deletes, claims, worker transitions and recovery per the [run transitions](data-model.md#run-transitions). Check affected rows, return conflicts without dispatch and cover round trips, competing writers and stale completions on both database engines in `src/NzbDrone.Core.Test/JobTests/JobWriteFixture.cs`.
- [X] T007 [P] Define the response and editable-field mapping in `src/Runarr.Api.V1/Jobs/JobResource.cs` per [contracts/jobs.md](contracts/jobs.md#authenticated-runarr-api). Keep current target availability distinct from the attempt snapshot. Exclude revision, settings and raw upstream data. Allow input only for the documented settings and ID checks.
- [X] T008 Implement list, lookup, create, edit and delete in `src/NzbDrone.Core/Jobs/JobService.cs` using [data-model.md — `Job.Name`, `Job.JobType` and `Job.ApplicationIds`](data-model.md#stored-job). Resolve saved definitions through `src/NzbDrone.Core/Applications/ApplicationRepository.cs` and check implementation and settings locally. Reject busy mutations, preserve prior settings on errors and support missing targets, reassignment and independent deletion.

**Checkpoint** — A saved job survives reload. Renaming the app preserves the link. Removing it makes the target unavailable in the service response. Conflicting writes leave the winning attempt intact. No management operation contacts an app.

## Phase 3: User Story 1 — Find downloads with only hash-like filenames (P1)

**Goal** — Save and run a read-only scan from Jobs. Cover FR-001, FR-002, FR-003, FR-004, FR-005, FR-006, manual starts in FR-009, FR-010, FR-011 and FR-012.

**Independent test** — With two saved apps, use the three-download example in [Story 1](spec.md#user-story-1---find-downloads-with-only-hash-like-filenames-priority-p1). Save and reload without remote reads. Run against one app. Within two minutes find just the all-hash download, its title, reference, filenames and reason. Verify zero changes to files and queue entries.

### Implementation

- [X] T009 [P] [US1] Implement the two asynchronous GET operations in `src/NzbDrone.Core/Jobs/ArrQueueReader.cs` using `IHttpClient` and the connection conventions in `src/NzbDrone.Core/Applications/ApplicationBase.cs`. Follow the [Arr contract](contracts/arr.md) for provider flags, authentication, base path, encoding, sequential reads, timeouts, shutdown checks and suppressed diagnostics. Reject redirects and never send a preview request with an unsafe ID. Verify exact reads and no redirects with strict mocks in `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs`.
- [X] T010 [P] [US1] Classify candidate filenames independently of the HTTP response types in `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsWithHashFilenames.cs` per the [preview rules](contracts/arr.md#2-read-a-preview-per-eligible-group) and [spec hash rule](spec.md#assumptions). Handle both slash styles, rejected candidates and sidecars. Cover mixed packs, empty lists, every supported length, case, near misses, suffixes and misleading folders in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsWithHashFilenamesFixture.cs`.
- [X] T011 [US1] Validate pagination and eligibility in `src/NzbDrone.Core/Jobs/ArrQueueReader.cs` before reading any previews. Group across pages by [data-model.md — `Download.DownloadId`](data-model.md#transient-download) within one app. Use [data-model.md — `Download.RowIds`](data-model.md#transient-download) to check page coverage, keeping the grouping key independent of row IDs. Follow [queue coverage rules](contracts/arr.md#1-read-the-entire-queue) for duplicates, changed totals, conflicting states and missing references. Verify a pack split across pages produces one group and exercise both unknown-item flags in `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs`.
- [X] T012 [US1] Assemble the report in `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsWithHashFilenames.cs`. Read one preview per eligible usable ID. Skip the request for a missing or unsafe ID and record the group as unchecked by numeric queue reference. Sanitize titles and references, keep complete matching groups and compute [data-model.md — `Counts.Eligible`, `Counts.Checked`, `Counts.Flagged` and `Counts.Unchecked`](data-model.md#latest-attempt). Preserve unchecked groups and fail closed on incomplete queues from the first increment. Verify the successful empty queue and mixed-pack cases in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsWithHashFilenamesFixture.cs`.
- [X] T013 [US1] Implement the singleton runner in `src/NzbDrone.Core/Jobs/JobRunner.cs` using existing host lifecycle events. Apply [run transitions](data-model.md#run-transitions) to startup recovery, manual claims, current app lookup, tracked async dispatch and guarded completion. Stop accepting starts on shutdown. Observe dispatch and worker faults without leaking remote exceptions. Cover overlap, removal before execution, shutdown and late completion in `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs`.
- [X] T014 [US1] Publish committed changes from `src/NzbDrone.Core/Jobs/JobService.cs` and `src/NzbDrone.Core/Jobs/JobRunner.cs` through `src/NzbDrone.Core/Jobs/JobsUpdatedEvent.cs`. Emit no updates for rejected operations. Keep scan execution outside System → Tasks and the generic command queue.
- [X] T015 [P] [US1] Add the authenticated Jobs collection, item and Run Now operations in `src/Runarr.Api.V1/Jobs/JobController.cs`. Enforce the [API contract](contracts/jobs.md#authenticated-runarr-api), including route/body checks, error codes and immediate acceptance. Broadcast only a jobs sync on committed changes. Exercise both providers with a recording loopback responder, unauthorized requests, busy conflicts and read-only behavior in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs`.
- [X] T016 [P] [US1] Add a jobs sync handler in `frontend/src/Components/SignalRConnector.js` and refresh the active Jobs page on application changes through `frontend/src/Utilities/pagePopulator.js`. Preserve existing Settings updates and reconnect behavior.
- [X] T017 [P] [US1] Add localized labels for the job, controls, states, evidence, missing target, conflicts and loading errors in `src/NzbDrone.Core/Localization/Core/en.json`. Reuse existing strings for shared actions.
- [X] T018 [US1] Build the job form in `frontend/src/Jobs/EditJobModal.tsx` with the existing modal and form controls. Select only saved Sonarr and Radarr apps, link to Settings → Apps when needed, preserve invalid input and allow reassignment without exposing credentials.
- [X] T019 [US1] Render the last attempt in `frontend/src/Jobs/JobResult.tsx` using [browser behavior](contracts/jobs.md#browser-and-refresh). Show trigger, original target, available times, state, counts and suspected downloads as accessible plain text. Distinguish Never run, incomplete results and failures from a clean result.
- [X] T020 [US1] Wire `frontend/src/Jobs/Jobs.tsx` to the form, results, existing `fetchApplications` and authenticated `createAjaxRequest` helpers. Preserve the home heading and base path. Connect list, create, edit, Run Now and confirmed deletion to the [Jobs API](contracts/jobs.md#authenticated-runarr-api). Handle busy jobs, missing targets and load errors. Register and release the page populator, refetch on conflicts and prevent stale responses or refreshes from discarding edits. Extend `src/NzbDrone.Automation.Test/MainPagesTest.cs` for the home workflow.

**Checkpoint** — Demonstrate SC-001 and the manual portion of SC-003. A missing target blocks starts. Recreating its name leaves the original job unassigned. Saving, refreshing and deleting never start scans.

## Phase 4: User Story 2 — Check the queue on a schedule (P1)

**Goal** — Run the same scan unattended on a fixed cadence. Cover FR-009 through FR-012 and the scheduling portion of FR-002.

**Independent test** — Set a two-minute interval and close the browser. Compare successive scheduled starts by reopening Jobs after each. Run manually between slots, change the interval, then disable it. Confirm Run Now remains available and no Arr event can start the scan.

### Implementation

- [X] T021 [P] [US2] Implement UTC interval validation and next-slot arithmetic in `src/NzbDrone.Core/Jobs/JobSchedule.cs` for [data-model.md — `Job.IntervalMinutes` and `Job.NextDueUtc`](data-model.md#stored-job) using the [schedule arithmetic](data-model.md#schedule-arithmetic). Supply time explicitly. Cover invalid values, overflow, unchanged edits and a manual run crossing a due time between ticks in `src/NzbDrone.Core.Test/JobTests/JobScheduleFixture.cs`.
- [X] T022 [P] [US2] Add due selection and guarded scheduled claims in `src/NzbDrone.Core/Jobs/JobRepository.cs` per [data-model.md — `Job.NextDueUtc`, `Job.Revision` and `Job.State`](data-model.md#stored-job). Commit the supplied next slot atomically with the claim. Reject stale due times and verify competing manual starts, edits and busy rows in `src/NzbDrone.Core.Test/JobTests/JobWriteFixture.cs`.
- [X] T023 [US2] Apply the [schedule rules](data-model.md#schedule-arithmetic) on create, edit, disable and target reassignment in `src/NzbDrone.Core/Jobs/JobService.cs`. Expose the effective next slot while busy in `src/Runarr.Api.V1/Jobs/JobResource.cs`. Enable interval input and return interval errors without changing the saved job in `src/Runarr.Api.V1/Jobs/JobController.cs`.
- [X] T024 [US2] Integrate a non-overlapping 30-second due check in `src/NzbDrone.Core/Jobs/JobRunner.cs`. Skip missed slots during startup recovery before enabling starts. On each tick, claim due idle jobs through the same path as Run Now. Advance past unavailable targets and any slots crossed during a run, including on failure. Preserve future due times. Track workers separately so one scan cannot block other jobs. Stop the timer on shutdown. Exercise stale ticks, three missed slots, recovery after failure and competing triggers in `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs`.
- [X] T025 [US2] Add optional interval editing and field errors in `frontend/src/Jobs/EditJobModal.tsx`, show cadence and local next due time in `frontend/src/Jobs/Jobs.tsx` and localize labels in `src/NzbDrone.Core/Localization/Core/en.json`. Leave scheduling off for new jobs and offer no event control. Cover changing and clearing the interval in `src/NzbDrone.Automation.Test/MainPagesTest.cs`.

**Checkpoint** — Demonstrate SC-004. Five consecutive idle starts occur within 60 seconds of their due times. Simultaneous triggers launch once, three missed slots produce no replay and ten unrelated events produce zero starts (SC-003).

## Phase 5: User Story 3 — Tell a clean scan from an incomplete one (P1)

**Goal** — Explain missing coverage and failed scans without exposing remote data. Cover FR-007, FR-008 and the outcome details in FR-011.

**Independent test** — Use Run Now with an empty queue, the mixed SC-002 fixture, a broken second page and an interrupted request. Inspect each result before starting the next run. Correct the connection in Settings → Apps and repeat without editing the job.

### Implementation

- [X] T026 [P] [US3] Map transport, authentication, timeout, protocol and coverage errors in `src/NzbDrone.Core/Jobs/ArrQueueReader.cs` according to [failure boundaries](contracts/arr.md#failure-boundaries). Distinguish queue failures from individual preview errors. Exercise 401, timeout, redirect, malformed JSON and changed pagination with sensitive dummy values in `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs`.
- [X] T027 [P] [US3] Add localized explanations for each safe code in [contracts/arr.md](contracts/arr.md#failure-boundaries) and [contracts/jobs.md](contracts/jobs.md#authenticated-runarr-api) to `src/NzbDrone.Core/Localization/Core/en.json`. Include actionable recovery text for missing targets and failed attempts.
- [X] T028 [US3] Carry per-download reasons through `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsWithHashFilenames.cs` per [data-model.md — `UncheckedDownload.Reference`, `UncheckedDownload.Title` and `UncheckedDownload.Reason`](data-model.md#latest-attempt). Handle missing or unsafe IDs, mismatched previews, empty lists and missing names. Continue scanning other groups. Cover the complete SC-002 example in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsWithHashFilenamesFixture.cs`.
- [X] T029 [US3] Preserve the [latest attempt](data-model.md#latest-attempt) failure details in `src/NzbDrone.Core/Jobs/JobRunner.cs` and `src/Runarr.Api.V1/Jobs/JobResource.cs`. Ensure a failed or interrupted scan cannot expose previous findings. Exercise connection repair, restart during a held read, safe responses and payload-free broadcasts in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs`.
- [X] T030 [US3] Show per-download unchecked reasons alongside valid findings and show recovery guidance for failed or interrupted attempts in `frontend/src/Jobs/JobResult.tsx`. Verify zero matches versus incomplete coverage, reconnect and successful rerun in `src/NzbDrone.Automation.Test/MainPagesTest.cs`.

**Checkpoint** — Demonstrate SC-002 and SC-005. The mixed queue produces six eligible, four checked, two flagged and two unchecked. An operator can tell a clean scan, partial scan, failure and interruption apart without reading logs.

## Phase 6: Polish and cross-cutting concerns

**Goal** — Confirm the published interface, regression coverage and complete MVP.

- [X] T031 Rebuild `src/Runarr.sln` with the [Debug flags](quickstart.md#build-and-test). Regenerate `src/Runarr.Api.V1/openapi.json` from that host’s `/docs/v1/openapi.json` and stop the host before running the suites. Compare all seven operations and their schemas with [contracts/jobs.md](contracts/jobs.md). Check that internal fields and unrelated route changes are absent.
- [X] T032 Follow `specs/002-job-runner-mvp/quickstart.md` in isolation. Build the UI and backend, run the listed suites and both database variants, and confirm nonzero fixture counts. Check existing app connections and System → Tasks alongside Jobs. Stop test hosts before the local smoke test.
- [X] T033 Walk the [acceptance matrix](quickstart.md#acceptance-matrix) in `specs/002-job-runner-mvp/quickstart.md` against both providers with synthetic data. Check desktop and mobile keyboard access, configured base path, strict GET counts, credential and path redaction, restart and reconnect. Resolve discrepancies in the owning files and rerun affected checks.

**Checkpoint** — All five success criteria hold. The feature adds no remote writes, event receiver, download client access or new maintenance commands.

## Job types and multiple apps

- [X] T034 Migrate saved jobs from one app ID to a list in migration 047 and retain their latest reports, schedules and revisions.
- [X] T035 Expose registered job types and compatible providers through `GET /jobs/types`. Validate the selected type and app IDs on create and edit.
- [X] T036 Share one claim and schedule across all selected apps. Isolate errors per app and test independent results for identical download IDs.
- [X] T037 Add the type dropdown and checkbox multi-select to Add Job and Edit Job. Show per-app results and overall counts. Verify selection and persistence in Chrome.

## Dependencies and execution order

```text
Setup T001–T002 → Foundation T003–T008 → US1 T009–T020
                                            ├─ US2 T021–T025 ─┐
                                            └─ US3 T026–T030 ─┴─ Polish T031–T033
```

- Setup precedes schema changes. Run T003 and T004 together, then T005. T006 and T007 can proceed together before T008.
- US1 delivers the first runnable increment. US2 and US3 each build on US1. US2 can exercise scheduling against a healthy app. US3 can exercise coverage using only manual starts.
- For parallel delivery after US1, use the order below. For a single story, follow its numbered tasks independently. Complete both stories before T031.

| After US1 | Scheduling | Failure reporting |
| --- | --- | --- |
| First | T021 and T022 | T026 and T027 |
| Next | T023 then T024 | T028 |
| After both finish | T025 | T029 |
| After T025 and T029 | — | T030 |

This order gives each writer exclusive access to the runner, API resource, translations and browser fixture when needed.

## Parallel examples

| Story | Start together | Join point |
| --- | --- | --- |
| US1 | T009 handles outbound reads while T010 classifies candidate names. After T014, T015, T016 and T017 cover the API, browser refresh and labels. | Join the scan work at T012 and integrate the page at T020. |
| US2 | T021 computes cadence while T022 implements database writes using supplied instants. | T023 and T024 apply both pieces. |
| US3 | T026 maps upstream errors while T027 localizes the agreed reason codes. | T028–T029 carry the codes to the UI in T030. |

## Implementation strategy

1. **First demonstration** — Complete setup, foundation and US1. Save a manual job and inspect one suspected download. Keep incomplete evidence visible from the start.
2. **Complete the MVP** — Add US2 and US3. All three stories are P1. Use each independent test before combining the changes.
3. **Release check** — Finish Phase 6 using disposable app and database fixtures. Keep scripts, automatic remediation, notifications and historical reports outside this feature.
