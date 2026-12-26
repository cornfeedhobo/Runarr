# Research for Jobs and run history

The [spec](spec.md) changes three parts of the [MVP](../002-job-runner-mvp/spec.md). A definition can outlive many reports, a report can outlive its definition, and each target needs its own status during execution. These decisions resolve the storage, compatibility and interaction questions for design.

## 1. Where should a run live?

**Decision** — Store one parent per acceptance and one child per selected app in the main database. Give each its own identity. Keep the original job and app IDs and names as historical values. Keep only the current schedule, configuration, revision and small state field on Jobs.

**Rationale** — `src/NzbDrone.Core/Jobs/Job.cs` owns a single `LatestAttempt`. `JobRepository.TryDelete` currently erases the only copy and `JobRunner.Start` replaces it. Both SQLite and PostgreSQL already support the Dapper transactions, identities, UTC fields and embedded reports needed here. Sharing the main connection lets the existing revision check protect acceptance too.

**Alternatives considered** — An array of attempts on Jobs would couple deletion to retention. One JSON document per run would require loading every sibling's findings to page or update an app. A separate database would complicate atomic acceptance.

## 2. When is a row real?

**Decision** — Commit the existing guarded claim, group and ordered Waiting rows together before dispatch. Persist each app transition around the read-only handler call. Commit the last result, outcome, expiry and job release together. Recover only unfinished work at startup.

**Rationale** — `src/NzbDrone.Core/Jobs/JobRunner.cs` already funnels manual and interval starts through one method. It currently writes results only at the end and overwrites names during execution. Checkpoints preserve completed evidence through a restart. The existing revision and expected due time protect races. The [Arr contract](../002-job-runner-mvp/contracts/arr.md) still governs scan safety and coverage.

**Alternatives considered** — Creating rows after execution loses active and interrupted runs. Holding a database transaction during Arr requests would block unrelated work. Replaying after restart could duplicate a scan.

## 3. What survives upgrade and deletion?

**Decision** — Use main migration 048, after `046_add_jobs.cs` and `047_job_targets.cs`. Import only the recorded single target or ordered results. Preserve nulls. Give an undated legacy report a retention deadline once during upgrade. Enforce 720 hours on every read and use an existing housekeeping task pattern for physical deletion.

**Rationale** — Migration 047 changes the definition and leaves the attempt intact. `LatestAttempt.cs` records neither the original job name nor acceptance time. Its root counts may summarize several apps. `047_job_targetsFixture.cs` also covers an undated report without counts. The housekeeper in `src/NzbDrone.Core/Housekeeping/Housekeepers/TrimLogDatabase.cs` illustrates periodic cleanup, whose cadence alone cannot enforce an exact deadline.

**Alternatives considered** — Joining current settings would mislabel earlier scans. Inferring zero counts suggests complete coverage. Counting 30 local calendar days changes the window across clock changes. Purging on job deletion loses evidence.

## 4. Which interfaces need to change?

**Decision** — Use `/jobs/history` and authenticated `/api/v1/jobs/history` with a separate read by result ID. Make the Jobs screen request `GET /jobs?includeLatestAttempt=false`. Preserve the existing v1 default by deriving its latest attempt from the same retained rows, with no second stored copy.

**Rationale** — [Surface removals](../001-remove-prowlarr-pages/contracts/surface.md) reserve the retired History paths and cleanup commands. Literal segments coexist with the numeric routes in `src/Runarr.Api.V1/Jobs/JobController.cs`. `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs` consumes both shapes of `latestAttempt`. The REST helpers also read the resource back on create and acceptance. This choice keeps existing clients working while the Jobs table avoids fetching reports.

**Alternatives considered** — Removing the v1 field breaks polling clients. Rendering the legacy list and hiding the findings still transfers every job's latest evidence. A new API version adds another set of write routes.

## 5. How do grouping and expiry interact with paging?

**Decision** — Count app rows and page them by 20 in the database. Sort by known date first, group time and run ID in the chosen direction, then fixed selection order. Use one consistent read for total, earliest matching expiry and page. Pin Details to the app result ID.

**Rationale** — `src/Runarr.Http/PagingResource.cs` defaults to ten. Its response fields fit `TablePager` when the history endpoint supplies twenty explicitly. A matching deadline outside the visible page can still change the total. Independent row IDs keep an open report stable as other pages change.

**Alternatives considered** — Paging by group breaks the 20 + 1 example. Sorting individual app timestamps interleaves two jobs. Polling the current page alone leaves stale totals and off-page details.

## 6. Which presentation controls fit the supplied examples?

**Decision** — Use `frontend/src/Components/Table` for both views, with its options gear, scroll container and pager. Use the existing small modal with editor-specific sizing and a collapsible checkbox list. Persist independent column settings. Keep navigation state in the route and a draft in the current browser history entry.

**Rationale** — The [Indexers sample](../../example-indexers-table.html) supplies the dense header, 38 px lines, legend and actions. The [History sample](../../example-history-table.html) supplies the date direction, information control and pager. Neither supplies an editor. The shared small modal defaults to 480 px. `Jobs/EditJobModal.tsx` already preserves selection order and provides bulk choices. `Store/Migrators/migrate.js` removes the obsolete `history` key. `Utilities/pagePopulator.js` and `Components/SignalRConnector.js` already handle updates and reconnects.

**Alternatives considered** — Porting the virtual indexer table adds complexity to a small list. Native multi-select requires modifier keys. A global pending flag disables unrelated jobs. Persisting report contents in the browser could expose expired evidence.
