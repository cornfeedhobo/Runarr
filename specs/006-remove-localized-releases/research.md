# Research for removing localized releases

## What did the Rocko test establish?

**Decision** — Match a series prefix to one selected translation of the intended series. Build a separate index of all names in that Sonarr library for collision checks. Use the exact [matching rules](contracts/remotes.md#title-decision) for both preview and cleanup.

**Rationale** — The earlier read-only comparison of HD Balanced result 480 against 129 library series found 29 Spanish Rocko titles, one shared title and 19 others. A translation-only comparison also picked up “Drown Town Abbey”. The original *Total Drama* lists *Total Drama Island* as a Spanish translation, while *Total Drama Island (2023)* owns the same yearless name. Episode language is independent. “I Have No Son” still has a Spanish series prefix. The operator identified Spanish audio in the sample. This classifier establishes neither the spoken language nor 29 safe deletions.

Sonarr's [series list](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Series/SeriesController.cs#L99-L125) includes both aliases and translations. Its [series resource](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Series/SeriesResource.cs#L15-L75) distinguishes original language from display language and the obsolete language profile. The candidate comes from the release name. File names, membership and paths can veto it.

**Alternatives considered** — The existing [wrong-series matcher](../../src/NzbDrone.Core/Jobs/WrongSeriesMatcher.cs) requires episode title evidence and removes punctuation boundaries. That would miss paired segments and can merge distinct names. Reuse transfer safety, keep the matcher separate. Audio probes, TVmaze, machine translation and inferred episode ordering add no evidence of a Sonarr translation.

## Which languages can an operator select?

**Decision** — Publish one Runarr catalog of concrete Sonarr language IDs and names through the localized job descriptor. Snapshot the positive entries in [Sonarr's language list](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Languages/Language.cs#L68-L122) at implementation, currently 1–53. Reject unknown IDs and sentinels. Use integers consistently in the editor, validation and matching. Preserve separate choices for Spanish (3) and Spanish (Latino) (34), and Portuguese (18) and Portuguese (Brazil) (33).

**Rationale** — The [translation resource](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Series/SeriesTranslationResource.cs#L7-L27) carries a language identity. A selected regional variant must match exactly. An original language or protecting preference in the same family is grounds to keep a transfer. Ambiguous catalog entries never broaden a selection.

**Alternatives considered** — UI locales, text inputs and the obsolete language profile are unreliable identifiers. Fetching languages on each edit would make saved jobs depend on every remote being online.

## What counts as an explicit Sonarr preference?

**Decision** — Join the assigned [quality profile's scores](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Profiles/Quality/QualityProfileResource.cs#L36-L38) to [structured custom formats](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/CustomFormats/CustomFormatSpecificationSchema.cs#L20-L30). Look for positive incentives for the matched language or penalties for its absence. Treat unresolved relevant rules as a reason to keep. The [preference table](contracts/remotes.md#profile-decision) specifies signs, exceptions and missing evidence.

**Rationale** — [LanguageSpecification](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/CustomFormats/Specifications/LanguageSpecification.cs#L32-L65) can test either presence of a specific language or presence of any other language. Negation reverses each predicate. [Required conditions](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/CustomFormats/SpecificationMatchesGroup.cs) constrain a format match. They do not independently require that language throughout a profile. The recorded HD Balanced example scores a format with negated English and Original conditions at −999999. For English-original Rocko, neither names Spanish. This profile alone does not protect Spanish. Re-read the current profile before every action.

**Alternatives considered** — Format names, arbitrary release-name regular expressions and minimum total scores cannot establish a language preference. Only structured language rules are supported. Do not evaluate remote patterns against user content or try to estimate a download's score from its translated title.

## How does a removal request trigger a search?

**Decision** — Use the same single Sonarr queue operation as [wrong-series cleanup](../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs). For this new job, validate grabbed history before either blocklisting mode and check automatic redownload settings for **Blocklist and Search**. Skip when Sonarr cannot honor the selected action. Never submit a second search command.

**Rationale** — [QueueController](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Queue/QueueController.cs#L309-L367) resolves a row to a whole tracked download. It can remove client data before marking the release failed. [FailedDownloadService](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Download/FailedDownloadService.cs#L64-L74) throws for missing grabs and [derives distinct episode IDs](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Download/FailedDownloadService.cs#L121-L153) from grab history. The [history filter](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/History/HistoryController.cs#L57-L84) allows a per-download check. History data can include [download URLs](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/History/HistoryService.cs#L152-L164). Retain only the fields listed in the contract.

[RedownloadFailedDownloadService](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/Download/RedownloadFailedDownloadService.cs#L29-L81) respects the [automatic and interactive redownload settings](https://github.com/Sonarr/Sonarr/blob/develop/src/Sonarr.Api.V3/Config/DownloadClientConfigResource.cs#L7-L23). It can choose a season search when the affected episodes cover a whole season. Report a requested replacement only. Neither successful removal nor command acceptance proves a new grab.

**Alternatives considered** — A separate search duplicates Sonarr's native handling. A bulk delete loses per-transfer checks and outcomes. Deleting first and then checking history risks losing the downloaded files without the requested follow-up.

## What survives an interrupted run?

**Decision** — Share the existing cleanup dispatch critical section and add a narrow durable claim per unresolved transfer. See [claim lifecycle](data-model.md#dispatch-claims). Keep evidence in existing job history. Preserve both jobs' separate matchers, permissions and defaults.

**Rationale** — [JobRunner](../../src/NzbDrone.Core/Jobs/JobRunner.cs) tracks attempts within one run. The current semaphore only serializes live sends. [JobRepository](../../src/NzbDrone.Core/Jobs/JobRepository.cs) checkpoints per application and may discard interrupted evidence. [History expires after 30 days](../../src/NzbDrone.Core/Jobs/JobRun.cs). None closes the crash window between sending a destructive request and recording its result. A committed reservation before sending can survive that window. If the process dies before sending, the conservative outcome is a manual review.

**Alternatives considered** — A timeout, age limit or scheduled retry cannot prove the remote operation failed. Keeping a transaction open through HTTP still loses the reservation on a crash. The Sonarr operation offers no conditional delete by transfer fingerprint. Final reads narrow the race with other actors but cannot eliminate it.
