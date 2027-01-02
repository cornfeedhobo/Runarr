# Runarr

Runarr runs jobs against Sonarr and Radarr, on demand or on a schedule.
[Deploy Runarr](deploy.html), open the web UI on port 9797 and set up authentication.

## Choose a job

| Job | Apps | What a run can change |
| --- | --- | --- |
| [Queue - remove downloads with hash filenames](queue-remove-downloads-with-hash-filenames.html) | Sonarr and Radarr | Previews by default. Enabled cleanup can clear blocked imports, delete files, blocklist releases or request replacements. |
| [Search - missing content](search-missing-content.html) | Sonarr and Radarr | Starts searches that can trigger downloads. Sonarr searches whole seasons. |
| [Queue - remove downloads from the wrong series](queue-remove-downloads-from-the-wrong-series.html) | Sonarr | Previews by default. Once enabled, it can clear queue entries, delete downloaded files, blocklist releases or trigger replacement searches. |
| [Remove releases in non-preferred languages](remove-releases-in-non-preferred-languages.html) | Sonarr | Choose whether to check translated titles or audio tracks. A match on your keep list protects the whole download. Enabling cleanup can delete downloads and request replacements. |

## Connect an app

1. Go to **Settings → Apps** and add Sonarr or Radarr. Give each instance a
   distinct name so you can tell them apart in History.
2. Enter the server URL as Runarr sees it. Include the port and any URL base,
   for example `http://sonarr:8989` or `https://media.example.org/sonarr`.
   Runarr supplies the API path. In a container, `localhost` usually points
   back to Runarr.
3. Enter the app's API key. If a reverse proxy also requires HTTP Basic
   authentication, show advanced settings and enter **Auth Username** and
   **Auth Password**. Keep credentials out of the URL.
4. Test the connection and save. Repeat for each instance you want to use.

If the connection test fails, check the address from Runarr's network,
including the URL base. A redirect to a login page cannot serve API requests.
The Sonarr connection test does not test TVmaze or NZBdav.

## Track media folders

Open **Settings → Media Management → Add Root Folder**. Browse or enter
the full path as Runarr sees it. For containers, mount the directory in
Runarr first. A read-only mount works. You can add several folders without
connecting an app. Each selection saves immediately.

Reload the page to check access and free space again. **Unavailable**
means Runarr could not read the directory. A dash means the free space
is unknown. Zero means the volume is full.

**Remove** stops tracking the selected path after confirmation, even if
the directory is offline. Files stay on disk. Removing the last root returns
all audio cleanup jobs to preview. Adding a root again lets them run in
preview until you explicitly enable cleanup. Temporary loss of access
leaves confirmation unchanged.

For [audio checks](remove-releases-in-non-preferred-languages.html#how-runarr-compares-languages),
add the completed download directory as a root folder.

### Remote Path Mappings

If Sonarr and Runarr see the same files at the same paths, no mapping is
needed. If their paths differ, open **Settings → Media Management → Add
Remote Path Mapping**. Choose the application, enter its directory under
**Remote Path** and select the matching Runarr root under **Local Path**.

| Application | Remote Path | Local Path |
| --- | --- | --- |
| Sonarr TV | `/downloads` | `/mnt/tv` |
| Sonarr Anime | `/downloads` | `/mnt/anime` |

If Sonarr Anime reports `/downloads/Show/episode.mkv`, Runarr reads
`/mnt/anime/Show/episode.mkv`. Each application has its own mappings.
The most specific matching directory wins.

Once an application has mappings, **Audio only** skips downloads with any
unmapped file. Map every directory you use, including paths that stay the
same. Removing the last mapping restores direct paths for that application.
**Title only** ignores mappings.

Adding, changing or removing a mapping returns affected audio jobs to
preview. Review a run before enabling cleanup again. To remove a mapped
root folder, edit or remove its mappings first.

## Run and schedule jobs

Open **Jobs → Add Job**. Choose a job type, enter a name and select at
least one compatible app under **Applications**. Start with one app and a
blank **Interval (minutes)**. Save, then select **Run Now** on the job row.

- A blank interval means **Manual only**. To stop automatic runs, clear the
  interval and save. This does not cancel a run already in progress.
- A positive whole number sets the interval. Entering `60` schedules the
  first run about an hour after saving. Runarr checks due jobs every 30 seconds.
- **Run Now** does not reset a future scheduled time. Runarr prevents a
  second start of the same job while it is waiting or running. Separate job
  definitions can still target the same app.
- After downtime, Runarr advances missed intervals to the next future time.
  It marks unfinished runs **Interrupted**. Check the remote app before
  repeating an action that may already have taken effect.

## Read History

Use **History** on a job row to filter by that job. The main **History**
page shows all jobs. Each run has one row per selected app. Open
**History Details** for the evidence behind that app's result.

| Run result | What to check |
| --- | --- |
| Succeeded | Every app completed its check. A successful run can find nothing or deliberately skip an item. |
| Partial | At least one app has incomplete results, or some apps succeeded and others failed. Inspect each row. |
| Failed | Every selected app failed. Check credentials, connectivity and the reason on each row. |
| Interrupted | Runarr stopped before finishing. Completed app reports remain available. |

Finished runs remain visible for 30 days, including after you edit or delete
the job. If an app has been removed, edit the job and uncheck the missing
selection. A job with no available apps cannot start.

## API

Each job guide includes a JSON example for `POST /api/v1/jobs`. Replace the
sample application IDs with IDs from `GET /api/v1/applications`. Authenticate
with the **Runarr** API key in the `X-Api-Key` header. Use
`Content-Type: application/json` for request bodies.

| Request | Purpose |
| --- | --- |
| `GET /api/v1/rootfolder` | List local root folders and their IDs. |
| `GET /api/v1/remotepathmapping` | List remote paths and their local folders. |
| `POST /api/v1/remotepathmapping` | Add a mapping with `applicationId`, `remotePath` and `rootFolderId`. Use `PUT` or `DELETE` on `/api/v1/remotepathmapping/{id}` to change or remove it. |
| `GET /api/v1/jobs/types` | List available job types and compatible apps on this server. |
| `GET /api/v1/jobs` | List saved jobs. Add `?includeLatestAttempt=false` to omit reports. |
| `PUT /api/v1/jobs/{id}` | Replace a job's settings. Send the full definition, including job-specific options. |
| `POST /api/v1/jobs/{id}/run` | Request a manual run. HTTP 202 means Runarr accepted the request. |
| `GET /api/v1/jobs/history?jobId={id}` | List the job's per-app results, newest first, 20 rows per page. |
| `GET /api/v1/jobs/history/{id}` | Read a report using the History row's `id`. Rows sharing a `runId` belong to one run. |

See the [OpenAPI schema](openapi.json) for request and response formats.
