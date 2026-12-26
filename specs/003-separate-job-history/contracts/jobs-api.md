# Jobs and History HTTP contract

Paths below are relative to the configured URL base and `/api/v1`. Use the existing v1 authentication, camelCase JSON and UTC timestamps. Return 401 for unauthenticated requests. A nullable response field can be absent or null. Use private, no-store responses for history and any response carrying evidence. Document the query defaults, response types and errors in `src/Runarr.Api.V1/openapi.json`.

## Definitions and compatibility

Preserve the [v1 settings, type catalog and single-app compatibility rules](../../002-job-runner-mvp/contracts/jobs.md#authenticated-runarr-api) with these changes.

| Request | Result |
| --- | --- |
| `GET /jobs?includeLatestAttempt=false` | 200 array of definitions with IDs, names, type, ordered application IDs and labels, availability, interval, next due time and current state. Omit reports and avoid reading evidence. This is the Jobs page request. |
| `GET /jobs` or `GET /jobs/{id}` | 200 with the existing v1 shape. Derive the optional latest attempt from retained history. Default `includeLatestAttempt` on the collection is true. |
| `GET /jobs/types` | 200 registered type IDs, translation keys and compatible implementations. |
| `POST /jobs` or `PUT /jobs/{id}` | 201 or 202 with the existing v1 resource. Save future settings only. |
| `POST /jobs/{id}/run` | 202 after accepting exactly one run, including all selected targets. Return the existing v1 resource. An asynchronous failure is recorded in History. |
| `DELETE /jobs/{id}` | 200 empty. Remove the idle definition and schedule. Keep all retained runs and their original deadlines. |

Keep field validation at 400, unknown definition at 404 and busy, conflicting or unavailable starts at 409. Reject server-owned history as a source of settings. A lost update, busy rejection, all-missing start or skipped interval creates no History entries. Only an accepted start or scheduled claim creates a run.

For default v1 reads and write responses select the newest visible run by acceptance order (highest run ID for that job). Batch collection lookups. Map single-app evidence to the root, multiple targets to ordered `results` and their aggregate counts to the root. Preserve the existing trigger, type, timestamps and reason semantics. No attempt for a never-run job or when all runs have expired. The existing scalar `state` remains compatible. The Jobs page uses only Waiting and Running from that field. Never load an old report as a substitute for a pending target.

## History list

`GET /jobs/history?jobId=7&page=1&pageSize=20&sortKey=date&sortDirection=descending`

| Parameter | Rules |
| --- | --- |
| `jobId` | Optional positive integer matching the historical definition ID, including a deleted definition. Omission selects all. No matches returns 200 with zero records. |
| `page` | Positive integer, default 1. Clamp an overshoot to the last populated page, or 1 when empty. |
| `pageSize` | Fixed at 20. Supply this explicitly when constructing `PagingResource`. |
| `sortKey` and `sortDirection` | Only `date` and `descending` (default) or `ascending`. |

Use 400 for invalid values. Allowlist the sort options and bind filter values. At one UTC instant apply [visibility](../data-model.md#retention-and-reads) and the optional filter, count children, and select the effective page. Sort on a known/unknown flag with unknown last, then `acceptedAt ?? startedAt` and `runId` in the chosen direction, then `ordinal` ascending. The fallback refers to the run start. Keep the same tie-break for undated groups. The first row of a page with ordinal greater than zero is a continuation.

Example 200 response after the second target fails

```json
{
  "page": 1, "pageSize": 20, "totalRecords": 2,
  "sortKey": "date", "sortDirection": "descending",
  "serverTime": "2026-12-25T12:00:10Z", "nextExpiry": "2027-01-24T12:00:05Z",
  "records": [
    {
      "id": 81, "runId": 42, "ordinal": 0,
      "jobId": 7, "jobName": "Imports", "jobType": "hashedFilenames", "jobMissing": false,
      "trigger": "manual", "acceptedAt": "2026-12-25T12:00:00Z",
      "runStartedAt": "2026-12-25T12:00:01Z", "runState": "partial",
      "expiresAt": "2027-01-24T12:00:05Z",
      "applicationId": 3, "applicationName": "Films", "applicationMissing": false,
      "state": "succeeded", "startedAt": "2026-12-25T12:00:01Z", "finishedAt": "2026-12-25T12:00:03Z"
    },
    {
      "id": 82, "runId": 42, "ordinal": 1,
      "jobId": 7, "jobName": "Imports", "jobType": "hashedFilenames", "jobMissing": false,
      "trigger": "manual", "acceptedAt": "2026-12-25T12:00:00Z",
      "runStartedAt": "2026-12-25T12:00:01Z", "runState": "partial",
      "expiresAt": "2027-01-24T12:00:05Z",
      "applicationId": 9, "applicationName": "TV", "applicationMissing": false,
      "state": "failed", "startedAt": "2026-12-25T12:00:03Z", "finishedAt": "2026-12-25T12:00:05Z"
    }
  ]
}
```

`id` identifies the app result across refreshes. `runId` groups siblings. The missing flags describe current existence by ID. Historical names and times are nullable and never filled from a current definition. `state` and `runState` use `waiting`, `running`, `succeeded`, `partial`, `failed` or `interrupted`. App elapsed time uses only the row's own start and finish. No evidence in the list. `nextExpiry` is the earliest non-null deadline over **all** matching visible groups. Empty results give `records: []`, `totalRecords: 0` and no deadline.

## History Details

`GET /jobs/history/{id:int}` takes the positive **app result ID**. Return 200 with the selected row's metadata plus `serverTime`, available `runFinishedAt` and the selected app's optional `counts`, `findings`, `unchecked` and `reason`. Use [the existing scan fields and safe codes](../../002-job-runner-mvp/contracts/arr.md#failure-boundaries) plus `missingTarget` and `runnerFailure`. For row 82 the failure may be `reason = unreachable` without counts. Row 81 may have one flagged download with a title, reference and leaf filenames. Neither response includes the other's evidence or run totals.

Return 404 for missing or expired results, even if housekeeping has yet to run. Deleting a live job or connection does not cause this 404. No History writes, reruns or cleanup commands. Keep `/api/v1/history` retired.

## Notifications

Publish the existing payload-free `jobs` sync after committed transitions and definition changes. The active page refetches on this signal, application changes or reconnect. No filenames, result objects or settings in events. A deadline can pass without any signal. The [browser](browser.md#refresh-and-expiry) handles that case.
