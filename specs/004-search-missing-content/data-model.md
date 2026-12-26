# Search for Missing content — data model

## Persisted definition

Extend [Job](../../src/NzbDrone.Core/Jobs/Job.cs) and the existing Jobs table with additive migration 049. Keep names, selected application IDs, cadence, state, revision and due time unchanged.

| Field | Storage and meaning | Rule |
| --- | --- | --- |
| `Job.JobType` | Existing string. New value `searchMissing` | Register for Radarr and Sonarr. Preserve `hashedFilenames` and its legacy input. |
| `Job.SearchScope` | Nullable string | One of `onePerProvider`, `combined`, `randomProvider`. Default `onePerProvider` for search. |
| `Job.ConcurrentSearches` | Nullable boolean | Default false for search. True selects all eligible instances of each winner. |
| `Job.Name` | Existing name | Trim and require a nonblank value. |
| `Job.ApplicationIds` | Existing ordered selection | Require one or more distinct compatible saved applications at save time. |
| `Job.IntervalMinutes` | Existing cadence | Use null for manual runs or a positive whole number of minutes. |

Both new columns are null for existing jobs. Normalize search settings in JobService before save. Clear them on conversion to the scan. Handle inserts through the existing model mapping and include both columns in [JobRepository.Write](../../src/NzbDrone.Core/Jobs/JobRepository.cs) for guarded edits, claims and checkpoints. Reject bad values before mutation. Never send an invalid persisted definition to Arr. Test migration 048 → 049, insert, edit, type changes and a full claim/checkpoint cycle on SQLite and PostgreSQL.

## Run-local selection

The following names describe the in-memory inputs to selection. Only the two existing JobRunApp fields come from the claim. Movie and season references stay local to each membership until the run ends.

| Field | Source | Rule |
| --- | --- | --- |
| `JobRunApp.ApplicationId` | Saved application ID at claim | Resolve the provider and connection after claim. A missing ID or unavailable target fails that app. Credentials stay in memory. |
| `JobRunApp.Ordinal` | Zero-based position at claim | Keep the original position for reporting even when responses arrive out of order. |
| `Movie.TmdbId` | Radarr Missing record `tmdbId` | Positive integer. Group movies across instances by this key. |
| `Movie.LocalId` | Radarr Missing record `id` | Positive integer. Match queue `movieId` and send to this instance only. |
| `Season.TvdbId` | Sonarr parent series `tvdbId` | Positive integer. Group seasons across instances by this ID and season number. |
| `Season.SeasonNumber` | Sonarr `seasons[].seasonNumber` | Nonnegative integer. Season zero is valid. |
| `Season.LocalSeriesId` | Sonarr parent series `id` | Positive integer. Pair with the season number for queue matching and submission on this instance only. |

