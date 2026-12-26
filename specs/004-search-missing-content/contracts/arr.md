# Outbound Arr contract

This allowlist applies to the search job only. The [filename scan](../../002-job-runner-mvp/contracts/arr.md) remains read-only. All routes are relative to the selected application's configured base path plus `/api/v3`. Reuse the existing HTTP client and request builder, JSON accept header, `X-Api-Key`, optional basic credentials, finite 30-second request timeout, cancellation checks and suppression of redirects, trace bodies and raw errors. Never follow links from response data. No connection test, filesystem, indexer or download-client access during a run.

## Read set

| Provider | GET path | Fields used |
| --- | --- | --- |
| Radarr | `wanted/missing?monitored=true&page=1&pageSize=100` | Paged records with local `id`, `tmdbId`, `title`, `monitored`, `isAvailable` and file indicators. Use the provider's default ordering. |
| Sonarr | `series` | Single array. Read local `id`, `tvdbId`, `title`, `monitored` and `seasons[]` with `seasonNumber`, `monitored` and `statistics`. |
| Radarr | `queue?page=1&pageSize=100&sortKey=title&sortDirection=ascending&includeUnknownMovieItems=true` | Read every row's `id` and local `movieId`. |
| Sonarr | `queue?page=1&pageSize=100&sortKey=title&sortDirection=ascending&includeUnknownSeriesItems=true&includeEpisode=true` | Read every row's `id`, local `seriesId` and `seasonNumber`. Compare with embedded episode identities using the [queue rules](#queue-identities). |

Use HTTP 200 and the expected JSON shape. Keep each provider's local references scoped to its saved application. Accept a zero-length series list or valid empty page. Read the queue after the library, before selection. Use one complete snapshot per instance per run. Concurrent remote changes can still occur after the last read.

**Paging.** Require `page`, positive `pageSize`, nonnegative `totalRecords` and a `records` array. Start at one. Honor the server's first returned size on later pages. Verify the page number, stable total and size, expected row count and progress. Stop at the advertised total. Reject detectable gaps, repeated pages and conflicting changes. Count raw records for paging and unique candidates for the draw. Deduplicate consistent repeated candidate listings. Reject duplicate queue row IDs as in the existing reader. Several queue rows sharing a download ID are valid.

**Movie checks.** Require positive local and shared IDs, `monitored=true` and `isAvailable=true`. The Missing list establishes absence. Exclude a record reporting `hasFile=true` or a positive `movieFileId`. Do not invent release dates or use a score filter.

**Season checks.** Require positive local and shared series IDs, monitored series, monitored season and a nonnegative season number. Require nonnegative integral counts and use exactly `statistics.episodeFileCount < statistics.episodeCount`. Ignore `totalEpisodeCount`, percentage, file quality, episode identities and prior search times. A count of 0/0 fails the test. Do not fetch episode lists.

**Invalid input.** Incomplete pages, malformed response envelopes, failed reads, redirects, cancellations and missing credentials never authorize a send to the affected app. Keep usable peers. Exclude library records with missing or inconsistent required identities or eligibility fields and mark the instance partial. If a shared key maps to conflicting local IDs on one instance, exclude that mapping and flag incomplete coverage. Apply the specific queue and title rules below. Keep the current connection version policy and report missing capabilities. Unsupported responses must never trigger broader fallback searches.

## Queue identities

Every status blocks. Match a Radarr row by local `movieId`. For Sonarr, compare the top-level and embedded episode values for the local pair `(seriesId, seasonNumber)`. Episode and pack rows block the whole implicated season on this instance. Season zero is distinct from an absent number. Never group by download ID or infer identity from a title.

| Sonarr identity evidence | Action on the reporting instance |
| --- | --- |
| Complete top-level pair alone or both sources agree | Block that season once. |
| Missing top-level fields and compatible embedded values | Fill the missing fields from the episode and block the resolved season. |
| Sources disagree | Block both implicated seasons and flag `incompleteCoverage`. Preserve each source's pairing. If only the seasons differ, use the shared series for both. If only the series differ, use the shared season for both. |
| A known series has no resolvable season | Block that series locally and flag `incompleteCoverage`. |
| No series can be identified | Flag `incompleteCoverage` and continue with identifiable rows. |

Apply the same warning to an unidentifiable Radarr movie. Never let conflicting evidence cancel a block. Preserve the warning alongside any usable outcome per the [History contract](jobs.md#history-and-compatibility). A malformed page or duplicate queue row ID still invalidates the instance read.

## Display titles

Use titles only for display. Reject a missing value or any control character before trimming surrounding whitespace. Reject the empty result and filesystem paths on either platform. Detect rooted paths, drive prefixes, directory separators and relative path components without touching the filesystem. Preserve Unicode and ordinary punctuation in usable titles.

Replace rejected titles before logging or storing evidence. Use `TMDB <id>` for a movie and `TVDB <id>` for a series. Render the season number once, for example `TVDB 81189 · Season 2`. A fallback alone does not change eligibility or coverage. Never use a title in grouping, queue checks or command bodies.

## Only permitted mutation

For each selected recipient use `POST /command` with JSON content type and exactly one of these bodies. Numbers are examples of that instance's local identifiers.

| Winner | Body |
| --- | --- |
| Movie | `{"name":"MoviesSearch","movieIds":[42]}` |
| Season | `{"name":"SeasonSearch","seriesId":81,"seasonNumber":2}` |

A season with one missing episode still uses SeasonSearch. Never send a bulk missing, episode, upgrade, manual import or grab command. A season search may consider upgrades and multiple releases inside Sonarr. Runarr chooses only incomplete seasons and delegates release selection to Sonarr. The [research](../research.md) explains the delay profile behavior.

## Failure and delivery contract

| Observation | Result |
| --- | --- |
| Missing or changed app, failed GET, invalid envelope or incomplete queue | Failed, no submission. Use safe reason codes from the [Jobs contract](jobs.md#history-and-compatibility). |
| HTTP 200 or 201 with positive integral command `id` and no redirect | Submitted. A normal 201 Location header is permitted. No polling. |
| Explicit refusal such as 400, 401, 403, 404, 422 or 429 | Failed. Preserve the other recipients' results. No retry. |
| Timeout or transport failure after a possible send, HTTP 408, 5xx, unexpected redirect, malformed or otherwise ambiguous reply | Unconfirmed and partial. Do not resend, choose a substitute, or claim a download. |

Classify a proven failure before dispatch as failed. No retry middleware may repeat these POSTs. This job makes no promise of exactly-once delivery across crashes or independent runs. A fresh run can draw the same content again.
