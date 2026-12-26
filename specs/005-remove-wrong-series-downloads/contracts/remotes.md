# Remote service contract

Only the queue deletion below may change remote state. Use the existing HTTP client, 30-second request limit, fixed paths, no redirects, trace or raw error logging. Separate builders and credentials by service. Check cancellation before calls, especially immediately before dispatch. Never follow links supplied in responses.

## Sonarr reads

Use the saved URL base, Sonarr key header and optional basic credentials under `/api/v3`. Require successful JSON with the expected shape. An unreadable list differs from a valid empty list.

| GET | Required use |
| --- | --- |
| `queue?includeUnknownSeriesItems=true&includeEpisode=true&sortKey=title&sortDirection=ascending&pageSize=100&page=1` | Reuse ArrReader.Pages through the last page. Validate page numbers, sizes, totals, row counts and unique row IDs. Read the full queue before deciding anything. Include all statuses in grouping and safety checks. |
| `series` and `rootfolder` | Map local IDs to titles, year, aliases, TVDB IDs and paths. Protect library directories, including configured empty roots. |
| `episode?seriesId={positiveLocalId}` | Read every intended episode, including other seasons. Use local IDs to verify membership. Existing files never justify removing a release. |
| `manualimport?downloadId={encodedId}&filterExistingFiles=false` | Read every media candidate, including existing matches. Check identity, absolute path and size. Use the leaf for parsing. Ignore the inferred show and episode as proof of actual content. Do not supply a folder or submit an import. |

Only consider groups where every row is completed and importBlocked, with consistent known target and client. Reject missing or unsafe IDs, IDs reused by different clients, mixed states, unknown members and contradictory paths. A Sonarr queue row ID is distinct from the opaque transfer ID.

Require a dedicated output file or directory for this release. Use path components and the remote path syntax, including Windows case rules. Reject roots, traversal, ambiguous paths, equality or nesting in either direction with a library or another transfer, and candidates outside the output. Require the output leaf to identify the release, allowing a media extension or numeric collision suffix. Skip if these checks cannot establish isolation. Remote aliases and symlinks cannot be fully verified through Sonarr.

## Episode evidence

- Recognize an unambiguous show prefix, SxxEyy token and episode title before known release metadata such as a resolution. Strip a trailing stream pointer extension and media extension before parsing. Accept names like `Star Trek S02E11 Fridays Child 1080p AMZN WEB-DL DDP5 1 H 264-Kitsune.mkv.strm`. Preserve digits and letters, use invariant case and ignore punctuation and spacing for equality. Do not accept substring or approximate matches.
- Require consistent release and preview evidence. For packs the common release may supply just the show and season. Every media file must identify its own episode and agree with those constraints. Account for every queued episode number and every preview, including multi-episode members. An extra, unparseable, combined or conflicting segment without individual proof protects the entire transfer. Empty previews never qualify.
- First rule out the intended show. An episode title fitting that show anywhere, including a segment or alternate order, vetoes deletion. Include recognized aliases and title variants. A name shared by two shows requires distinct episode evidence. Unknown episode titles or unresolved numbering cannot authorize removal.
- Use a fresh unauthenticated HTTPS request to `api.tvmaze.com`. Send only a validated, bounded show name in `GET /search/shows?q={encodedShow}`. Reject paths, URLs, credentials, malformed names and raw release strings. Only numeric TVmaze IDs may enter subsequent paths. Use `GET /shows/{id}/akas` for possible aliases where the canonical name differs. For exact name or alias candidates use `GET /shows/{id}/episodes?specials=1`. Never trust rank. Evaluate all returned candidates and any exact local alternatives, including the intended series independently. Check local alternatives against their Sonarr listings as an additional veto. Missing identity on a plausible match, ambiguous results or any unresolved member means keep.
- Require exactly one matching alternative across the group, with a positive `externals.thetvdb` different from the intended TVDB ID. Match every season, number and episode title. An empty search means insufficient evidence. Broken or incomplete lookups fail the item. Cache by query and show ID within the app run, including failures. Use the existing host limiter at 0.55 seconds between calls and honor 429 backoff by suspending further lookups during the indicated delay. No retry loop. See [TVmaze documentation and attribution](https://www.tvmaze.com/api).

## NZBdav verification

For a matching configured client use only the operator-saved NZBdav URL base and its own `X-Api-Key` header. No key in a query string. Never discover credentials or destinations from Sonarr.

1. Require a valid transfer GUID. Read `GET /api?mode=history&nzo_ids={guid}&output=json` and `GET /api?mode=queue&output=json`. Validate `history` and `queue` objects, each with `noofslots` equal to the complete `slots` length and valid `nzo_id` values. A truncated view cannot prove absence.
2. Before removal require one completed history slot matching the ID, name and transfer bytes, with no active occurrence. Compare category if available. A conflict or missing entry stops removal. A failed verification read fails the item. Never compare transfer bytes to stream pointer length.
3. After removal require zero filtered history entries and absence from the entire active queue. A remaining matching entry means present. Unexpected shapes, mismatched IDs or failed reads mean unknown. With no matching verifier, issue no downloader requests and record unknown after dispatch.

## The only write

Only write when `confirmEnabled` is true. For each eligible original group recheck the current application settings, full queue, grouping, all path boundaries, preview contents and any bound verifier. Reapply the match with the same independent catalog evidence. Finish with a fresh queue identity check. Use one current row ID from the unchanged group.

```http
DELETE /api/v3/queue/{rowId}?removeFromClient=true&blocklist=false&skipRedownload=true&changeCategory=false
```

The example shows enabled defaults. Follow the choices from [Sonarr](https://github.com/Sonarr/Sonarr/blob/develop/frontend/src/Activity/Queue/RemoveQueueItemModal.tsx) and [Radarr](https://github.com/Radarr/Radarr/blob/develop/frontend/src/Activity/Queue/RemoveQueueItemModal.tsx).

| Removal Method | removeFromClient | changeCategory |
| --- | --- | --- |
| `removeFromClient` | true | false |
| `changeCategory` | false | true |
| `ignore` | false | false |

| Blocklist Release | blocklist | skipRedownload |
| --- | --- | --- |
| `doNotBlocklist` | false | true |
| `blocklistAndSearch` | true | false |
| `blocklistOnly` | true | true |

Require `downloadClientHasPostImportCategory` for every member before changing category. Only Remove from Download Client expects downloader absence. For other methods require an accepted request and queue absence. Report the category change as requested. Never infer that a search succeeded from the queue response.

Send no body. Do not use bulk routes, direct downloader mutations, filesystem actions, retries or separate searches. No fallback after a refusal. The [controller](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Queue/QueueController.cs) can finish without a response body.

After dispatch read a fresh complete Sonarr queue and, for downloader removal, the bound downloader independently, including on lost responses where possible. Require absence of every row for that transfer. For an accepted 2xx with stale presence allow one further read after two seconds. Never repeat the DELETE. Treat explicit request denials as Sonarr rejection, with no inferred client rejection. A timeout, redirect, missing row at dispatch, 5xx or ambiguous error leaves delivery uncertain. Two independent verified absences can resolve a lost response. A protocol conflict stays unconfirmed. Apply the [outcome table](../data-model.md#transitions-and-aggregation). Do not let a failed confirmation discard the other side's evidence.
