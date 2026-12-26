# Research for removing wrong-series downloads

## How can Runarr tell the shows apart?

**Decision** — Compare the release and every unfiltered Sonarr preview filename against the intended series in Sonarr and independent TVmaze listings. Require positive evidence for one other TVDB series. Keep a download whenever the intended show still fits.

**Rationale** — On December 26, all 35 downloads shared the ID warning. The two read-only previews returned 191-byte `.mkv.strm` files. Their names retained the actual episode titles while the attached Sonarr episode objects said “Contagion” and “The Big Sleep”. The existing [scan reader](../../src/NzbDrone.Core/Jobs/ArrQueueReader.cs) filters existing files and groups solely by download ID. Reuse its paging and HTTP checks, but request [all preview candidates](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/ManualImport/ManualImportController.cs) and compare the names independently. A small stream pointer is valid metadata. Its length cannot establish the transfer size.

| Release evidence | Intended TVDB series | Verified alternative TVDB series | TVmaze show / episode |
| --- | --- | --- | --- |
| Star Trek S02E11, Friday's Child | 71470, The Next Generation | 77526, Star Trek | 490 / [44416](https://www.tvmaze.com/episodes/44416/star-trek-2x11-fridays-child) |
| Total Drama Island S01E03, Drown Town Abbey | 83294, Total Drama | 433558, Total Drama Island (2023) | 68076 / [2524911](https://www.tvmaze.com/episodes/2524911/total-drama-island-1x03-drown-town-abbey) |

Both public episode records were checked with embedded show identities. Use the IDs only in fixtures. The original Star Trek was absent from this Sonarr library. Sonarr's [series lookup](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Series/SeriesLookupController.cs) alone does not supply a remote episode listing. The [TVmaze API](https://www.tvmaze.com/api) supports search, aliases, episodes and external IDs without new operator credentials. Its ranked search can omit shows. Always consult the intended series independently. Restrict acceptance to exact, corroborated matches among returned results. Disclose the external title lookup, throttle calls and credit TVmaze in History.

**Alternatives considered** — Deleting on the shared warning would discard 33 other transfers. Filename distance, a single top search result, episode number alone and a hardcoded show list fail on translations, remakes or reordered episodes. A video probe cannot identify a work reliably from these pointers.

## Which system should perform removal?

**Decision** — Send one explicit queue deletion through Sonarr after a fresh identity, contents and path check. Read both sides afterward. No direct downloader writes.

**Rationale** — The [queue controller](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Queue/QueueController.cs#L309-L368) takes a queue row ID, finds the tracked download by download ID, calls the client with data deletion enabled and stops tracking. One row can remove a whole pack. Reject collisions across clients. The [SAB implementation](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Download/Clients/Sabnzbd/Sabnzbd.cs#L179-L195) can [delete a directory recursively](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Download/DownloadClientBase.cs#L106-L129) before the history call finishes. A timeout or error can follow a real change. Neither an HTTP success nor disappearance in Sonarr proves downloader removal.

**Alternatives considered** — Bulk removal loses per-transfer attribution. Two independent deletes create a second destructive attempt. Sonarr offers no atomic compare-and-delete. The final reread narrows the race with another actor. It cannot eliminate that race or detect remote filesystem aliases invisible in metadata.

## What can verify the downloader independently?

**Decision** — Add an optional NZBdav connection for read-only verification to each saved Sonarr application's advanced settings. Bind it by client name and validate the exact transfer before and after. Without a corresponding verifier, Sonarr can still perform the requested removal for an unambiguous client, but downloader status stays unknown and the result is Partial. A configured verifier that fails or contradicts the precheck prevents deletion.

**Rationale** — Runarr currently stores only [Sonarr credentials](../../src/NzbDrone.Core/Applications/Sonarr/SonarrSettings.cs). Sonarr [masks secrets](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Http/ClientSchema/SchemaBuilder.cs) and exposes a client name on [queue rows](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Queue/QueueResource.cs). NZBdav accepts an [API key header](https://github.com/nzbdav-dev/nzbdav/blob/main/backend/Extensions/HttpContextExtensions.cs) and exposes [filtered history](https://github.com/nzbdav-dev/nzbdav/tree/main/backend/Api/SabControllers/GetHistory) and [active transfers](https://github.com/nzbdav-dev/nzbdav/tree/main/backend/Api/SabControllers/GetQueue). The actual server's credentials and removal behavior were not tested. Independent confirmation means absence of the previously identified entry, not proof of physical erasure.

**Alternatives considered** — Reusing a Sonarr key, inferring destinations from queue text or relying on an unfiltered first page risks disclosure or false success. Other client protocols can use Sonarr's removal path with explicit uncertainty. No general downloader management subsystem is needed.

## Where do execution and evidence belong?

**Decision** — Use the existing per-app handler, a pure matcher, and optional cleanup evidence in each app's existing JSON. Keep reads and writes sequential per app. Use the existing HTTP client's host rate limiter for TVmaze. Keep input and caches local to the invocation.

**Rationale** — [JobService](../../src/NzbDrone.Core/Jobs/JobService.cs) discovers job types and enforces compatible targets. [JobRunner](../../src/NzbDrone.Core/Jobs/JobRunner.cs) already handles scheduling, duplicate starts for one definition, checkpoints, isolation and aggregate states. Its per-app result logic currently assumes scan counts. Extend that decision for cleanup. [History](../../src/NzbDrone.Core/Jobs/JobHistoryRepository.cs) needs the new evidence in both details and latest results.

**Alternatives considered** — The coordinated search handler assumes search settings and submission recovery. A new schedule, database table or retry ledger would duplicate existing behavior. History checkpoints cover finished apps only. An interrupted app must warn that remote changes may already have occurred.
