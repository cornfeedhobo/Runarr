# Implementation plan for language preferences

**Branch** — `main` · **Spec Kit** — `008-language-preferences` · **Date** — 2026-12-27 · [Scope](spec.md)

## Summary

Fix confirmation and profile protection before enabling **Audio only**. Keep **Title only** and **Title + audio check** on their existing title matcher. The release remains the unit of cleanup. A single wanted non-default track protects every file in the transfer.

## Implementation order

| Step | Change | Completion check |
| --- | --- | --- |
| 1 | Fix missing-root saves and confirmation resets | A saved job can return to preview with zero roots. Editing either language set cannot carry confirmation into a broader rule. |
| 2 | Apply Sonarr preferences to detected tracks | Japanese audio protected by the profile survives even when the match was a Spanish title and the operator selected English to keep. |
| 3 | Add Audio only behind the same safety checks | An English-titled Spanish-only release can qualify. A secondary English track or incomplete episode ownership vetoes removal. |
| 4 | Complete the editor, history, documentation and regression checks | All methods round-trip and reports explain the actual decision. Legacy and wrong-series fixtures pass. |

### 1. Make preview a reliable way to stop cleanup

- Start with failing save, schedule and browser cases. In [JobService](../../src/NzbDrone.Core/Jobs/JobService.cs#L94), validate normalized settings against the stored job before mutating it. Permit the narrow missing-root save in the [contract](contracts/jobs.md). Apply confirmation resets to UI and API updates. Include the effective method in [SameSettings](../../src/NzbDrone.Core/Jobs/Job.cs#L30). Extend [JobsFixture](../../src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs#L119) to save its changed set in preview before confirming.
- In [EditJobModal](../../frontend/src/Jobs/EditJobModal.tsx#L144), compare the draft with saved options supplied by [Jobs](../../frontend/src/Jobs/Jobs.tsx). Clear the checkbox on either picker change. Keep the missing-root warning and permit disabling confirmation. Preserve [manual and scheduled gates](../../src/NzbDrone.Core/Jobs/JobRunner.cs#L142).
- **Proposed additional safeguard** — When deleting the final root, warn that affected audio jobs will return to preview. Coordinate [root deletion](../../src/NzbDrone.Core/RootFolders/RootFolderRepository.cs#L16) and updating affected job options in one transaction. Serialize against concurrent root changes and confirmation writes on both databases. Use typed option serialization, increment revisions, preserve the [runner's state-only checkpoints](../../src/NzbDrone.Core/Jobs/JobRepository.cs#L96) and publish job changes after commit. Roll back both changes on conflict. Keep already-sent operations and pending claims intact. This policy applies only to deliberate removal of the last root.

### 2. Use all relevant languages for profile checks

- Extend [Preference](../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs#L100) and [SonarrLanguagePreference.Check](../../src/NzbDrone.Core/Jobs/SonarrLanguagePreference.cs#L39) to evaluate a set. Title only uses the matched language. Combined uses the union of that language and detected tracks. Audio only uses detected tracks. Retain all existing rule validation and the original-language lookup. Report which language and format protected the transfer.
- Reuse [AudioTrackProbe](../../src/NzbDrone.Core/Jobs/AudioTrackProbe.cs#L76). Keep all tracks regardless of position or default flag. Treat uncertain evidence as a reason to keep. Fetch each profile and custom format catalog once per evaluation, then re-read before dispatch. Compare the complete decision, profile and per-file evidence by value.

### 3. Prove ownership independently of the title

- Add the [mode contract](data-model.md) to embedded cleanup settings. Keep the existing job ID. In [SonarrCleanup](../../src/NzbDrone.Core/Jobs/SonarrCleanup.cs#L171) separate eligibility to inspect a transfer from a positive title match. For Audio only, allow a neutral candidate without requiring translations or a parsed release name. Retain the complete queue, library paths, series identity, original language as required by rules, and all shared safety checks.
- Extend [PreviewFile](../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs#L32) with optional scalar ownership fields from the [verified Sonarr response](research.md). Require the correct download ID, series and exactly one distinct queued episode per unique file. Cross-check episode ID, season and number with the series episode list. Require full one-to-one coverage. Skip ambiguous multi-episode files. Avoid array reference equality in the [second preview comparison](../../src/NzbDrone.Core/Jobs/SonarrCleanup.cs#L267).
- Keep [title matching and filename coverage](../../src/NzbDrone.Core/Jobs/LocalizedTitleMatcher.cs#L59) for the two existing modes. In [RemoveLocalizedReleases](../../src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs#L51), permit Audio only to reach the shared blocklist checks only after complete audio evidence with no wanted or protected language. Preserve path isolation, fresh queue and job checks, downloader verification, pending claims and single dispatch. Never relax these checks to increase matches.

### 4. Expose and verify the decisions

- Update `frontend/src/Jobs/` editor, picker, row, history types and results with the three methods, mode-specific controls and reasons. Update `src/NzbDrone.Core/Localization/Core/en.json`. Use [LatestAttempt](../../src/NzbDrone.Core/Jobs/LatestAttempt.cs#L79) to count audio evaluations independently of translated titles. Preserve old reports when jobs are edited or deleted.
- Update [operator guidance](../../docs/remove-releases-in-non-preferred-languages.md), generate the v1 schema, and run the [acceptance matrix](quickstart.md). Enabling Audio only is an explicit operator choice. No migration should change an existing job to that mode.

## Technical context and project structure

Runarr is a self-hosted .NET 10 web application with React and TypeScript. Reuse ASP.NET Core v1, Dapper, SQLite and PostgreSQL, Node 22, Yarn Classic, FFmpeg and the existing Sonarr and NZBdav clients. Extend embedded options and evidence without adding a table, worker, package or endpoint. Keep disk inspection bounded to blocked candidates under configured roots. Retain the current probe deadline and output cap. Avoid a library scan and per-track remote requests.

Core changes belong in `src/NzbDrone.Core/Jobs/` and the final-root transaction in `src/NzbDrone.Core/RootFolders/`. Exercise NUnit fixtures in `src/NzbDrone.Core.Test/JobTests/` and `RootFolderTests/`, loopback tests in `src/NzbDrone.Integration.Test/ApiTests/` and Selenium in `src/NzbDrone.Automation.Test/MainPagesTest.cs`. Validate on Linux with both database backends.

## Constitution check

The repository constitution contains unfilled template text. No ratified gates apply before or after design. The acceptance matrix covers the existing cleanup safeguards and the four review findings. Implementation and test execution remain future work.
