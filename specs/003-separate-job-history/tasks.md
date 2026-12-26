---
description: "Implementation tasks for Runarr Jobs and run history"
---

# Tasks — Jobs and run history

**Input** — [Specification](spec.md), [plan](plan.md), [research](research.md), [data model](data-model.md), [HTTP contract](contracts/jobs-api.md), [browser contract](contracts/browser.md) and [validation guide](quickstart.md).

## Format and paths

Paths start at the repository root. Create named files when absent. Follow the [execution order](#dependencies-and-execution-order). Run only the listed `[P]` groups concurrently. Keep fixture updates with the behavior they cover. Use each story’s independent check at its checkpoint.

Field links use the record names in [Stored records](data-model.md#stored-records). `App evidence` names the embedded document. A trailing question mark in the model denotes nullability and is excluded from the field name.

## Phase 1 — Setup

**Goal** — Establish an isolated baseline before changing the database or the browser.

- [X] T001 Install dependencies from `yarn.lock` using Yarn Classic and run the lint and production build scripts from `package.json` per `specs/003-separate-job-history/quickstart.md`. Confirm `_output/UI/index.html` exists.
- [X] T002 Build `src/Runarr.sln` with the SDK in `global.json` and the Debug flags in `specs/003-separate-job-history/quickstart.md`. Record existing failures separately. Prepare disposable SQLite and PostgreSQL databases and a matching browser driver. Keep the test harness isolated from running Runarr instances.

**Checkpoint** — The current host, UI and fixture assemblies are available. A pre-upgrade copy can be restored without touching a live profile.

## Phase 2 — Shared foundations

**Goal** — Let Jobs display current availability, let the editor delete a definition safely and give History durable results. Complete this phase before the story checkpoints. Apply the schema and its runtime changes as one upgrade. The shared tasks cover FR-005, FR-012, FR-014 and FR-015.

### Storage and common controls

- [X] T003 [P] Create `src/NzbDrone.Core/Datastore/Migration/048_job_history.cs` after 047. Build the two tables, indexes and ownership relationship from [Stored records](data-model.md#stored-records). Follow [migration 048](data-model.md#migration-048) for transactional import, unknown values, deadlines, row reconciliation and removal of [data-model.md — `Jobs.LatestAttempt`](data-model.md#migration-048). Cover rollback, SQLite identity continuity and SC-006 in `src/NzbDrone.Core.Test/Datastore/Migration/048_job_historyFixture.cs`. Leave 046 and 047 intact.
- [X] T004 [P] Define the run model in `src/NzbDrone.Core/Jobs/JobRun.cs` using [data-model.md — `JobRuns.Id`, `JobRuns.JobId`, `JobRuns.JobName`, `JobRuns.JobType`, `JobRuns.Trigger`, `JobRuns.AcceptedAt`, `JobRuns.StartedAt`, `JobRuns.FinishedAt`, `JobRuns.State` and `JobRuns.ExpiresAt`](data-model.md#stored-records). Reuse the job state vocabulary and UTC mappings.
- [X] T005 [P] Define the app result in `src/NzbDrone.Core/Jobs/JobRunApp.cs` from [data-model.md — `JobRunApps.Id`, `JobRunApps.RunId`, `JobRunApps.Ordinal`, `JobRunApps.ApplicationId`, `JobRunApps.ApplicationName`, `JobRunApps.State`, `JobRunApps.StartedAt`, `JobRunApps.FinishedAt` and `JobRunApps.Evidence`](data-model.md#stored-records). Reuse the report records in `src/NzbDrone.Core/Jobs/LatestAttempt.cs` for [data-model.md — `App evidence.reason`, `App evidence.counts`, `App evidence.findings` and `App evidence.unchecked`](data-model.md#stored-records). Keep the scan handler independent of the v1 aggregate. Adapt `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs` to exercise one app.
- [X] T006 [P] Add keyboard-operable sorting, visible focus and header sort semantics in `frontend/src/Components/Table/TableHeaderCell.js` and `frontend/src/Components/Table/TableHeaderCell.css`. Give the options gear and pager localized accessible names in `frontend/src/Components/Table/Table.js` and `frontend/src/Components/Table/TablePager.js`. Preserve existing table consumers.
- [X] T007 [P] Add the status text, action names, editor hints, deletion warning, unknown and missing labels, filter, continuation, report, expiry and retry strings from [the browser contract](contracts/browser.md) to `src/NzbDrone.Core/Localization/Core/en.json`. Reuse existing translations and safe scan reasons.
- [X] T008 Register both new models in `src/NzbDrone.Core/Datastore/TableMapping.cs`. Remove the attempt property from `src/NzbDrone.Core/Jobs/Job.cs` and its SQL writes in `src/NzbDrone.Core/Jobs/JobRepository.cs`. Preserve [data-model.md — `Jobs.Id`, `Jobs.Name`, `Jobs.JobType`, `Jobs.ApplicationIds`, `Jobs.IntervalMinutes`, `Jobs.NextDueUtc`, `Jobs.State` and `Jobs.Revision`](data-model.md#stored-records) across migration, guarded updates and idle deletion.

### Runner and compatibility

- [X] T009 Extend `src/NzbDrone.Core/Jobs/JobRepository.cs` to claim a job and insert its snapshot and ordered app rows on the same connection and transaction per [Claim](data-model.md#lifecycle-and-transaction-boundaries). Update `src/NzbDrone.Core.Test/JobTests/JobWriteFixture.cs` for competing starts, stale revisions, changed due times and rollback on a failed child insert.
- [X] T010 Implement guarded start, per-app checkpoint, final commit and recovery writes in `src/NzbDrone.Core/Jobs/JobRepository.cs` per [transaction boundaries](data-model.md#lifecycle-and-transaction-boundaries). Protect completed rows from stale workers. Commit the final result, outcome, deadline, release and schedule together. Advance in-memory revisions after commit.
- [X] T011 Wire manual and scheduled execution in `src/NzbDrone.Core/Jobs/JobRunner.cs` to T009–T010. Preserve readiness, skipped slots and all-missing behavior. Dispatch after commit, resolve each saved target by ID, keep requests outside transactions, checkpoint failures independently and handle dispatch failure. Preserve the [Arr scan rules](../002-job-runner-mvp/contracts/arr.md) and emit payload-free updates after commits.
- [X] T012 Recover interrupted work before polling in `src/NzbDrone.Core/Jobs/JobRunner.cs` using `src/NzbDrone.Core/Jobs/JobSchedule.cs` for cadence. Adapt `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs` to inspect retained groups for partial outcomes, all-app failures, skipped starts, restart after one checkpoint, repeat recovery and stale completion.
- [X] T013 Implement shared [retention and reads](data-model.md#retention-and-reads) in `src/NzbDrone.Core/Jobs/JobHistoryRepository.cs`. Support batch selection of the latest visible group for each requested definition and transactional removal of expired groups. Cover exact expiry, active work, deletion, same-name replacements and repeated cleanup in `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs`.
- [X] T014 [P] Wire physical cleanup into existing housekeeping via `src/NzbDrone.Core/Housekeeping/Housekeepers/TrimJobHistory.cs` using the repository operation from T013. Keep cleanup safe to retry without registering a public command.
- [X] T015 [P] Map retained results to the [v1 compatibility shapes](contracts/jobs-api.md#definitions-and-compatibility) in `src/Runarr.Api.V1/Jobs/JobResource.cs` and `src/Runarr.Api.V1/Jobs/JobController.cs`. Use T013 for collection and single-resource reads, including create, update and accepted-run responses. Preserve the legacy request form and existing polling assertions in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs`. Apply private, no-store headers to evidence-bearing responses.

**Checkpoint** — Demonstrate SC-006 on both engines. Three definitions survive, the retained single and double produce three app rows, and the expired attempt produces none. The current v1 client can still read its reports. Deletion stops scheduling and retains evidence. Verify rejected claims leave zero rows and restart preserves completed children.

## Phase 3 — User Story 1 · Manage jobs from a compact table (P1, MVP)

**Goal** — Compare and run definitions from the home page. Cover FR-001, FR-002, FR-003, FR-004, FR-005, FR-016 and FR-017. US3 connects the History action when its destination exists.

**Independent check** — Use manual, scheduled, running and missing-app definitions with one 100-finding report. Check ordering, totals, independent actions, overflow and no embedded evidence. Add six more ordinary jobs for SC-001. Repeat with no saved apps.

- [X] T016 [P] [US1] Add the `includeLatestAttempt=false` collection path to `src/Runarr.Api.V1/Jobs/JobController.cs`. Bypass the report lookup and omit the field. Exercise both modes and their defaults in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs`.
- [X] T017 [P] [US1] Define the Jobs columns and options reducer in `frontend/src/Store/Actions/jobsActions.js`. Register it in `frontend/src/Store/Actions/index.js` and `frontend/src/App/State/AppState.ts`. Persist only `jobs.columns` with the existing column merge and pin the required columns from [Shared table](contracts/browser.md#shared-table).
- [X] T018 [P] [US1] Create the localized row in `frontend/src/Jobs/JobRow.tsx`. Move the Job definition type out of `frontend/src/Jobs/JobResult.tsx` and drop its report fields when switching the page to this row. Implement busy-first availability, missing-target explanations, compact app labels with an accessible overflow disclosure, recognizable truncated names, local next run, schedule and labeled Run Now and wrench controls. Reuse TableRow and TableRowCell.
- [X] T019 [US1] Replace the card loop in `frontend/src/Jobs/Jobs.tsx` with the shared Table, toolbar, gear, legend and totals. Use T016, show columns in configured order and retain name direction in the route with a stable ID tie-break. Keep Add Job visible, distinguish loading, Retry and empty states, and preserve the Settings → Apps link.
- [X] T020 [US1] Separate pending starts by job ID from editor writes in `frontend/src/Jobs/Jobs.tsx`. Keep name and wrench behavior consistent. Handle conflicts, jobs and applications sync, reconnect and out-of-order responses without closing drafts. Preserve confirmed deletion for idle jobs through `frontend/src/Jobs/EditJobModal.tsx` with the retention warning.
- [X] T021 [US1] Style `frontend/src/Jobs/Jobs.css` against `example-indexers-table.html` for single-line rows, aligned cells, thin separators, hover, focus, compact actions and horizontal overflow. Refresh `frontend/src/Jobs/Jobs.css.d.ts`. Update `src/NzbDrone.Automation.Test/MainPagesTest.cs` to locate named rows and controls and verify SC-001 in place of section and inline-report selectors. Preserve the report scenarios for T036.

**Checkpoint** — At 1280 × 800, ten rows fit below the header at 34–42 px each. Twenty apps and 100 findings add zero height. A busy job leaves other rows usable. This is the first table preview.

## Phase 4 — User Story 2 · Add or edit a definition in a small dialog (P1)

**Goal** — Configure a job from four fields in one compact editor. Cover FR-006, FR-007, FR-008, FR-014 and FR-017.

**Independent check** — With two compatible apps, add a manual job, reopen it from the name and wrench, change its schedule and cancel a second edit. Repeat with 20 apps. Check field errors, no-app setup, a lock arriving mid-edit and draft restoration on reload. Saving or opening the editor triggers no scan.

- [X] T022 [P] [US2] Build the bounded Applications disclosure in `frontend/src/Jobs/JobApplicationPicker.tsx` using the existing CheckInput controls. Implement name and provider labels, a collapsed summary, individual selection, Select all at the time of the click, Clear and removal of unavailable IDs. Retain selection order and the Settings → Apps link.
- [X] T023 [P] [US2] Scope the four-field layout, picker scroll area, collapsed help and reachable footer to the editor in `frontend/src/Jobs/Jobs.css`. Refresh `frontend/src/Jobs/Jobs.css.d.ts`. Use [the editor dimensions](contracts/browser.md#add-job-and-edit-job) without changing other small modals.
- [X] T024 [US2] Integrate the picker into `frontend/src/Jobs/EditJobModal.tsx`. Keep the registered dropdown, manual default and prefilled name. Preserve customized input across type changes. Implement accessible help, field errors and Save gating against [definition validation](data-model.md#stored-records) and the existing validation responses from `src/NzbDrone.Core/Jobs/JobService.cs` and `src/NzbDrone.Core/Jobs/JobSchedule.cs`.
- [X] T025 [US2] Manage the draft and confirmation lifecycle in `frontend/src/Jobs/Jobs.tsx` and `frontend/src/Jobs/EditJobModal.tsx`. Restore only the four editable values including raw interval text and original identity from the current router entry. Revalidate after sync, reload or 409. Preserve input on failed Save or cancelled Delete, explain busy or removed jobs, clear finished drafts and return focus safely.
- [X] T026 [US2] Update the existing edit flow and its automation in `frontend/src/Jobs/EditJobModal.tsx` and `src/NzbDrone.Automation.Test/MainPagesTest.cs` for keyboard and touch selection, no modifiers, Save and Cancel, deletion warning, error focus, busy transitions, compact measurements and 375 px access. Keep future runs separate from settings writes.

**Checkpoint** — SC-002 passes in both modes at 1280 × 800. The closed editor stays within 440 × 420 px with unchanged dimensions as the app count grows. Footer controls remain reachable at 375 px.

## Phase 5 — User Story 3 · Inspect runs independently of job definitions (P1)

**Goal** — Browse retained run groups, inspect one app and keep navigation stable across updates. Cover FR-003, FR-009, FR-010, FR-011, FR-012, FR-013, FR-014, FR-015, FR-016 and FR-017.

**Independent check** — Use the [two-stub scenario](quickstart.md#exercise-a-split-run-and-two-pages) with the older partial pair and the successful pair followed by 17 singles. Verify 19 groups, 21 results, a continuation and stable evidence after rename and deletion. Use a controlled clock for the exact deadline.

### Read interfaces

- [X] T027 [P] [US3] Add the filtered metadata page and single-result reads to `src/NzbDrone.Core/Jobs/JobHistoryRepository.cs`. Apply T013 visibility to the historical ID filter, count, earliest expiry, clamped page and result lookup. Implement [group ordering](contracts/jobs-api.md#history-list) and existence flags without replacing recorded values. Exercise ties, undated groups, page splits, hidden evidence, deleted IDs and SC-007 in `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs`.
- [X] T028 [P] [US3] Define the page, row and selected-app response types in `src/Runarr.Api.V1/Jobs/JobHistoryResource.cs` using `src/Runarr.Http/PagingResource.cs` and the [HTTP examples](contracts/jobs-api.md#history-list). Distinguish result ID, run ID and job ID. Expose server time, deadlines and separate app and run timing. Restrict evidence to the detail shape. Mirror the response types in `frontend/src/Jobs/JobHistoryTypes.ts` for the independent row and modal consumers.
- [X] T029 [P] [US3] Define the History columns and options reducer in `frontend/src/Store/Actions/jobHistoryActions.js`. Register them in `frontend/src/Store/Actions/index.js` and `frontend/src/App/State/AppState.ts`. Persist only `jobHistory.columns`, enforce mandatory columns and leave the old `history` cleanup in `frontend/src/Store/Migrators/migrate.js` intact.
- [X] T030 [US3] Implement authenticated GET collection and result routes under `/api/v1/jobs/history` in `src/Runarr.Api.V1/Jobs/JobHistoryController.cs`. Validate query options, apply the fixed 20-row page, map empty and expired results, and prevent response caching. Cover 400, 401, 404, filtering, one-app evidence, safe text and no writes in `src/NzbDrone.Integration.Test/ApiTests/JobHistoryFixture.cs`.

### Table, Details and navigation

- [X] T031 [P] [US3] Implement `frontend/src/Jobs/JobHistoryRow.tsx` and `frontend/src/Jobs/JobHistory.css` with the [History example](../../example-history-table.html) and [browser contract](contracts/browser.md#history). Render each result once, repeat group context, mark continuations, distinguish missing and unknown labels, use the run time for Date and app timing for Elapsed Time. Include the labeled information action and generate `frontend/src/Jobs/JobHistory.css.d.ts`.
- [X] T032 [P] [US3] Refactor `frontend/src/Jobs/JobResult.tsx` into a single-app report for `frontend/src/Jobs/JobHistoryDetailsModal.tsx`. Show recorded context and explicit states with available timing, counts, titles, references, leaf filenames, findings and safe reasons as text. Distinguish incomplete coverage from zero findings and remove the old inline aggregate renderer.
- [X] T033 [US3] Compose the Table and TablePager in `frontend/src/Jobs/JobHistory.tsx` using T029–T032. Keep the job filter, Date direction, page and selected result ID in the route query. Expose the active filter and Clear. Honor the returned page, total and direction limits. Distinguish initial loading, Retry and an empty filtered view.
- [X] T034 [US3] Handle [refresh and expiry](contracts/browser.md#refresh-and-expiry) in `frontend/src/Jobs/JobHistory.tsx` using `frontend/src/Utilities/pagePopulator.js` and the existing SignalR callbacks. Use createAjaxRequest for the page and selected result endpoints. Guard the two responses separately, pin the dialog to the chosen ID and restore focus on close. Recheck deadlines on tab resume, clear expired evidence immediately even on network failure, refetch the nearest page and cancel timers on unmount.
- [X] T035 [US3] Register the exact History route in `frontend/src/App/AppRoutes.tsx` and sidebar link in `frontend/src/Components/Page/Sidebar/PageSidebar.js`. Place History between Run Now and Edit in `frontend/src/Jobs/JobRow.tsx`. Use the URL-base-aware Link with the definition ID, even while busy. Keep the home, Apps and Tasks routes and preserve retired paths.
- [X] T036 [US3] Adapt `src/NzbDrone.Automation.Test/PageModel/PageBase.cs` and `src/NzbDrone.Automation.Test/MainPagesTest.cs` to inspect the previous scan outcomes through History Details. Verify two-action access, independent column changes, keyboard return, a new run while Details is open, refresh, reconnect and a split group at both viewport widths. Verify old names and reports after deletion and empty history on recreation.

**Checkpoint** — SC-003, SC-004 and SC-005 pass. Repeat SC-006 through the new read paths. For SC-007, both details return 404 at the boundary, the total drops by two, the open report clears and a newer run remains available.

## Phase 6 — Polish and cross-cutting checks

- [X] T037 Regenerate `src/Runarr.Api.V1/openapi.json` from the isolated Debug host. Compare the Jobs options, History paths, schemas and errors with `specs/003-separate-job-history/contracts/jobs-api.md`. Check for unrelated drift, retired routes or cleanup commands. Stop the temporary host.
- [X] T038 Run the build and fixture commands in `specs/003-separate-job-history/quickstart.md` against the completed `src/Runarr.sln` and `package.json`. Require nonzero relevant results and repeat the database suite on PostgreSQL. Check that the shared controls still work in `frontend/src/System/Events/LogsTable.js` and that `src/NzbDrone.Integration.Test/ApiTests/CommandFixture.cs` still rejects retired commands.
- [X] T039 Run the isolated two-Radarr smoke scenario in `specs/003-separate-job-history/quickstart.md` after the suites finish. Compare desktop and narrow layouts with `example-indexers-table.html` and `example-history-table.html`. Repeat under a configured URL base. Record SC-001 through SC-007 outcomes and any skipped environment checks in the implementation report. Stop the disposable services.

**Checkpoint** — Deploy the matching host and UI together after validating the upgrade on a disposable copy. Follow the [rollout guidance](plan.md#phase-1--design-and-validation) for backups and rollback.

## Dependencies and execution order

```text
Setup T001–T002
  → Shared foundations T003–T015
    → US1 Jobs T016–T021
      ├→ US2 Editor T022–T026 ─────────┐
      └→ US3 History T027–T035 ────────┴→ T036 → Polish T037–T039
```

- **Foundation** — T003–T007 can start together. Complete T008–T013 in order. T014 and T015 can then run together. The migration and runner must agree before any story uses the new schema.
- **US1** — T016–T018 can run together. Integrate through T019–T021. The existing editor stays usable. The shortcut ships with T035 so it always has a destination.
- **US2 and US3** — After US1, the editor and History implementation can proceed independently. Serialize T026 and T036 because both update the same browser fixture. The History checks can use definitions seeded through the API independently of US2.
- **Polish** — Finish both stories and merge the shared fixture before T037. Run T038 before starting the manual host for T039.

### Parallel examples

| Story | Start together | Join |
| --- | --- | --- |
| US1 | T016 lightweight API, T017 column store, T018 row component | T019 composes the table |
| US2 | T022 picker logic and T023 editor styles | T024 integrates both |
| US3 | T027 repository queries, T028 resource types and T029 column store | T030 binds the read API, then T031 and T032 can proceed together before T033 |

## Implementation strategy

1. **MVP preview** — Complete setup, foundations and US1. Demonstrate the compact Jobs table, per-row locking and unchanged v1 access. At this point reports are accessible through the API only.
2. **Incremental delivery** — Review the compact editor and History against their independent checks. Keep the old API compatible and preserve evidence throughout the upgrade.
3. **Release** — All three stories are P1. Ship them together after the cross-cutting checks so removing inline reports leaves a working route to every retained result.

## Implementation validation · 2026-12-25

The Debug solution build, production UI build and lint passed. The focused job and connection run passed 64 tests. The database suite passed 97 on SQLite and 97 on a disposable PostgreSQL cluster. The API, integration and browser suites passed 3, 38 and 3 respectively. These runs overlap. The two History endpoints and the Jobs list option were verified against the generated Debug OpenAPI document.

| Criterion | Observed result |
| --- | --- |
| SC-001 | Ten visible Jobs rows measured 38 px each at 1280 × 800. Selecting 20 apps and loading a job with 100 findings left row height unchanged. |
| SC-002 | Both editor modes measured 440 × 368 px with two and 20 available applications. |
| SC-003 | The job shortcut and information button opened Details. Closing preserved the page and filter. Editing and inspection also worked at 375 px. An invalid interval survived a reload. |
| SC-004 | Seventeen singles and two pairs produced 19 groups and 21 rows across two pages. The split group kept its ordinal order. The guarded claim and integration fixtures covered rejected starts. |
| SC-005 | A failed queue followed by recovery produced Partial then Succeeded. The original failure stayed open through a new run and reload. The original IDs and names survived job and app removal. Reusing the job name gave empty history. |
| SC-006 | Migration 048 preserved three jobs and imported three rows from a recent single, recent pair and expired attempt. Both engines passed the migration checks, including identity continuity, unknown timestamps, invalid input and path stripping. |
| SC-007 | Controlled UTC reads hid both rows and returned no detail at the deadline, before cleanup. With a shortened test deadline in an isolated profile, Chrome closed the open report, both HTTP detail reads returned 404 and the newer row remained visible. |

Browser checks used local Radarr stubs at the root and under `/runarr`. They also exercised column preferences and System → Events. The test harness selected an available port because 9797 was occupied. Chrome 158 used a matching temporary driver. Manual-only fixtures were excluded per the guide. No live profile was migrated or restarted.