Keep movie and season keys distinct. A membership pairs one candidate with one application, its local reference and a [safe display title](contracts/arr.md#display-titles). Duplicate rows add no weight. Build a queue set per app across every page and status using [local queue identities](contracts/arr.md#queue-identities). A recipient is a winning membership that survived filtering. Send at most one command per app. Never persist other candidates or queue contents.

1. Read each instance using the [Arr contract](contracts/arr.md). Build its local candidates and queue. Keep a reason for malformed records and discard an incomplete instance read. Never confuse a missing field with zero or false.
2. Drop each queued membership locally. Keep each candidate with at least one remaining instance. Retain enough local information until selection finishes to explain skips. An identical local ID on another instance has no bearing on this decision.
3. Apply the scope to the distinct surviving keys. For `onePerProvider`, draw once per nonempty pool. For `combined`, draw an integer over the sum of pool sizes and index across the two ranges. For `randomProvider`, first choose uniformly among nonempty providers, then uniformly among that provider's keys. Empty pools require no draw. With only one provider, all modes agree.
4. For each winner independently, take all surviving memberships if concurrency is enabled, otherwise one uniform membership. Never retry a failed send with another choice. Release all temporary data after the run.

With M movies and S seasons, the probability for a particular season in a nonempty Sonarr pool is 1/S, 1/(M+S) or 1/(P×S) respectively, where P counts nonempty providers. With concurrency off, divide again by the winner's eligible instance count for a particular recipient. No selection relies on previous draws.

## Run lifecycle

Keep [JobRun](../../src/NzbDrone.Core/Jobs/JobRun.cs) and [JobRunApp](../../src/NzbDrone.Core/Jobs/JobRunApp.cs) unchanged. The runner owns all database writes. Keep `IJobHandler.Type` for discovery. Move the existing single-app execution signature to a derived interface for the scan. A second derived interface accepts the job settings, resolved targets, a runner-supplied check for changed destinations and the cancellation token. Return an async stream of (ordinal, state, evidence) results, exactly once per supplied target. A missing target gets a failed outcome from the runner. Do not inject JobService into its own handlers.

| Transition | Required behavior |
| --- | --- |
| Idle → waiting | Use the current guarded claim for both triggers. Snapshot selected names and order. Retain busy conflicts, skipped scheduled slots and all-apps-missing rules. |
| Waiting → running | Persist each app start serially before its work. Resolve current settings and use the same instance for reads and submission. Immediately before dispatch, recheck the selected app ID, provider and base URL using the runner's target resolver. If the saved target disappeared or its destination changed, exclude it and report failure. Never send local IDs to a different server. |
| Collection → selection | Finish collecting all usable instances before drawing. Each instance contributes only its own validated data. No database transaction spans network I/O. |
| Selection → results | Start requests for all recipients of a winner before awaiting any of their responses. Collect completions by ordinal. Process winners separately when there are two. Yield skips, failures and completed submissions to the runner. Workers never update job state or revision. |
| Running → finished | Serialize checkpoints in completion order. Keep the original ordinal for display. Finalize the parent with the last outstanding result, regardless of ordinal. Use existing UTC timing, sync broadcasts and 30-day expiry. |
| Coordinator failure while the runner owns the claim | Use the [guarded failure checkpoint](#coordinator-failure) to finish only outstanding rows and compute the parent separately. |
| Stop or lost ownership | Stop launching work, observe started requests and never replay. On restart the existing recovery preserves committed results and marks unfinished rows interrupted. An outbound request may already have reached Arr. |

## Evidence and status

Add optional `AppEvidence.Search` to the existing embedded evidence. No extra table or per-item ledger. Project it in JobHistoryDetail and in both branches of JobHistoryRepository.Latest, including the single-app shape. Keep legacy scan counts, findings and unchecked downloads absent on search rows. See [report fields](contracts/jobs.md#history-and-compatibility).

Use `JobRunApp.State` for each row below. Derive `JobRun.State` from the entire set of terminal rows. All succeeded means succeeded, all failed means failed, and every other completed combination means partial. Interrupted recovery retains its own state.

| Per-app evidence | JobState |
| --- | --- |
| Confirmed submission, clean empty check, queue skip or eligible but unselected | Succeeded |
| Delivery uncertain or incomplete coverage during a usable read, including conflicting queue identities | Partial |
| Missing connection, unreadable library or queue, explicit command rejection or fatal execution error | Failed |
| Work not committed on shutdown | Interrupted on recovery |

Preserve a coverage warning alongside a submission or skip. A hard failure takes precedence over a warning for that instance. Convert individual read or submission exceptions into isolated outcomes. Never derive search states from filename counts. Do not store credentials, full paths, raw transport errors or remote response bodies.

## Coordinator failure

Extend [JobRepository.Checkpoint](../../src/NzbDrone.Core/Jobs/JobRepository.cs) so its unfinished-row update has a separate state and evidence from the parent. While the claim is still owned, use the existing revision guard and one transaction to do both writes.

1. Preserve committed terminal rows and evidence. Mark only waiting or running rows `Failed` with search outcome `failed` and reason `runnerFailure`.
2. Compute the parent from committed results plus those failures and finish the job and run with that aggregate. One committed success and two unfinished apps produce `Succeeded / Failed / Failed` and a `Partial` parent. If all rows fail, the parent is `Failed`.
3. On a lost revision, roll back the whole checkpoint. Shutdown and lost ownership stop work without writing coordinator failures. Restart recovery continues to mark unfinished rows interrupted. Never replay a command.
