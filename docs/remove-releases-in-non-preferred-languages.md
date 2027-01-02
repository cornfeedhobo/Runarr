[All jobs](index.html)

# Remove releases in non-preferred languages

Runarr reviews completed downloads blocked at import in Sonarr's **Activity → Queue**.

> Start with a preview. Once you enable cleanup, the default actions can
> delete files and start another download. **Title only** can remove a
> release that contains audio you want.

[Preview](#preview-your-queue) · [Actions](#choose-the-actions) ·
[Matching rules](#how-runarr-compares-languages) · [History](#read-the-result) ·
[Pending actions](#resolve-a-pending-action) · [API](#api-example)

## Choose a match method

Use **Audio only** to protect preferred audio tracks or **Title only**
to filter by translated series name.

Suppose you select English and Sonarr queues
`El.Tejón.Mecánico.S02E01.The.Missing.Spring.1080p` for *The Clockwork
Badger*. Spanish is the default track. English is the second track.

| Method | Decision |
| --- | --- |
| Audio only | Runarr keeps the download. One English track in any file is enough, even if it's commentary. |
| Title only | The download can qualify for removal. Sonarr lists *El Tejón Mecánico* as a Spanish translation. The English episode title and audio don't count. |

### Set up audio checks

1. Mount the completed download directory read-only in Runarr.
2. Add its local path as a [root folder](index.html#track-media-folders).
   The series library alone usually won't cover downloads.
3. If Sonarr sees a different path, add a [Remote Path Mapping](index.html#remote-path-mappings).
   Once an instance has mappings, map every download path, even those
   that stay the same.

The editor defaults to **Audio only** with a root folder and **Title only**
without one. Adding a root leaves existing jobs unchanged.

### Stream pointers (.strm)

Mount the directory containing the pointers. Each `.strm` file must contain
one HTTP or HTTPS URL in UTF-8 and fit within 8 KiB. Runarr passes the URL
to `ffprobe` through standard input so the download key stays out of the
process list. `ffprobe` opens the stream.

- For a [matching NZBdav client](queue-remove-downloads-from-the-wrong-series.html#verify-removal-with-nzbdav),
  Runarr trusts the configured server's `/view/` path by default.
- For another stream server or a different URL, open **Settings → Apps**,
  edit Sonarr and show advanced settings. Set **Trusted .strm base URL**
  to the prefix in the pointers, such as `https://media.example.org/view/`.
  This overrides the default for that Sonarr instance.
- The scheme, host, port and directory must match. Leave signed query
  parameters in the file. Redirects and embedded usernames or passwords
  prevent cleanup.
- Runarr applies **Settings → General → Proxy** to the stream URL. If
  the host matches a bypass rule, `ffprobe` connects directly. If the
  required proxy fails, Runarr keeps the download.
- For standalone installs, use `ffprobe` with `-/i` and `-max_redirects`.
  Proxied streams also require the `libcurl` protocol. The Runarr image
  includes a compatible build.

Before upgrading, clear **Confirm enabled** on existing **Audio only**
jobs. Preview them again after the upgrade. The next confirmed run can
remove downloads that older versions kept because they contained pointers.

## Preview your queue

1. [Connect Sonarr](index.html#connect-an-app). Open **Jobs → Add Job**,
   choose **Remove releases in non-preferred languages** and select one instance.
2. Choose a method. Select at least one language under **Keep audio languages**
   or **Keep title languages**. Review the [cleanup actions](#choose-the-actions).
3. Leave **Interval (minutes)** blank and **Confirm enabled** unchecked.
   Save and select **Run Now**.
4. Open **History → History Details** for the instance. Expand eligible
   downloads to review the language, quality profile and affected episodes.
5. To apply the actions, reopen the job, select **Confirm enabled**, save
   and select **Run Now**.

Once enabled, manual and scheduled runs act on the current queue without
another prompt.
Clear the interval to stop scheduling. Clear **Confirm enabled** to
[return to preview](#when-jobs-return-to-preview). Neither change recalls
a request already sent.

## Choose the actions

Preview tests your removal and blocklist choices together. If either
cannot run, Runarr skips both.

| Removal Method | What Runarr asks Sonarr to do |
| --- | --- |
| Remove from Download Client (default) | Remove the download from the client, which may delete the files. |
| Change Category | Move the download to the client's [post-import category](queue-remove-downloads-from-the-wrong-series.html#removal-method). The client must have one configured. |
| Ignore Download | Stop processing the download and leave it in the client. |

| Blocklist Release | What Runarr asks Sonarr to do |
| --- | --- |
| Blocklist and Search (default) | Block the release and search for a replacement. A new download is not guaranteed. |
| Blocklist Only | Block the release without starting a search. |
| Do not Blocklist | Skip blocklisting and searching. Sonarr can grab the release again. |

Both blocklist options require exactly one matching grab per queued episode
in Sonarr's history, with the same series and release title. **Blocklist and
Search** also requires automatic redownloads. If interactive redownloads
are off, every grab must come from `Rss` or `AutomaticSearch`.

## How Runarr compares languages

Both methods use the same Sonarr data to match files to episodes.

- Runarr groups queue rows across all pages by client and download ID.
  A missing ID or one shared by different clients prevents cleanup.
  Every row must show `completed` and `importBlocked` and agree on series,
  release, size, category and output path.
- The manual import preview for that ID lists files, including existing
  matches. They must all sit under the release's output path, separate
  from other downloads and library folders.
- Sonarr's episode list must agree with the queue on episode IDs,
  seasons and episode numbers.

### Audio tags and track titles

Sonarr must link each file to the same download and series and to exactly
one queued episode. A missing, duplicate or multi-episode file protects
the whole pack. Filenames need no episode markers.

Runarr maps each path to a local file under a root folder. It reads
track labels with `ffprobe` and cannot detect mislabeled speech.
To inspect a local media file, run this command in Runarr's environment.

```sh
ffprobe -v quiet -protocol_whitelist file \
  -format_whitelist matroska,webm,mov,mp4,m4a,3gp,3g2,mj2,avi,mpegts \
  -select_streams a -show_entries stream=index:stream_tags=language,title \
  -of json -i "/downloads/El.Tejón.Mecánico.S02E01.mkv"
```

For each audio stream, Runarr maps the labels to a Sonarr language ID.
For example, `English`, `en` and `eng` all map to `1`.

- For `tags.language`, Runarr tries the full tag, then the prefix before
  `-`. It recognizes `es-MX` and `es-419` as Spanish (Latino) and `pt-BR`
  as Portuguese (Brazil).
- For `tags.title`, Runarr matches whole words against English and native
  language names and ISO codes. Two-letter codes in longer titles must
  be uppercase. `NotEnglish` doesn't match `English`.
- A missing, blank or `und` tag lets the title decide. Runarr treats
  the language as unknown if it can't identify one, the tag is invalid
  or the labels conflict (for example, `eng` and `Spanish`).

Every file must have audio. Every track must resolve to a known language
outside **Keep audio languages**. A missing file, symlink, unmapped path,
untrusted stream or failed probe keeps the whole download.

### Translated series titles

- Runarr takes the name before a single marker such as `S02` or `S02E01`
  in the queue title. It normalizes both that name and Sonarr's translations
  with Unicode NFKC, converts to uppercase and replaces runs of separators
  with a space. Accents and digits still count.
- The full name must match a translation of the queued series in Sonarr.
  All matching translations must identify one known language ID outside
  **Keep title languages**. An alias alone cannot qualify.
- Runarr keeps the usual and original names, translations in the original
  language family and titles shared with another series, including aliases.
  An unknown original language also prevents removal. Ignoring a trailing
  year from 1900 through 2099 can rule out a match, never create one.
- Each candidate filename must repeat the series name and identify one
  queued episode in the same season. Missing or extra episodes protect
  the pack. A `.strm` file can qualify because this method reads no audio.

### Quality profile protection

Both methods respect the series' Sonarr quality profile. If a custom
format rewards a detected language or penalizes its absence, Runarr keeps
the download. **History Details** names the language and format.

- Runarr reads `LanguageSpecification` rules with nonzero scores.
  **Original** (`-2`) means the series' original language. One protecting
  rule is enough, regardless of the format's other conditions.
- If **Negate** and **Except language** are both on or both off, a positive
  score protects the language. If only one is on, a negative score does.
- Profile rules and audio selections group Spanish (`3`, `34`) and
  Portuguese (`18`, `33`) by family. Title selections use exact IDs.
  To keep Spanish and Spanish (Latino) titles, select both.

## Permissions and verification

The connection test only calls `GET /api/v3/system/status`. The job needs
these additional routes under `/api/v3/`.

| Operation | Purpose |
| --- | --- |
| GET `queue`, `series`, `rootfolder` | Group downloads, identify series and protect library paths. |
| GET `episode`, `manualimport`, `qualityprofile`, `customformat` | Match files to episodes and read language preferences. |
| GET `history?downloadId=…` | Read every page for either blocklist option. |
| GET `config/downloadclient` | Read redownload settings for Blocklist and Search. |
| DELETE `queue/{id}` | Apply both choices in one request per eligible download on confirmed runs. |

Before marking a download eligible, Runarr repeats the decision with
fresh queue, library and import data.

- Changes to the job, connection, files, pointer contents, profile rules
  or the sequence of language IDs in any file stop the action.
- If the client name matches a configured [NZBdav verifier](queue-remove-downloads-from-the-wrong-series.html#verify-removal-with-nzbdav)
  exactly, the download must be absent from the active queue. Its completed
  history entry must match the ID, name, size and category when available.
- Without a verifier for that client, Sonarr can still remove the download,
  but the downloader result stays **Unknown**.

Runarr never writes directly to the client or sends a separate search command.

## Read the result

A preview can show **2 eligible** and **2 kept** for the same two downloads.
Both passed every rule. Preview sends zero cleanup requests.

- **Evaluated** counts completed language decisions. **Title matches**
  counts qualifying translations before the remaining checks.
- **Attempted** counts requests sent, including rejections and lost replies.
- **Cleared from queue** means the transfer left Sonarr after Ignore Download
  or Change Category. **Removed** also requires absence from NZBdav's queue
  and history. Neither proves that files disappeared from disk.
- **Failed** can mean a lookup failed, Sonarr rejected the request or the
  transfer remained after acceptance. For **Not evaluated**, look for a
  shared request failure and HTTP status. Other instances run independently.
- **Unconfirmed** means the outcome is uncertain. A lost reply can leave
  the replacement search status unknown even if the transfer disappeared.

## Resolve a pending action

A timeout, rejection or interruption can leave a request pending. Both
cleanup jobs remember it across restarts, job deletion and History expiry.
Runarr won't resend it or clear it during preview.

1. Pause scheduling. Use the download ID to inspect the original Sonarr
   queue, blocklist and grab history, plus the downloader's queue and history.
   Resolve any remaining entries there.
2. Restore access to the original Sonarr instance and, for client removal
   with NZBdav, the original verifier.
3. Review a fresh preview before enabling cleanup. The confirmed run can
   act on other eligible downloads. It clears the pending action only
   after it establishes that the transfer is absent from Sonarr and,
   when required, NZBdav.

## When jobs return to preview

- Changing the method, selected languages or applicable path mappings
  clears confirmation. Reordering languages leaves it unchanged.
- Removing the last root disables audio runs and clears confirmation.
  Adding a root restores preview. A temporary outage leaves confirmation
  unchanged.
- On upgrade, combined jobs switch to **Audio only** and lose title
  protection. Old title removal lists become keep lists of all other
  languages. If the old list removed everything, Runarr keeps everything.

## API example

Find `removeLocalizedReleases` in `GET /api/v1/jobs/types`. Its
`titleLanguages` catalog supplies IDs for both methods. Replace `12` with
your Sonarr application ID and send this preview to `POST /api/v1/jobs`.

```json
{
  "name": "Keep English audio",
  "jobType": "removeLocalizedReleases",
  "applicationIds": [12],
  "intervalMinutes": null,
  "cleanupOptions": {
    "matchMethod": "audioOnly",
    "keepAudioLanguages": [1],
    "confirmEnabled": false,
    "removalMethod": "removeFromClient",
    "blocklistMethod": "blocklistAndSearch"
  }
}
```

- Send one nonempty list of unique supported IDs. Use `keepAudioLanguages`
  with `audioOnly` and a configured root, or `keepTitleLanguages` with `titleOnly`.
- The API defaults to `titleOnly`, preview, `removeFromClient` and
  `doNotBlocklist`. Set `blocklistAndSearch` to match the editor.
- The legacy field `cleanupOptions.titleLanguages` lists languages to remove.
  Runarr rejects requests with both title fields or no languages left to keep.
- A `PUT` that changes the method or languages saves a preview even with
  `confirmEnabled: true`. Review it, then enable cleanup in a second `PUT`
  with the same selections.

See [Jobs API routes](index.html#api) and the [OpenAPI schema](openapi.json).
