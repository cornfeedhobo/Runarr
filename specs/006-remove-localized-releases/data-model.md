# Data model for localized release cleanup

## Saved job

Use the existing [Job and CleanupOptions](../../src/NzbDrone.Core/Jobs/Job.cs) and migration 050's JSON column. The wire fields and defaults are in the [Jobs contract](contracts/jobs.md). No language selections belong on the Sonarr connection.

| Field | Rule |
| --- | --- |
| `jobType` | `removeLocalizedReleases` selects the new per-application handler. |
| `applicationIds`, `intervalMinutes` | Existing unique compatible Sonarr targets and optional positive interval. |
| `cleanupOptions.titleLanguages` | New optional integer array. Required for this type, nonempty, unique, supported IDs only. Store ascending. Omit on older jobs and their snapshots. |
| `confirmEnabled` | Defaults to false. Save the value independently of scheduling. |
| `removalMethod`, `blocklistMethod` | Existing enums. Editor defaults for this job are `removeFromClient` and `blocklistAndSearch`. Keep the wrong-series defaults unchanged. |

Validate before save and before evaluating a persisted definition. An invalid localized job cannot fall back to another type or an empty filter. Switching away clears language selections and switching between cleanup types resets confirmation. Compare the action fields and sorted language values structurally in `JobRunner.Current`. C# record equality on newly deserialized arrays uses reference identity. Continue comparing saved target membership, URL, authentication and NZBdav binding.

## Per-application evidence in memory

| Entity | Identity and invariants |
| --- | --- |
| Series catalog | One validated series per local ID with TVDB ID, title, original title and language, alternate names, translations, profile ID and protected path. Index names once per snapshot using the [title rules](contracts/remotes.md#title-decision). Keep roots and aliases local to this instance. |
| Preference | Assigned profile ID and scored formats joined by ID. Retain relevant structured language conditions, including sign, exceptions and regional family. Compare the normalized decision inputs again before dispatch. |
| Transfer | All rows for the same client and download ID, including nonblocked rows. Preserve the current cross-client collision check. Derive a sorted set of unique affected Sonarr episode IDs from the rows. Validate preview files, queue membership and grab history separately. |
| Decision | Title classification, matched language, collision owners, protecting preference, safety outcome and selected actions. Title matching precedes removal checks. A protected or unsafe match still contributes to the match count. |

No raw paths, download URLs, secrets, history dictionaries or remote bodies enter recorded evidence. Use the existing safe text checks for titles, profile names, client labels and references. If evidence required for a write cannot be validated, skip the action.

## Dispatch claims

Use the next available migration (currently 051) to add `PendingCleanup` to both supported main databases. This is the only new table. A claim protects a send between [application checkpoints](../../src/NzbDrone.Core/Jobs/JobRepository.cs). Do not cascade from a job, connection or expiring run.

| Field | Purpose |
| --- | --- |
| `TransferKey` | Unique primary key derived from the normalized downloader identity and validated opaque download ID. Never include a queue row, job ID, selected action or credential. |
| `DownloadId`, `SonarrKey` | Validated transfer ID for reconciliation and a stable digest of the original Sonarr base. Never use an edited destination to prove absence. |
| `ApplicationId`, `RunId`, `CreatedAt` | Original owner and UTC claim time for reconciliation. No dependency on retained history. |
| `RemovalMethod`, `VerifierBound` | Determine which observations can close a claim. A category change or ignore operation intentionally retains the client copy. |

Use the existing attempted identity, with a canonical NZBdav base when bound or a normalized client name otherwise, and case-insensitive download ID. Persist a stable digest of the length-delimited pair to avoid storing URL paths. Keep a second unique constraint on `(ApplicationId, DownloadId)` using the normalized validated ID so a changed binding cannot reauthorize a pending transfer on that app. A client name shared across unbound instances can conservatively suppress an action. Preserve distinct actual downloads with new IDs.

1. Give both cleanup handlers the same dispatch lock and claim repository. Preserve the existing per-run attempted set. Supply application and run IDs through `AppJobContext`. Check pending claims before declaring eligibility. Preview reads only. A pending claim always suppresses a new send.
2. After final checks, atomically insert and commit the claim using a unique insert with conflict handling. If another run won, skip. A database error prevents the send. Do not hold a database transaction over HTTP.
3. Recheck cancellation and current settings. Release a reservation known never to have been sent. Once dispatch starts, treat an interrupted or lost response as uncertain. Never retry within the same run.
4. Clear by key and owning run only on definitive non-execution or confirmed disappearance from the complete Sonarr queue, with independent absence from a bound downloader for client removals. For an unbound client, verified queue absence ends the queue reservation while downloader status remains unknown. Accepted-but-present, partial remote changes and inconclusive reads retain the claim. An HTTP failure alone cannot prove no side effects.
5. On later enabled runs reconcile outstanding claims for the original app against fresh complete queue and matching verifier reads, even for vanished rows. Do not clear another live dispatch or substitute a different verifier. Use the stored validated ID for the verifier's read-only absence check. If evidence is insufficient, preserve the claim and report it for manual inspection. No time-based retry. A stale claim can suppress a legitimate retry after a crash before send. This trades availability for protection against duplicate destructive actions.

## History and state transitions

Extend [CleanupItem and CleanupEvidence](../../src/NzbDrone.Core/Jobs/LatestAttempt.cs) additively. Preserve previously saved history, including rows with no options. Freeze settings at run time. The [contract](contracts/jobs.md#history-details) defines the additional evidence.

| Condition | Item outcome and interpretation |
| --- | --- |
| Nonmatch, shared title, protected preference, unsafe or changed member | `kept` with a distinct reason. A prior unresolved claim is `unconfirmed` with no new attempt. |
| Fully qualified preview | `kept / preview`, eligible, neither system changed. |
| Failure before action on one transfer | `failed` with sanitized endpoint and reason. Both sides remain `notAttempted`. |
| Accepted ignore or category change and verified queue absence | `cleared`. Never describe the client copy as deleted. |
| Verified queue and client absence after removal | `removed`. The requested replacement remains a separate observation. |
| Explicit rejection or a known failed action | `failed` with separate side observations. Never translate failure into permission to retry. |
| Missing confirmation or lost reply without conclusive evidence | `unconfirmed`. Preserve observations from each side. |
| Shared failure stops remaining work | `unevaluated` for outstanding known groups. Unknown queue totals remain unknown. |

Derive localized checked, matched, eligible and attempted counts from the items. Count completed title decisions as evaluated, including nonmatches and conflicts. Count each localized item as eligible only after the final checks pass, in preview or enabled mode. Count actual sends once, including rejected or uncertain attempts, excluding reconciliation. Do not add vanished transfers to the current queue totals. Keep the current outcome totals mutually exclusive. Legacy wrong-series counters retain their existing meaning.

A shared failure before dispatch fails that instance. Failure after dispatch, an individual error or unresolved action makes it partial. A completed preview or deliberate skips alone succeed. Continue independent apps, preserve existing runner aggregation, interrupted state and 30-day history retention. Never infer a successful replacement from a cleared queue.
