# Job definitions, runs and app results

Use Runarr's main database and UTC throughout. A Job can have zero or many JobRuns. Each accepted JobRun owns one or more JobRunApps. Only that ownership link controls deletion. The [API](contracts/jobs-api.md) exposes each child as a History row and its own Details resource.

## Stored records

| Record | Fields | Rules |
| --- | --- | --- |
| `Jobs` | Existing integer `Id`, `Name`, `JobType`, ordered `ApplicationIds`, nullable `IntervalMinutes` and `NextDueUtc`, `State`, long `Revision` | Remove the stored `LatestAttempt` after import. Waiting and Running lock this job. Keep the current state enum for v1 and existing scheduling checks. The UI derives idle availability from current targets. |
| `JobRuns` | Integer identity `Id`, `JobId`, `JobName?`, `JobType`, `Trigger`, `AcceptedAt?`, `StartedAt?`, `FinishedAt?`, `State`, `ExpiresAt?` | Snapshot the trimmed name, type ID, manual or scheduled trigger and acceptance instant once. Null name or acceptance is for legacy records. Only active runs have null expiry. |
| `JobRunApps` | Integer identity `Id`, `RunId`, zero-based `Ordinal`, `ApplicationId?`, `ApplicationName?`, `State`, `StartedAt?`, `FinishedAt?`, `Evidence?` | Unique `(RunId, Ordinal)` and `(RunId, ApplicationId)` for known IDs. Every new row has a selected ID, even if missing. Preserve unavailable names as null. Only legacy rows may lack a recorded ID. |
| App evidence | Optional `reason`, `counts`, `findings` and `unchecked` in one typed embedded document per child | Keep the existing Counts, Finding and UncheckedDownload fields. No aggregate or connection settings in the document. Null counts mean unavailable. Empty arrays with zero counts can represent a complete scan. |

Use `TableForModel` identities and the main database UTC mappings. Reference the parent by `RunId`. Index runs by `(JobId, Id)` for filtered history and latest reads, and by `ExpiresAt` for cleanup. Use the child ordinal index for joins. Historical job and app IDs have no cascading links to live definitions. A left join by ID can flag a removed reference. It cannot supply a missing snapshot name. Preserve identity sequences, including previously deleted IDs, through SQLite table rebuilds. A replacement definition gets a fresh ID.

**Definition validation** — Use `JobService.Save` and `JobSchedule.Set`. Require a trimmed nonblank name, registered type, distinct nonempty compatible saved IDs in submitted order and either null or a positive whole-minute interval that yields a valid future UTC instant. Manual jobs have no due time. Retain the existing interval anchor on unrelated edits. Loss of a connection after saving leaves the selected ID in place. An unavailable target and a reachable app that returned zero findings are different states.

**Evidence validation** — Reuse the [scan rules](../002-job-runner-mvp/contracts/arr.md) at write and import. Persist safe reason codes, titles, references and leaf filenames only. Use plain text for display. For new completed queue reads, eligible = checked + unchecked and flagged ≤ checked. Keep findings scoped to one app. A duplicate download reference on another app is independent. No credentials, full paths, raw responses or exception text belong in history, events or logs.

## Lifecycle and transaction boundaries

