# Job runner data model

## Stored job

Migration 046 creates Jobs. Migration 047 converts each existing ApplicationId to a one-element JSON list and assigns hashedFilenames while preserving the schedule, revision and report. Create an empty `Jobs` table with `TableForModel`, register the `Job` model in `Datastore/TableMapping.cs` and use a `BasicRepository` specialization. Exercise fresh creation and upgrade from 045 on SQLite and PostgreSQL. Leave Applications, Commands and ScheduledTasks intact.

| Field | Storage | Meaning and validation |
| --- | --- | --- |
| Id | Identity integer | Stable job ID |
| Name | Required text | Trim before saving, reject blank names |
| JobType | Required text | Registered handler ID, currently `hashedFilenames` |
| ApplicationIds | Required JSON list | One or more distinct IDs of saved compatible definitions |
| IntervalMinutes | Nullable integer | Null for manual only, otherwise positive whole minutes |
| NextDueUtc | Nullable UTC timestamp | Null without an interval. Use the existing AsDateTimeOffset convention |
| State | Required integer enum | NeverRun, Waiting, Running, Succeeded, Partial, Failed or Interrupted |
| LatestAttempt | Nullable text | Typed IEmbeddedDocument serialized by the existing converter. Null only for NeverRun |
| Revision | Required 64-bit integer | Starts at zero and increments on each successful write. Internal concurrency check |

The selected type determines the supported providers. **Queue - remove downloads with hash filenames** supports Sonarr and Radarr. Many jobs can reference the same application. Resolve by ID, never by name or URL. Validate the saved implementation and settings type on write and before execution. Do not cascade application deletion. If the referenced ID disappears, retain the job and its report, show the missing ID and continue on remaining targets. Refuse starts if all are missing. Reassignment restores availability. Keep the last attempt's original target visible after edits.

## Latest attempt

- A multi-app attempt stores the job type and ordered `Results` list. Each `ApplicationResult` holds the app ID, available name, and either counts with findings and unchecked downloads or a safe failure reason. Totals sum app counts. Download references are scoped to each app.
- For a single app, `LatestAttempt` stores the target snapshot (`ApplicationId`, `ApplicationName`), `Trigger` (`manual` or `scheduled`), optional UTC times (`StartedAt`, `FinishedAt`) and a safe `Reason` code when applicable. State lives on the job row.
- A succeeded or partial app result has `Counts`, `Findings` and `Unchecked` downloads. A failed or interrupted attempt has no current counts or findings. A new claim replaces the prior attempt entirely.
- `Finding` contains a safe `Title`, app download `Reference`, candidate leaf `Filenames` and `Reason` of `allHashNames`. An `UncheckedDownload` carries a `Reference`, safe `Title` and `Reason`. Use the queue row ID as a diagnostic reference when the download ID is missing.
- Use approved fields only. Do not store the application definition, raw requests or responses, exception text, credentials, paths or rejection messages. Render reason codes with localized messages.
- In `Counts`, `Eligible` equals `Checked` plus `Unchecked`. `Flagged` equals the number of findings and cannot exceed `Checked`. Partial means unchecked > 0. A successful empty scan has four zero counts.

## Transient download

Group the complete queue by `Download.DownloadId` within one selected app. Keep `Download.RowIds` for coverage checks. Group membership, source paths and preview details last only for the scan. A download yields at most one finding or one unchecked record. See the [Arr contract](contracts/arr.md) for the eligibility and filename rules.

## Run transitions

Use parameterized conditional updates and check the affected row count. Each writer matches the ID and revision it observed. Scheduled claims also match the observed due time. A losing start never launches work. Re-read on conflict to report missing or busy state. Never hold a database transaction during HTTP calls.

| Current state | Operation | Committed result |
| --- | --- | --- |
| New | Save validated settings | NeverRun, no attempt, optional first due time |
| NeverRun or terminal | Manual start or eligible tick | Waiting, new attempt and trigger, previous report cleared |
| Waiting | Worker starts | Running with actual start time and current target snapshot |
| Running | All app queues complete, all groups inspected | Succeeded, even with findings |
| Running | At least one complete queue and an unchecked group or failed app | Partial with findings and per-group reasons |
| Waiting or Running | All selected apps fail or worker dispatch fails | Failed with safe reason, no old report |
| Waiting or Running | Restart recovery | Interrupted, no replay. Leave unknown finish time absent |
| Waiting or Running | Competing start, edit or deletion | No new attempt or configuration change |
| NeverRun or terminal | Edit or delete | Update only validated settings or remove the whole row |

The worker uses the revision obtained at claim and then at transition to Running. A stale worker cannot overwrite a recovered or newer attempt. On a failed dispatch, finish the claimed attempt as failed. On shutdown, stop accepting work and check cancellation between requests. Fence late completions with the same revision check.

## Schedule arithmetic

- Persist UTC times. Convert to local display only in the UI. Enabling or changing an interval sets the first due time to save time plus the interval. Reject values whose next due time cannot be represented. Disabling clears both fields. Unrelated edits preserve the cadence.
- For a due instant D, interval I and current time T at or after D, advance to `D + (floor((T - D) / I) + 1) × I`. Use checked arithmetic. Leave future times alone. Advance the stored due time in the same write as a claim that consumes a due slot.
- A manual start before D leaves D in place. If a run spans D, skip that slot. Compute the next future slot for display while busy and persist it at completion, even if the timer never observed the overlap. Ignore busy rows during due checks.
- At startup mark unfinished work interrupted and advance past all elapsed slots before enabling the timer. Skip elapsed slots when all targets are missing and when restoring availability. Do not issue a catch-up run.
- Example with a ten-minute cadence due at 10:10 UTC. A manual scan from 10:09 to 10:11 leaves 10:20 as the next start. A restart at 10:42 leaves 10:50. Neither operation resets the cadence.
