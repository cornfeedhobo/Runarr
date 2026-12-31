# Research and decisions

## Ownership without a translated title

**Decision** — Keep the existing Sonarr queue and manual import GETs. For Audio only, use series and episode identity to prove which files belong to the transfer.

**Evidence** — In the local Sonarr checkout at `bf5d48c76a6a793b7d2adc540bb11d9c51bcc3cb`, paths relative to its `src/` directory are listed below.

| Source | Finding |
| --- | --- |
| `Sonarr.Api.V3/ManualImport/ManualImportController.cs:25–34` | GET accepts download ID and the existing file filter. |
| `Sonarr.Api.V3/ManualImport/ManualImportResource.cs:19–32,54–71` | Candidate records expose path, size, download ID, series, season and episodes. |
| `Sonarr.Api.V3/Episodes/EpisodeResource.cs:54–63` | Episode ID, series ID, season and episode number are available. |
| `NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:422–453` | Episode and series associations can be absent. |

[Runarr's preview](../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs#L89) currently discards those associations. [Covers](../../src/NzbDrone.Core/Jobs/LocalizedTitleMatcher.cs#L91) compares parsed names and episode markers. Removing that check without replacing the ownership proof could expose unrelated files to a whole-transfer deletion. Retain it for both title modes. Avoid using a filename, Sonarr's release-language guess or a root prefix alone as evidence of audio or ownership.

## Language preferences

**Decision** — Compare the existing profile rules against a set of relevant languages in each evaluation. Check the title language where applicable and every detected audio family where audio is enabled.

**Rationale** — [Current evaluation](../../src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs#L68) checks only the translation language. A Spanish title can carry Japanese audio rewarded by Sonarr. Reuse [the score and language rules](../../src/NzbDrone.Core/Jobs/SonarrLanguagePreference.cs#L39), including Original, negation, exceptions and regional variants. Fetch profile data once per evaluation. One request per track would repeat work and mix observations from different times.

## Confirmation and compatibility

**Decision** — Add an explicit method for new clients and infer only the two historical shapes. Compare normalized selections at [save time](../../src/NzbDrone.Core/Jobs/JobService.cs#L94) and during [dispatch checks](../../src/NzbDrone.Core/Jobs/JobRunner.cs#L216).

**Rationale** — Inferring Audio only from an omitted title list could silently broaden an older client's update. The [editor](../../frontend/src/Jobs/EditJobModal.tsx#L144) clears confirmation on method changes alone. An editor-only fix misses direct API updates.

**Proposed safety policy** — Clear confirmation on affected jobs when the final configured root is deleted. A check on the [next scheduled tick](../../src/NzbDrone.Core/Jobs/JobRunner.cs#L142) can miss removal and re-addition between ticks. Keep a separate way to disable existing jobs already missing roots, including installations upgraded in that state. Temporary mount failures should skip affected transfers without editing job settings.
