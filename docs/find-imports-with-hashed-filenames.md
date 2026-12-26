[All jobs](index.html)

# Find imports with hashed filenames

**Sonarr and Radarr · Read-only**

Use this scan when a download finishes but the app cannot work out what to
import. A release can have a descriptive title while every file inside it
has a name like `0123456789abcdef0123456789abcdef.mkv`.

Runarr reports suspicious filenames. It never renames, imports or deletes
files, changes the queue or contacts the download client. It does not need
a mount of the download directory.

[Setup](#run-a-scan) · [Filename rules](#which-files-count) ·
[History](#interpret-the-report) · [API](#api-example)

## Run a scan

1. Connect the [apps you want to scan](index.html#connect-an-app).
2. Open **Jobs → Add Job**. **Find imports with hashed filenames** is the
   default job type.
3. Set **Name** and select one or more **Applications**. Each app gets its
   own report. This job has no additional settings.
4. Leave **Interval (minutes)** blank for a one-time check, or enter a
   positive whole number to repeat it. Save and select **Run Now**.
5. Select **History** on the job row, then open **History Details** for the
   app you want to inspect.

## Which files count

Runarr reads the app's entire queue. It checks completed downloads in
`importPending` or `importBlocked` state. Several queue rows for the same
download ID count as one download. The scan skips active transfers and does not walk your library.

For each eligible download, Runarr asks the app for a manual import preview
with existing files filtered out. It uses the last part of each path and
ignores these extensions, regardless of case.

- Subtitles — `.srt`, `.ass`, `.ssa`, `.sub`, `.idx`
- Artwork — `.jpg`, `.jpeg`, `.png`, `.webp`

After removing the final extension, **every remaining filename** must be
exactly 32, 40 or 64 hexadecimal characters. Valid characters are
`0–9`, `a–f` and `A–F`. Runarr checks the spelling of the name. It does
not read file contents or calculate a checksum.

In the examples below, `HASH` stands for the 32-character name above.

| Files returned by the preview | Result | Why |
| --- | --- | --- |
| `HASH.mkv`, `English.srt`, `poster.jpg` | Flagged | Only the video counts. |
| `HASH.mkv`, `Show.S01E02.mkv` | Checked, no flag | One filename is descriptive. |
| `HASH.mkv.strm` | Checked, no flag | Removing only `.strm` leaves `HASH.mkv`. |
| `HASH.mkv`, `release.nfo` | Checked, no flag | The scan includes `.nfo` files. |
| `poster.jpg` alone or an empty preview | Unchecked | No usable candidates remain. |

## Interpret the report

A report of **8 eligible · 7 checked · 2 flagged · 1 unchecked** means
two of the seven checked downloads matched. Five passed the filename check.
One still needs investigation. **Flagged** is a subset of **checked**.

- **Flagged** — Expand the release to see its reference and filenames.
  Find it in the app's queue and verify the intended movie or episodes
  before using manual import. A hash-like name alone cannot identify the
  contents.
- **Unchecked** — Read the reason beside the release. A missing download
  ID prevents a preview. An empty preview can mean the app filtered out
  existing files. If the preview has missing names or a different download
  ID, inspect the download in the app before retrying.
- **No downloads matched** — The check completed with zero flags and no
  unchecked downloads. Look at **eligible** to distinguish an empty queue
  from a queue of checked downloads with no matches.

An unchecked download makes the app result **Partial**. A failed queue
read prevents a reliable count. If the queue changed during paging or the
same transfer had conflicting import states, let the queue settle and run
the scan again.

If the filenames are readable but identify a different TV show, use the
[wrong-series preview](remove-wrong-series-downloads.html) to investigate.

## API example

Create a manual scan for two saved apps with `POST /api/v1/jobs`.

```json
{
  "name": "Check stalled imports",
  "jobType": "hashedFilenames",
  "applicationIds": [12, 19],
  "intervalMinutes": null
}
```

The [History detail response](index.html#api) includes `counts`, `findings`
and `unchecked`. A queue failure can return a `reason` without counts.