1. **Claim.** Resolve the ordered snapshot in `JobRunner.Start`. If no compatible target exists, reject manual starts and advance the scheduled slot without a run. Preserve the ready check and skip missed slots. In one main database transaction update the idle job to Waiting using its revision and, for a due start, expected due time. Advance cadence as today. Insert one Waiting parent and all Waiting children. A lost claim or insert error rolls back all writes. Dispatch after commit. A dispatch failure finishes every pending row as Failed with `runnerFailure` and releases the job.
2. **Execute.** Transition the job and parent to Running and record the start. Visit children sequentially. Commit each Running transition before resolving the current connection by captured ID. An unavailable target fails with `missingTarget`. A failed request affects only its target. A rename cannot overwrite the snapshot. Never hold a transaction across network calls.
3. **Checkpoint.** Save each app's terminal state, finish time and available report together. A queue failure without counts is Failed. Counts with unchecked downloads give Partial. Otherwise a completed read is Succeeded, including zero findings. Continue to the next child.
4. **Finish.** Commit the final child together with the parent outcome, finish and expiry, and the guarded job state, revision and next due time. No child with counts gives Failed. Any mixture of readable and failed targets, or any unchecked download, gives Partial. Otherwise the group is Succeeded. Derive v1 totals from counted children only.
5. **Recover.** On startup before polling, atomically interrupt each active group and its unfinished children, preserve terminal children, release the job and advance overdue schedules without replay. Record recognition time as the end for expiry. Leave unavailable app execution times null. Recovery must be idempotent. A clean cancellation that leaves pending work follows this same path.

Use the existing `JobRepository` connection and transaction for related writes. Require the claimed job revision, matching run ID and expected nonterminal states before updates. Abort stale work on a failed guard. Advance the worker's revision only after commit. Never overwrite a terminal result. Publish the existing `JobsUpdatedEvent` after committed changes. A run can finish between acceptance and the client's next read.

## Retention and reads

- Compute `ExpiresAt` once as end + 720 hours. The end is completion or recognition of interruption. Use one UTC instant per read. Include a group only when `ExpiresAt IS NULL OR ExpiresAt > now`. Apply this to counts, paging, lookup by result ID and legacy latest reads.
- Preserve the stored deadline across edits, job or app removal, restarts and repeated reads. Delete an idle definition and its schedule only. A new job with the same name cannot inherit rows.
- Use a consistent database snapshot for the count, earliest matching expiry and requested page. Select metadata only. Apply the [ordering contract](contracts/jobs-api.md#history-list) before limiting rows. Fetch evidence for the requested result separately.
- At normal housekeeping, delete expired children then parents for the same set of eligible run IDs in one transaction. Retry safely on the next pass. A delayed cleanup never extends visibility. No new scheduler, command or user-facing purge control.

## Migration 048

Use `NzbDroneMigrationBase` after 047. Capture one upgrade UTC instant, buffer reads before writing on the supplied connection and transaction, and use migration-local JSON types for the old camelCase shapes. Normalize recorded timestamps to UTC. Preserve definition IDs, settings, target order, revision and schedule. Transition previously busy definitions to Interrupted and retain normal startup handling of overdue slots.

| Existing data | Mapping |
| --- | --- |
| No attempt | No group or rows. |
| Singular report at the root | One child using the recorded target and evidence. Preserve the recorded outcome, even with absent counts. Use known single-target execution times when available. |
| Ordered `results` | One child per recorded element, in order. Skip the aggregate as a target. Keep the recorded overall state. Map child counts, unchecked coverage and safe failures independently. Leave unrecorded per-app times unknown. |
| Waiting or Running | Interrupt the group at upgrade. Preserve any completed child evidence, mark unfinished children Interrupted. Do the same for unfinished children of an already Interrupted group, preserving its original deadline basis. |
| Missing original values | Keep the job ID and unknown job name. Use recorded app identity only. Use the known original `hashedFilenames` type for pre-type records. Leave acceptance unknown and display recorded start if present. Never substitute the current name, selection or upgrade date. |
| Terminal report | Deadline basis is recorded finish, else start, else the one upgrade instant for retention only. Skip groups already due to expire or expired at upgrade. |

For multi-app failures without counts use the recorded failure code if present. A run-level dispatch failure with no child data leaves each target Failed without invented findings. Use migration versioning for exactly-once import. Verify the expected parent and child counts before dropping `Jobs.LatestAttempt`. Abort the migration on malformed nonempty data that cannot be mapped safely, with a job ID and safe error only. Restore from the pre-upgrade backup for rollback. The old schema cannot represent multiple retained runs.
