# Data model

## Saved configuration

| Owner | Fields and invariants |
| --- | --- |
| Job | Existing `name`, `jobType = removeWrongSeriesDownloads`, distinct nonempty `applicationIds` for Sonarr, nullable positive `intervalMinutes`. Existing claim, revision and due time rules. Search settings do not apply. |
| Sonarr application | Existing settings JSON plus optional advanced `nzbDavClientName`, `nzbDavBaseUrl`, `nzbDavApiKey`. Either all blank or all valid. The client name matches one Sonarr downloader. Use existing URL constraints and secret masking. Preserve omitted settings on legacy edits. Clear all three together to disconnect. |

Migration 50 adds nullable `Jobs.CleanupOptions` JSON. Missing options and unchecked `confirmEnabled` mean preview only. Store the selected removal and blocklist methods with the run's evidence. Switching away from cleanup clears the job's options. Existing applications, job defaults and old evidence remain readable. The optional connection verifies one named downloader per Sonarr. It does not restrict the job to that client.

## Per-app working data

1. **Snapshot** — All queue rows keyed by unique row ID, including unknown items. Index by client name and opaque download ID. Also check for download ID collisions across clients. A missing identity gets a separate skipped record by row ID. Never group on empty values. Keep other transfers' paths for overlap checks.
2. **Transfer** — Client, download ID, full row ID set, release title, output path, size, intended local and TVDB series IDs, episode IDs, status and import state. Add the unfiltered multiset of preview paths, sizes and parsed episode tuples. Keep full paths only in memory. A transfer with any blocked row enters the report once, including mixed-state groups.
3. **Match** — Each tuple holds show text, season, episode number and episode title. Compare against intended names, aliases and episode titles across all seasons. The sole acceptable alternative has distinct TVDB identity and exact show or alias, numbering and title support for every tuple. Keep matching episode titles and the TVmaze show ID for explanation. See the [remote contract](contracts/remotes.md).
4. **Mutation boundary** — Compare the original transfer with a fresh snapshot including all members and paths. Compare sets independently of row order. Revalidate the preview, matched identity, output boundaries, client and current application. Any difference cancels the action. Keep an attempted set for this job run, shared by its selected apps. Use the bound downloader origin and base path plus transfer ID, falling back to client name plus ID. Mark before dispatch. Skip duplicate references even on a lost reply. Separate jobs share no durable attempt history. A changed transfer cannot enter the run as a new candidate.

## Stored evidence

Add nullable `cleanup` to `AppEvidence` in `JobRunApps.Evidence`. Publish the same object through [History and latest attempts](contracts/jobs.md). Do not fill scan counts or search evidence for cleanup.

| Field | Meaning |
| --- | --- |
| `removed`, `cleared`, `kept`, `failed`, `unconfirmed`, `unevaluated` | Mutually exclusive counts derived from the items. Their sum equals the distinct blocked transfers considered. |
| `evaluated`, `attempted` | Transfers with a series decision and transfers with a cleanup attempt. These counts overlap the outcomes. |
| `failure` | Shared queue or initial library failure. A fixed endpoint label, bounded reason and optional HTTP status. |
| `items[].failure`, `items[].verificationFailure` | Individual request failure and any separate downloader confirmation failure. |
| `items[]` | One result per transfer, in first queue occurrence order. |
| `reference`, `title`, `client` | Safe display reference, release title and client name. Fall back to the queue row reference for unsafe or missing values. |
| `intended`, `alternative` | Optional show title and TVDB ID, with matched TVmaze show ID on the alternative. Omit missing identities. |
| `episodes[]` | Season, number, release episode title and intended title where known. Retain only display evidence for the decision. |
| `outcome`, `reason` | Item outcome and bounded translation key, never exception text. |
| `sonarr`, `downloader` | Independent states `notAttempted`, `removed`, `rejected`, `present`, `categoryRequested` or `unknown`. Presence alone cannot establish rejection. |

Strip paths, URLs, credentials, raw payloads and control characters from all display fields. Never serialize preview objects. Keep the app reason alongside the structured failure.

## Transitions and aggregation

| Event | Item outcome | Effect |
| --- | --- | --- |
| Ambiguous, intended match, unsafe, changed, absent or unsupported evidence | kept | No write, both sides notAttempted |
| Required read fails before dispatch for this item | failed | No write, both sides notAttempted. Continue with other transfers. |
| Preview only or unsupported category | kept | Record the reason and send no writes |
| Sonarr accepts Ignore Download or Change Category and clears the queue | cleared | No downloader deletion was requested |
| Both sides confirm removal | removed | No further action |
| Explicit refusal or verified remaining entry after accepted request and final check | failed | Record both observations. Preserve any known removal. |
| Lost reply, contradictory or unavailable confirmation | unconfirmed | Preserve known observations, no retry. An explicit rejection takes priority over missing confirmation. |

Use existing Waiting → Running → terminal states. An unreadable initial queue fails the app with a shared failure and an unknown transfer count. An initial library failure fails the app and marks affected transfers unevaluated. A failed full queue recheck stops further writes on that app. Before any write this is Failed. After dispatch retain evidence, mark remaining items unevaluated and finish Partial. An item failure or uncertainty makes an otherwise readable app Partial. Empty or entirely deliberate skips succeed. All apps failed means Failed, all succeeded means Succeeded, otherwise Partial. Shutdown uses Interrupted with no automatic replay. Completed app checkpoints and 30-day expiry remain unchanged.
