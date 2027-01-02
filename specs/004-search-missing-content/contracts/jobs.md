# Runarr Jobs and browser contract

Extend [Jobs v1](../../003-separate-job-history/contracts/jobs-api.md) in place. Existing authentication, configured URL base, no-store responses, validation errors, revision conflicts, paging and retention continue. Never accept a remote URL, credentials, command body or winning content ID from a job request.

## Definition and execution

`GET /api/v1/jobs/types` includes this descriptor alongside `hashedFilenames`.

```json
{
  "id": "searchMissing",
  "nameKey": "JobSearchMissingContent",
  "descriptionKey": "JobSearchMissingContentHelp",
  "implementations": ["Radarr", "Sonarr"]
}
```

Example body for `POST /api/v1/jobs` (201) or `PUT /api/v1/jobs/{id}` (202). Use actual saved application IDs.

```json
{
  "name": "Find missing releases",
  "jobType": "searchMissing",
  "applicationIds": [3, 7, 9],
  "intervalMinutes": 30,
  "searchScope": "onePerProvider",
  "concurrentSearches": false
}
```

| Search scope label | Wire value | Distinct items per run |
| --- | --- | --- |
| One per provider | `onePerProvider` | Up to one movie and one season, drawn independently |
| One combined draw | `combined` | One uniform choice across all eligible items |
| One random provider | `randomProvider` | One uniform choice of eligible provider, then one uniform item within it |

- Create and full replacement default absent or null search fields to `onePerProvider` and false. Validate scope as an exact string. Use the host's [boolean converter](../../../src/NzbDrone.Common/Serializer/System.Text.Json/BooleanConverter.cs) for concurrency. Clients send JSON booleans. Legacy numeric 0 and 1 are accepted. Emit booleans. Reject unknown scope, numeric scope, quoted booleans and invalid application selections with 400 and no saved change.
- Keep the existing optional interval and ID rules. Legacy singular `applicationId` without a type still selects the hash scan. When saving that type, clear any search fields. No job type change starts a run. GET by ID and list, including `?includeLatestAttempt=false`, return effective settings for search jobs and omit both fields on scan jobs.
- `POST /api/v1/jobs/{id}/run` uses the same claim and settings as an interval start. HTTP 202 acknowledges the Runarr run. Preserve 409 for a busy job, competing edit or delete, or no usable target on manual start. DELETE stops future starts and preserves reports. Do not add a rerun, polling or progress endpoint. Keep SignalR messages as sync notifications.

## History and compatibility

`GET /api/v1/jobs/history` stays metadata-only. `GET /api/v1/jobs/history/{id}` returns the original job type, app identity, timing and states plus optional `search` evidence. An accepted movie search can include this fragment.

```json
{
  "jobType": "searchMissing",
  "state": "succeeded",
  "search": {
    "outcome": "submitted",
    "target": { "kind": "movie", "title": "Film X", "tmdbId": 9001 }
  }
}
```

A season target looks like `{"kind":"season","title":"Show Y","tvdbId":8001,"seasonNumber":2}`. Store a safe title and shared reference for the selected instance only. The structured outcome and optional existing top-level `reason` describe that instance. Omit unavailable values.

| Outcome | Target and explanation |
| --- | --- |
| `submitted` | Chosen item and confirmed command acceptance. No claim about the eventual download. |
| `noMissing` | No qualifying movie or season in a complete read. |
| `allQueued` | Every locally qualifying item was blocked, with no more specific winning item to report. |
| `queued` | This instance reports the winning item missing but has a queue match. Include that target. |
| `notSelected` | Eligible work existed, but this app, item or provider lost the draw. Include the winning target only when this app was eligible for it. |
| `failed` | Include target if selected. Explain via `missingTarget`, `targetChanged`, `credentialsRejected`, `unreachable`, `timeout`, `invalidResponse`, `incompleteQueue`, `incompleteLibrary`, `searchRejected` or `runnerFailure`. |
| `unconfirmed` | Chosen target. A request may have reached Arr. Do not infer refusal. |

For a partial read with usable records, keep the selected or skipped outcome and show `incompleteCoverage` as a warning. When malformed records leave no usable candidates, omit the target and use `search.outcome=skipped` with `reason=incompleteCoverage`. Display the warning without a clean no-work message. Show failure or uncertainty ahead of any skip. Waiting, running and interrupted rows may lack evidence. Preserve generic recovery reasons. The [data model](../data-model.md) defines row and group states.

Expose the same evidence in `latestAttempt.search` for one instance or `latestAttempt.results[].search` for several. Never aggregate search results into scan counts. Editing job type does not reinterpret older reports. Update the v1 OpenAPI document and verify omitted nullable properties on legacy responses.

## Browser contract

1. Keep Add Job on the existing hash scan by default, independent of registry ordering. Choose **Search - missing content** to display a labeled Search scope select and Concurrent Searches checkbox. Keep the common name, application picker, interval and actions. Use existing translated form controls. Explain the probability difference, per-instance queue exclusion, potential automatic downloads and delay bypass in the editor.
2. Initialize defaults on a new search selection. Restore both fields on edit, refresh, reconnect and validation errors. Drop them when switching to the hash scan. Preserve selected compatible app IDs. Never lose custom names. Ensure the explicit payload built on save includes both search fields even when false.
3. Use the current History shortcut and Details dialog. Translate the recorded job type and search outcomes. Show the chosen movie or series and season, per-app reason and available timing. Keep active, interrupted, missing-app and expired states readable. Never render hash findings or scan-only empty text for search evidence.
4. Preserve keyboard operation, focus return, readable labels at 375 px, URL-base routing and existing scan dimensions. Keep Jobs and History tables unchanged. Opening, editing and saving issue no Arr search.
