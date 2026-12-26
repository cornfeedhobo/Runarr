# Sonarr and Radarr scan contract

Use the selected saved app's validated base URL, including its path prefix. Preserve existing proxy, TLS and optional basic authentication behavior. Set the saved key in `X-Api-Key`. Encode query values with the existing request builder. Disable redirects, HTTP error logging and request tracing. Limit each request to 30 seconds. Check shutdown between requests. Make reads sequential within each scan. Do not retry.

## 1. Read the entire queue

Send `GET /api/v3/queue?page=1&pageSize=100&sortKey=title&sortDirection=ascending` with exactly one provider flag.

| Connection | Additional parameter | Source |
| --- | --- | --- |
| Sonarr | `includeUnknownSeriesItems=true` | [QueueController](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Queue/QueueController.cs) |
| Radarr | `includeUnknownMovieItems=true` | [QueueController](https://github.com/Radarr/Radarr/blob/develop/src/Radarr.Api.V3/Queue/QueueController.cs) |

Require a successful JSON page with `page`, `pageSize`, `totalRecords` and `records`. Increment the one-based page number until the accumulated row count equals the advertised total. Honor the returned page size consistently. A first page with zero total and an empty array succeeds. Fail on malformed pages, wrong page numbers, repeated queue row IDs, changed totals, premature short pages or excess rows. Discard partial queue data on failure. A changing queue can still shift between reads without detection.

Read `id`, `title`, `downloadId`, `status` and `trackedDownloadState`. Compare enum strings case-insensitively. Collect rows across pages before requesting previews.

- Require `status=completed` and `trackedDownloadState` of `importPending` or `importBlocked`. Skip active, importing, imported, ignored and failed transfers. Do not infer eligibility from a warning, title or percentage.
- A completed row missing the state needed to determine eligibility fails the queue as invalid. A completed eligible row missing a usable download ID counts as unchecked by queue reference. Never group blank IDs together.
- Group by the exact download ID within one app. For conflicting eligibility among rows of one transfer, fail the inconsistent queue. Pick the first safe nonblank title in the group, falling back to its reference. Treat path-like titles as sensitive and retain only the leaf.

## 2. Read a preview per eligible group

Send `GET /api/v3/manualimport?downloadId=<encoded-id>&filterExistingFiles=true` once per distinct eligible ID. Omit folder and library identifiers. The [Sonarr controller](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/ManualImport/ManualImportController.cs) and [Radarr controller](https://github.com/Radarr/Radarr/blob/develop/src/Radarr.Api.V3/ManualImport/ManualImportController.cs) return an array. The scan never submits an import.

1. Include candidates with rejections. If a returned download ID is present, require it to match the requested ID. Reject malformed or truncated responses for that group. Do not silently drop unreadable candidates.
2. Extract the final filename from `path`, falling back to `relativePath` if absent. Split on both slash styles, independent of the Runarr host. Ignore directory names and the display field `name`. Exclude subtitle and artwork sidecars such as `.srt`, `.ass`, `.sub`, `.vtt`, `.jpg`, `.jpeg` and `.png`. Use the app's media preview as the candidate source.
3. An empty media list or missing filename leaves the whole group unchecked. Otherwise remove exactly the final extension and compare the entire stem to 32, 40 or 64 ASCII hexadecimal characters. Do not trim suffixes, decode hashes or inspect file contents.
4. Every stem must qualify. Retain original leaf names, including extensions, for a single finding per matching group. A complete mixed group is checked and unflagged. Continue after any per-group failure.

## Failure boundaries

| Observation | Safe reason | Queue read | Preview read |
| --- | --- | --- | --- |
| 401 or 403 | `credentialsRejected` | Failed | Unchecked |
| Network, DNS or TLS failure | `unreachable` | Failed | Unchecked |
| Timeout | `timeout` | Failed | Unchecked |
| Redirect, other unsuccessful response or invalid shape | `invalidResponse` | Failed | Unchecked |
| Queue coverage changed | `incompleteQueue` | Failed | — |
| No candidates, missing ID or incomplete names | `noCandidates`, `missingDownloadId` or `incompleteCandidates` | — | Unchecked |

Map failures at the HTTP boundary. Do not log raw exception messages, URLs, response bodies, filenames or secrets. Use only job ID, operation, duration, counts and safe codes for diagnostics. Reject unsafe references containing path separators or control characters and use the numeric queue reference for reporting. No direct storage access, app Test, event subscription, download client calls or remote mutations are part of a scan.
