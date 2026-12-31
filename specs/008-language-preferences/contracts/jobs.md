# Job API and editor contract

## Runarr v1

Use the existing authenticated [jobs endpoints](../../../src/Runarr.Api.V1/Jobs/JobController.cs#L26). Keep `jobType` equal to `removeLocalizedReleases`. GET `/api/v1/jobs/types` already supplies the language catalog and `hasRootFolders`. The editor uses that flag for availability. The server checks current configuration independently on save and run.

Example `cleanupOptions` for a new Audio only preview that protects English on every track.

```json
{
  "matchMethod": "audioOnly",
  "keepAudioLanguages": [1],
  "confirmEnabled": false,
  "removalMethod": "removeFromClient",
  "blocklistMethod": "blocklistAndSearch"
}
```

- POST `/api/v1/jobs` returns 201. PUT `/api/v1/jobs/{id}` returns 202. Use GET by ID to verify persisted settings. Preserve old payloads following the [mode table](../data-model.md). Reject invalid combinations with a field-specific 400.
- A PUT changing the effective method or either language set must persist `confirmEnabled: false`, even if the request carries an old true value. Treat an unchanged second PUT with explicit true as confirmation. Refresh the saved row after each write. Saving never runs the job.
- With no roots, accept an existing audio job's unchanged settings with confirmation off. Compare against the persisted job before applying general root validation. Keep missing-target and concurrency protections. Require roots for new audio settings or enabling either audio mode. Reject manual runs with 409 while roots are absent.
- GET history and latest attempt must agree on the recorded method, reason and counts. Keep old JSON readable. Regenerate [OpenAPI](../../../src/Runarr.Api.V1/openapi.json) from the debug host and review only relevant changes.

## Editor and results

Show **Title only**, **Title + audio check** and **Audio only**. Keep the current new-job defaults. Never change an existing method based on root availability. Show only applicable pickers, disable both audio choices without configured roots and link to Media Management. A missing-root job retains its selected method and can still save a change to preview.

Reset confirmation immediately on a method change, checkbox change, Select All or Clear that changes a set. Explain that the next save is a preview and require reopening the saved selection to enable cleanup. Show the method on the Jobs row. For Audio only, write “No preferred audio found” only after a complete check. Show why any track, file or profile protected a transfer. Preserve unknown counts on failures.

## Sonarr and FFmpeg

Reuse the [current remote operations](../../006-remove-localized-releases/contracts/remotes.md). Extend only the read projection of GET `manualimport` with `downloadId`, `series.id` and `episodes[].{id,seriesId,seasonNumber,episodeNumber}` alongside path and size. Missing ownership prevents Audio only from acting. Retain the existing title-mode checks for older responses.

Read every audio stream's language and title with ffprobe. Keep local files on the file protocol. For a local `.strm` file, accept one UTF-8 URL up to 8 KiB under the Sonarr connection's `strmBaseUrl` or, by default, the matching NZBdav server's `/view/` directory. Pass the URL to ffprobe and disable redirects. Apply Runarr’s proxy and bypass rules to the stream URL. If a required proxy fails, keep the transfer without a direct retry. Retain the restrictions on paths, symlinks and supported formats. Any wanted or profile-protected track vetoes removal. Reject an unknown track or a file with no readable tracks. Use the existing Sonarr queue action at most once per transfer. Preserve all removal methods, blocklist choices, optional downloader verification and pending-action recovery.
