# Jobs, Apps and History contract

All routes use Runarr's existing authenticated `/api/v1` base. Preserve no-store behavior, URL bases and existing error responses.

## Jobs

`GET /jobs/types` adds one descriptor. Keep the existing default scan selected on Add Job.

```json
{
  "id": "removeWrongSeriesDownloads",
  "nameKey": "JobQueueRemoveDownloadsFromTheWrongSeries",
  "descriptionKey": "JobQueueRemoveDownloadsFromTheWrongSeriesHelp",
  "implementations": ["Sonarr"]
}
```

Display **Queue - remove downloads from the wrong series**. The visible description before Save must explain that the job sends show names to TVmaze, removes confirmed mismatches through Sonarr from the queue and downloader, and may delete downloaded files. State that without a matching NZBdav verifier the job still requests removal and reports the downloader result as unknown.

Example `POST /jobs` (201) or `PUT /jobs/{id}` (202) body

```json
{
  "name": "Clear mismatched shows",
  "jobType": "removeWrongSeriesDownloads",
  "applicationIds": [12, 19],
  "intervalMinutes": null,
  "cleanupOptions": {
    "confirmEnabled": false,
    "removalMethod": "removeFromClient",
    "blocklistMethod": "doNotBlocklist"
  }
}
```

The example shows the defaults. Missing options mean preview only. **Confirm enabled** applies the selected actions on manual and scheduled runs. Accept only the [supported action values](remotes.md#the-only-write). Store the options on the job and snapshot them as `cleanup.options` in History. Preview matches remain kept with reason `preview`. Count accepted queue-only actions as `cleared` after queue absence is verified. Record unsupported category changes as `noCategory`.

Only compatible Sonarr apps may be selected. Reject invalid or duplicate targets and invalid intervals. Keep the existing editor, manual default and positive-minute scheduling. Hide search settings. Reopening, editing, saving, testing a connection or viewing a report cannot trigger cleanup. `POST /jobs/{id}/run` accepts a manual start with 202, with existing conflicts for unavailable or busy jobs. An accepted run is not evidence of removal. Keep SignalR notifications free of report contents.

## Optional NZBdav verification

Use the existing `/applications` Sonarr schema and [settings](../data-model.md#saved-configuration). Name the advanced fields **NZBdav client name**, **NZBdav server** and **NZBdav API key**. Explain exact client-name binding and the verification-only use of the key. Verification is read-only even if the operator supplies a key with broader access.

Validate a well-formed HTTP(S) base without user info, query or fragment. Recommend HTTPS. Use the existing private field mask for nonempty keys and reject incomplete bindings. A masked value can retain a saved key only on the same binding. Require a fresh key when changing its destination. Check before the [provider mapper](../../../src/Runarr.Api.V1/ProviderResource.cs) substitutes the old secret. Keep the ordinary Sonarr connection test unchanged. Never echo keys in responses or validation failures.

## History and latest attempt

Keep `GET /jobs/history` lightweight. Add optional `cleanup` to `GET /jobs/history/{id}` and to each app's latest result on Jobs reads. Preserve the existing flattened single-app and nested multi-app shapes. Example for one fully confirmed removal

```json
{
  "jobType": "removeWrongSeriesDownloads",
  "state": "succeeded",
  "cleanup": {
    "options": {"confirmEnabled": true, "removalMethod": "removeFromClient", "blocklistMethod": "doNotBlocklist"},
    "cleared": 0,
    "removed": 1,
    "kept": 0,
    "failed": 0,
    "unconfirmed": 0,
    "items": [{
      "reference": "10000000-0000-4000-8000-000000000001",
      "title": "Star.Trek.S02E11.Fridays.Child.1080p.WEB-DL",
      "client": "nzbdav",
      "intended": {"title": "Star Trek: The Next Generation", "tvdbId": 71470},
      "alternative": {"title": "Star Trek", "tvdbId": 77526, "tvmazeId": 490},
      "episodes": [{"season": 2, "number": 11, "title": "Friday's Child", "intendedTitle": "Contagion"}],
      "outcome": "removed",
      "reason": "wrongSeries",
      "sonarr": "removed",
      "downloader": "removed"
    }]
  }
}
```

Use recorded job type even after edits. Render counts, both series, episode evidence, reference, client, localized explanation and separate text states for each system. Cover `wrongSeries`, `intendedMatch`, `ambiguous`, `incompleteEvidence`, `mixedTransfer`, `unsafeOutput`, `changed`, `lookupFailed`, `verificationFailed`, `rejected`, `stillPresent` and `unconfirmed`. Preserve known match details on a removal failure. Distinguish a successful empty check from missing evidence or interruption. Warn that interrupted runs may have removed files. Use keyboard-accessible details and text that wraps on small screens.

Credit [TVmaze](https://www.tvmaze.com/) for listing data, link its [CC BY-SA terms](https://www.tvmaze.com/api#licensing) and identify normalized comparisons. Build any show links from a fixed origin and validated numeric IDs. Keep existing 30-day expiry, scan and search rendering. Refresh the checked-in OpenAPI schema.
