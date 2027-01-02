[All jobs](index.html)

# Queue - remove downloads with hash filenames

Use this job to find completed downloads where every media filename
looks like a hash. Start in preview mode. Runarr reads the queue and
lists media files through the Sonarr or Radarr API. Runarr needs no
download mount.

Leave **Confirm enabled** off to keep the queue and files unchanged.
If you enable cleanup, the default removal method can delete downloaded
files.

[Network policy](#network-policy) · [Setup](#run-a-scan) ·
[Filename rules](#which-files-count) · [Cleanup](#apply-cleanup) ·
[History](#interpret-the-report) · [Runarr API](#api-example)

## Network policy

Allow outbound requests from Runarr to each selected app and allow the
same requests at the destination. Use the host, port and URL base from
Settings → Apps. For example, if the URL base is `/sonarr`, the queue
path is `/sonarr/api/v3/queue`. Allow query strings on the paths below.
Runarr sends the app's API key in `X-Api-Key`.

The scan needs two GET routes. The connection test uses a third route.

| When | Method and path on Sonarr or Radarr | Purpose |
| --- | --- | --- |
| Preview and cleanup | `GET /api/v3/queue` | Read every page of the queue. Cleanup also rereads it before and after removal. |
| Preview and cleanup | `GET /api/v3/filesystem/mediafiles?path={parent}` | List media files recursively. Runarr URL-encodes the parent directory. |
| App connection test | `GET /api/v3/system/status` | Read the app version. A successful test does not prove that the scan routes are open. |

If your policy filters query parameters, allow `page`, `pageSize`,
`sortKey` and `sortDirection` on the queue route. Sonarr also uses
`includeUnknownSeriesItems`. Radarr uses `includeUnknownMovieItems`.

If you enable cleanup, allow these additional routes on the same apps.

| Method and path | Purpose |
| --- | --- |
| `GET /api/v3/manualimport?downloadId={id}&filterExistingFiles={flag}` | Compare the flagged download with two import previews, first with `true` to filter out existing files and then with `false` to include them. |
| `GET /api/v3/rootfolder` | Protect library roots from removal. |
| `DELETE /api/v3/queue/{id}` | Apply the selected actions to a numeric queue row ID. Allow the query parameters `removeFromClient`, `changeCategory`, `blocklist` and `skipRedownload`. |

The manual import request uses the download ID. The DELETE request uses
the queue row ID. Blocklist and Search uses the same DELETE request.
Runarr sends no separate search command for this job.

If you link a Sonarr download client to [NZBdav](queue-remove-downloads-from-the-wrong-series.html#verify-removal-with-nzbdav),
also allow these requests to the configured NZBdav server for enabled
cleanup. Runarr sends the NZBdav API key in `X-Api-Key`.

- `GET /api?mode=history&output=json&nzo_ids={downloadId}` reads the transfer record.
- `GET /api?mode=queue&output=json` lists active transfers.

## Run a scan

1. [Connect Sonarr or Radarr](index.html#connect-an-app).
2. Open **Jobs → Add Job** and select **Queue - remove downloads with hash filenames**.
3. Enter a name and select one or more applications. Leave **Interval (minutes)** blank for a manual run.
4. Save the job and select **Run Now**.
5. Open **History → History Details** for each app to review the results.

Jobs shows the current app and stage. During **Scanning media files**,
`18/50` means that Runarr processed 18 downloads. A single listing can
cover all 50, so the counter can stay at zero until the app responds.

## Which files count

Runarr groups queue rows by `downloadId` across pages. It scans completed
downloads in `importPending` or `importBlocked` state. It skips active
transfers.

Suppose Sonarr reports `/data/downloads/tv/Moss.Harbor.S01` as the
`outputPath`. Runarr sends one request to Sonarr for that parent folder.

```http
GET /api/v3/filesystem/mediafiles?path=%2Fdata%2Fdownloads%2Ftv
```

Runarr reuses the listing for every download under that parent. It matches
the exact output file or files inside the output folder, including
subfolders. Files in `Moss.Harbor.S01.Extras` belong to a different folder.

Runarr uses the filenames the app returns. It ignores subtitle and artwork
extensions, then removes everything from the first dot in each filename.
Every remaining name must be exactly 32, 40 or 64 hexadecimal digits
(`0–9`, `a–f` or `A–F`). Runarr reads no file contents and calculates no
checksums.

In these examples, `HASH` stands for `0123456789abcdef0123456789abcdef`.

| Files in the Moss Harbor download | Result | Why |
| --- | --- | --- |
| `HASH.mkv.strm` | Flagged | Runarr removes both extensions. |
| `HASH.1080p.mkv` | Flagged | Runarr removes every suffix after the first dot. |
| `HASH.mkv`, `English.srt`, `poster.jpg` | Flagged | Only the video counts. |
| `HASH.mkv`, `Moss.Harbor.S01E02.mkv` | Checked, no flag | One descriptive name protects the whole download. |
| `Moss.Harbor.HASH.mkv` | Checked, no flag | The name before the first dot is `Moss`. |
| No matching media files | Unchecked | Runarr has no filename to evaluate. |

## Apply cleanup

Choose one Removal Method and one Blocklist Release option. To apply them
on every manual and scheduled run, select Confirm enabled and save. Each
run scans the current queue, so it can affect new downloads.

| Removal Method | Request to Sonarr or Radarr |
| --- | --- |
| Remove from Download Client (default) | Remove the download from the client. The client can delete its files. |
| Change Category | Use the client's post-import category. If none is set, skip both actions. |
| Ignore Download | Clear the queue entry and leave the download in the client. |

| Blocklist Release | Request to Sonarr or Radarr |
| --- | --- |
| Do not Blocklist (default) | Skip blocklisting and replacement search. |
| Blocklist Only | Block the release without a replacement search. |
| Blocklist and Search | Block the release and request a replacement. This can start a download. |

Runarr keeps pending imports. For a flagged download, all rows must be
blocked and agree on the client, title, size, output path, category and
series or movie. Before removal, Runarr makes sure that the first import
preview matches the listed paths and download ID. The second preview
must agree on the files and their sizes. A mismatch stops removal.

The output file or folder name must match the release title. Runarr
allows a suffix such as ` (2)`, a video extension and `.strm`. It skips
the download if files fall outside the output path or if the path overlaps
a library root or another known download. Changes to the queue rows,
cleanup settings or app connection also stop removal.

Runarr sends one removal request per qualifying download and reads the
queue again. A cleared queue does not prove that the client deleted files.
With Remove from Download Client, Radarr and Sonarr without a
[linked NZBdav client](queue-remove-downloads-from-the-wrong-series.html#verify-removal-with-nzbdav)
can report Unconfirmed even when the queue entry disappears. Runarr can
only confirm client removal when the transfer leaves both the NZBdav
queue and history. If History shows Unconfirmed, inspect both the app
and the client before retrying.

## Interpret the report

For example, `8 eligible · 7 checked · 2 flagged · 1 unchecked` means
that two of the seven checked downloads matched. See the original names
under **Downloads with hash-like filenames**. Expand the corresponding
cleanup result to see the decision.

- **Unchecked** means the app result is Partial. Look for a missing
  download ID, a missing or conflicting output path, or an empty listing.
  Runarr skips paths that require a scan of the filesystem root.
- If several downloads under one parent are unchecked, inspect access to
  `GET /api/v3/filesystem/mediafiles`. A policy that returns HTTP 403
  can trigger a credentials error even when the queue request succeeds.
  A failed or malformed listing affects every download under that
  parent. Each request has a 30-second timeout. Runarr continues with
  other parents.
- If the queue read fails, Runarr cannot report reliable counts. If the
  queue changed during paging or rows disagree on eligibility, let the
  queue settle and run the scan again.

If the filenames are readable but identify a different TV show, use the
[wrong-series preview](queue-remove-downloads-from-the-wrong-series.html) to investigate.

## API example

Create a manual scan for two saved apps with `POST /api/v1/jobs`.

```json
{
  "name": "Check stalled imports",
  "jobType": "hashedFilenames",
  "applicationIds": [12, 19],
  "intervalMinutes": null,
  "cleanupOptions": {
    "removalMethod": "ignore",
    "blocklistMethod": "blocklistOnly",
    "confirmEnabled": false
  }
}
```

The [History detail response](index.html#api) includes `counts`, `findings`
and `unchecked`. During the run, `progress` shows the stage and counts.
After the scan, `cleanup` lists the selected actions and outcomes. A queue
failure can return a `reason` without counts.
