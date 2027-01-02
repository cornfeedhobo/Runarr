[All jobs](index.html)

# Queue - remove downloads from the wrong series

**Sonarr only · Preview by default**

Use this job when Sonarr has a completed download blocked at import and
the filenames suggest a different series. Runarr compares the release and
filenames with episode listings. It cannot verify the contents of the video.

> **Remove from Download Client can permanently delete downloaded files.**
> One action can affect an entire season pack. Leave **Confirm enabled**
> unchecked until you have reviewed a preview for each selected app.

[Preview](#preview-first) · [Removal Method](#removal-method) ·
[Blocklist Release](#blocklist-release) · [Matching rules](#how-a-transfer-qualifies) ·
[NZBdav](#verify-removal-with-nzbdav) · [History](#interpret-history) ·
[API](#api-example)

## Preview first

1. [Connect Sonarr](index.html#connect-an-app). If you use NZBdav, configure
   [downloader verification](#verify-removal-with-nzbdav) before the preview.
2. Open **Jobs → Add Job** and choose **Queue - remove downloads from the wrong series**.
   Give it a **Name** and select one Sonarr instance under **Applications**.
3. Leave **Interval (minutes)** blank. Choose the **Removal Method** and
   **Blocklist Release** settings you want to evaluate. Leave
   **Confirm enabled** unchecked.
4. Save and select **Run Now**. The Jobs row shows **Preview only**.
5. Open **History → History Details** for the run. Expand each candidate.
   Compare the download reference, client, expected series, matched series
   and episode titles with Sonarr's queue.

**Preview only · 2 eligible** and **35 kept** can both be correct. Two
transfers passed the checks. All 35 stayed in place because this was a
preview. The two eligible transfers show **Matched another series. No changes were made in preview mode.** Both systems show **Not attempted**
for the action. Preview still makes read requests, including metadata
lookups and applicable NZBdav checks.

## Apply the actions

Edit the job, check **Confirm enabled** and save. This is a persistent
setting for **both manual and scheduled runs**. There is no per-transfer
confirmation prompt. Saving alone sends no cleanup request.

Select **Run Now** for a manual cleanup. To repeat automatically, set a
positive interval in minutes. Each run evaluates the current queue from
scratch. New eligible downloads can be affected even if they were absent
from your last preview.

To return to preview, clear **Confirm enabled** and save. Clear the
interval as well to stop scheduled previews. Runarr checks the saved
settings again before dispatch. Changing settings cannot recall an action
Sonarr has already received.

### Removal Method

| Choice | What Runarr asks Sonarr to do |
| --- | --- |
| **Remove from Download Client** (default) | Remove the transfer from Sonarr and the downloader, including downloaded files the client deletes during removal. |
| **Change Category** | Move the download to the post-import category configured for that download client in Sonarr. Leave the download in the client. |
| **Ignore Download** | Stop processing the download in Sonarr. Leave it in the downloader without requesting a category change. |

For **Change Category**, open the relevant download client in Sonarr's
**Settings → Download Clients**. If that client supports a post-import
category, Sonarr uses the value saved there. For example, it might move a
transfer from `tv` to `tv-imported`. Runarr has no replacement category
field. If Sonarr reports that the client has no post-import category,
Runarr skips the whole transfer, including any blocklist action. It never
falls back to deleting the download.

### Blocklist Release

This choice applies alongside the removal method. It controls how Sonarr
handles the release in future searches.

| Choice | What Sonarr is asked to do |
| --- | --- |
| **Do not Blocklist** (default) | Take the selected removal action without blocking the release or requesting a replacement. The same release can be grabbed again. |
| **Blocklist and Search** | Block the release and search for a replacement. This can start another download. |
| **Blocklist Only** | Block the release without immediately searching for a replacement. |

For example, **Ignore Download** with **Blocklist Only** asks Sonarr to
clear the item and avoid the release in future automatic searches while
leaving the downloader's files in place. Check Sonarr for the blocklist
entry or replacement search. Runarr records the requested options and the
observed queue state.

## How a transfer qualifies

Runarr checks each selected Sonarr instance separately. It uses one result
per transfer even when several queue rows refer to it.

1. **Read the entire queue.** Runarr groups rows by client and download ID
   across pages. Every member must be completed and blocked at import.
   A missing identity, the same ID on different clients, an active member
   or conflicting targets protect the whole transfer.
2. **Check the output.** Runarr requests Sonarr's manual import preview,
   including existing matches. It checks that the output belongs to the
   release, contains the preview files and does not overlap library roots,
   series folders or other known downloads.
3. **Read the filenames.** A single release and its preview file must agree
   on show, season, episode number and title. A season pack can supply just
   the show and season if each queued episode has a distinct matching file.
   A missing, extra, combined or unreadable member protects the whole pack.
4. **Check the expected show.** Runarr compares the episode title against
   all seasons in Sonarr. A title that fits a different ordering or a
   segment of a combined episode can explain the mismatch. Runarr keeps it.
5. **Identify one other show.** Runarr requires a matching TVmaze show name
   or alias, a different TVDB series ID, and matching season numbers,
   episode numbers and titles for every member. It ignores case, spacing
   and punctuation. Conflicting local listings or ambiguous matches prevent
   action.
6. **Recheck before acting.** Runarr rereads the queue, settings and
   previews. It compares file names, sizes and paths, repeats the match
   with cached TVmaze data and checks any matching NZBdav connection. A change cancels the action for that
   transfer. An enabled run sends one queue request through Sonarr.

The last queue check and Sonarr's action are separate operations. Another
actor can still change the transfer between them. Runarr cannot detect
remote symlinks or filesystem aliases from path strings alone.

### Example decisions

| Sonarr expects | Evidence in the download | Decision |
| --- | --- | --- |
| Star Trek: The Next Generation, S02E11, *Contagion* | `Star.Trek.S02E11.Fridays.Child.1080p.mkv.strm` matches [Friday's Child](https://www.tvmaze.com/episodes/44416/star-trek-2x11-fridays-child) from the original series. | Eligible if the other checks pass, even when the original series is absent from Sonarr. |
| Total Drama (2007), S01E03, *The Big Sleep* | The filename identifies [Drown Town Abbey](https://www.tvmaze.com/episodes/2524911/total-drama-island-1x03-drown-town-abbey) from Total Drama Island (2023). | Eligible if the other checks pass. An existing copy of *The Big Sleep* has no bearing on the match. |
| Cowboy Bebop | A release uses a different show name and episode number, but its episode title appears elsewhere in the expected series. | Kept. The alternate ordering could explain the difference. |
| Any series | A filename contains only a hash or lacks an episode title. | Kept. For hash filenames, use [Queue - remove downloads with hash filenames](queue-remove-downloads-with-hash-filenames.html). |

### Metadata and network access

Runarr uses Sonarr for local series and episode data. **TVmaze is currently
required to confirm a different series**, including when both series are
in Sonarr. Runarr sends the parsed show name to `api.tvmaze.com` over
HTTPS and uses numeric show IDs for alias and episode requests. It does
not send full release names, download paths or app credentials to TVmaze.

TVDB IDs distinguish shows. Runarr has no separate TVDB or TMDB lookup
fallback for this job. No TVmaze key is needed. Runarr caches lookups
within an app run and respects rate limits. A successful lookup with no
unique match keeps the item. A failed lookup leaves it untouched and
marks the app result **Partial**.

Episode listings come from [TVmaze](https://www.tvmaze.com/) under its
[CC BY-SA terms](https://www.tvmaze.com/api#licensing). Runarr normalizes
titles for comparison.

## Verify removal with NZBdav

In Runarr, open **Settings → Apps**, edit the Sonarr connection and show
advanced settings. Set all three fields together, or leave all three blank.
Each Sonarr connection can verify one named NZBdav client.

| Field | Value |
| --- | --- |
| **NZBdav client name** | Copy the downloader's exact name from Sonarr, including case and spaces. |
| **NZBdav server** | The NZBdav base URL reachable from Runarr, including any URL base, for example `https://downloads.example.org/nzbdav`. Runarr adds `/api`. |
| **NZBdav API key** | The key for that NZBdav instance. Re-enter it when changing the client name or server. |

Runarr only reads NZBdav. The normal Sonarr connection test does not
validate this key. Preview a qualifying transfer to exercise the check.

- **Matching client** — Before acting, Runarr looks for the completed
  transfer in NZBdav history and checks that it is absent from the active
  queue. It compares the transfer ID, name, byte count and category when
  available. A small `.strm` file can point to a much larger transfer.
  Runarr uses the transfer size for this check.
- **Contradictory or unreadable result** — Runarr skips the action. A
  conflicting entry is kept. A failed read counts as a failure.
- **No matching client** — An enabled job can still request removal through
  Sonarr. This includes a misspelled client name. With **Remove from Download Client**, the downloader result stays **Unknown** and the app
  result is **Partial**. A configured client name does not restrict which
  transfers the job processes.

## Interpret History

Open **History Details** for each app. Check the evaluation count before
deciding that nothing matched. **Evaluated** counts transfers for which
Runarr reached a decision about the series. Transfers skipped before
matching, such as mixed packs or unsafe outputs, can be **Kept** without
being evaluated. **Attempted** counts cleanup requests, including requests
that failed or lost their response. Preview runs never attempt cleanup.

For example, a failed shared request can produce this report.

> **Evaluation failed for this app.** Sonarr GET /api/v3/rootfolder · HTTP 403
> Forbidden. Check API permissions and network policies.
>
> 0 of 35 transfers evaluated. No cleanup actions were attempted.

Here the queue was readable, but Runarr could not check the library
boundaries. The 35 transfers share one failure. Check that Runarr can read
the named route, then repeat the preview. If the initial queue request
itself failed, the total is unknown. A successful empty queue reports zero
transfers.

A failure that affects just one transfer appears beside that transfer.
For example, a timeout on `TVmaze GET /search/shows` leaves the affected
transfer in place. Check DNS and HTTPS access from Runarr to
`api.tvmaze.com`. Older reports retain their original results and cannot
recover an endpoint or HTTP status that was never recorded.

| Outcome | What to check |
| --- | --- |
| Removed | The transfer disappeared from Sonarr and from NZBdav's queue and history. This verifies the entries. Runarr does not inspect physical file deletion. |
| Cleared from queue | Sonarr accepted Ignore Download or Change Category and the transfer left its queue. Check the client for a requested category change. |
| Kept | Expand the item for the preview result, conflicting evidence, unsafe output, unsupported category or changed transfer. No action was sent. |
| Not evaluated | An app-wide failure stopped evaluation. Check the request shown above the list. |
| Failed | Check the reason and both system states. A lookup may have failed before dispatch, Sonarr may have rejected the request, or an entry may still be present. |
| Unconfirmed | Runarr could not establish the final outcome. Compare Sonarr's queue with the downloader's active queue and history using the transfer reference. |

If the first queue read fails, Runarr makes no changes on that instance.
If a later full queue read fails, Runarr stops further writes there.
Actions already sent may have taken effect. Other selected instances can
still run.

After an accepted action, Runarr can recheck a remaining entry once after
two seconds. It does not repeat the removal request for that transfer in
the same run. After **Unconfirmed** or **Interrupted**, check both systems.
Runarr remembers unresolved requests across restarts and shares this
protection with **Remove releases in non-preferred languages**.
See [Resolve a pending action](remove-releases-in-non-preferred-languages.html#resolve-a-pending-action).

## API example

Create a manual, preview-only job with `POST /api/v1/jobs`.

```json
{
  "name": "Review blocked TV downloads",
  "jobType": "removeWrongSeriesDownloads",
  "applicationIds": [12],
  "intervalMinutes": null,
  "cleanupOptions": {
    "confirmEnabled": false,
    "removalMethod": "removeFromClient",
    "blocklistMethod": "doNotBlocklist"
  }
}
```

Use `removeFromClient`, `changeCategory` or `ignore` for `removalMethod`.
Use `doNotBlocklist`, `blocklistAndSearch` or `blocklistOnly` for
`blocklistMethod`. Omitting `cleanupOptions` defaults to preview.

The [History detail response](index.html#api) stores the settings used for
that run in `cleanup.options`. Inspect `cleanup.items` for each transfer's
`reason`, `sonarr` and `downloader` states. Editing the job leaves older
reports unchanged. The `cleanup.failure` object describes a shared failure.
Individual failures appear under `cleanup.items[].failure` or
`cleanup.items[].verificationFailure` for a failed downloader recheck.
Each includes a reason, a fixed endpoint label when known and an HTTP
status code when available.
