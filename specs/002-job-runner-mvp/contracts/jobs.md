# Jobs API and browser contract

## Authenticated Runarr API

Paths are relative to the configured base path and `/api/v1`. Follow existing v1 authentication, validation responses, JSON casing and UTC timestamps. Unauthorized requests receive 401 and perform no work. Expose the operations and response shapes in `src/Runarr.Api.V1/openapi.json`.

| Method and path | Success | Behavior |
| --- | --- | --- |
| GET `/jobs/types` | 200 array | Registered types with `id`, `nameKey`, `descriptionKey` and compatible `implementations` |
| GET `/jobs` | 200 array | All saved jobs with current target availability and latest attempt |
| GET `/jobs/{id}` | 200 resource | One job |
| POST `/jobs` | 201 resource | Save settings without contacting the target |
| PUT `/jobs/{id}` | 202 resource | Replace editable settings on an idle job |
| DELETE `/jobs/{id}` | 200 empty | Delete the idle job, its schedule and its result |
| POST `/jobs/{id}/run` | 202 resource | No payload required. Atomically accept a manual attempt and return without waiting for the scan |

Editable fields are `name`, `jobType`, `applicationIds` and `intervalMinutes`. Require a registered type and a nonempty list of distinct saved IDs compatible with that type. For older single-app clients, accept `applicationId` and default the omitted type to `hashedFilenames`. Reject conflicting singular and plural IDs. Preserve singular response fields for jobs with one app. An absent or null interval disables scheduling. Validate the route ID and reject a conflicting body ID. Never bind state, target settings, triggers, results or due times from input. Use 400 for field errors or invalid selections on save, 404 for an unknown job, and 409 for a busy job, stale write or no available targets on start. A rejected start cannot replace the last result. Network failures after acceptance are run outcomes.

Example creation body

```json
{"name":"Check imports","jobType":"hashedFilenames","applicationIds":[7,9],"intervalMinutes":15}
```

Each job returns `applications` in selection order. A missing app retains its ID with an absent or null name. `targetAvailable` is true if at least one compatible app remains.

A multi-app run returns `latestAttempt.results`, one entry per selected ID. Each entry includes the original app ID and available name plus either scan counts, findings and unchecked downloads or a safe reason. The parent counts sum complete queue reads. Never merge findings across apps. If any app fails while another provides counts, or any download is unchecked, return `partial`. If no app yields counts, return `failed` with per-app reasons and no totals.

Example of a scheduled single-app run

```json
{
  "id": 3,
  "name": "Check imports",
  "jobType": "hashedFilenames",
  "applicationIds": [7],
  "applications": [{"id":7,"name":"Sonarr Home"}],
  "applicationId": 7,
  "applicationName": "Sonarr Home",
  "targetAvailable": true,
  "intervalMinutes": 15,
  "nextDueUtc": "2026-12-24T10:30:00Z",
  "state": "partial",
  "latestAttempt": {
    "applicationId": 7,
    "applicationName": "Sonarr Home",
    "trigger": "scheduled",
    "startedAt": "2026-12-24T10:15:02Z",
    "finishedAt": "2026-12-24T10:15:05Z",
    "counts": {"eligible":2,"checked":1,"flagged":1,"unchecked":1},
    "findings": [
      {
        "reference":"transfer-42",
        "title":"Example S01",
        "filenames":["0123456789abcdef0123456789abcdef.mkv"],
        "reason":"allHashNames"
      }
    ],
    "unchecked": [
      {"reference":"transfer-43","title":"Example S02","reason":"noCandidates"}
    ]
  }
}
```

Use `neverRun`, `waiting`, `running`, `succeeded`, `partial`, `failed` or `interrupted` for state. Omit unavailable optional fields or return null. Only succeeded and partial app scans carry counts and both arrays, which may be empty. For single-app failures use `latestAttempt.reason`. Multi-app failures use `results[].reason`. Both accept a [scan error](arr.md#failure-boundaries), `missingTarget` or `runnerFailure`. No application credentials, raw paths or internal revision appear on this resource.

## Browser and refresh

- Keep Jobs at the existing home route with its heading, sidebar, logo and URL base. Fetch Jobs and saved Apps using existing authenticated client helpers. Opening, saving, reloading or reconnecting never scans an app.
- Always show Add Job. Use the type dropdown from `/jobs/types`, a name, checkboxes for compatible apps and an optional interval in minutes. Show Select all and Clear for multiple choices. Disable saving an empty or invalid selection. Link to Settings → Apps when none are available. Use existing localized form, modal, button and confirmation patterns. Preserve input on validation failure.
- Show target, cadence, next due time, Run Now, edit and delete. While waiting or running disable all three actions. Show each missing target. Disable Run Now only if all targets are missing. Allow reassignment or removal once idle. Show no Arr event options.
- Present the latest attempt's original targets, trigger, available timestamps, state, counts, suspected downloads and unchecked reasons. Use text labels and accessible status updates. Render remote text as plain text. An error loading Jobs must not look like an empty list or a successful scan.
- After committed changes send a `jobs` SignalR `sync` notification with no result object. Refresh the mounted page through `pagePopulator` on sync, app changes and reconnect. Refetch after a 409. Prevent older responses from replacing newer state. A refresh must not discard an open edit.
- Keep System → Tasks and the generic command endpoint unchanged. There is no public scan command, event receiver, cancellation or history route.
