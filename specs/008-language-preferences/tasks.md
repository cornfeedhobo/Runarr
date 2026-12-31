---
description: "Implementation tasks for language preferences in Sonarr cleanup"
---

# Tasks — Language preferences for Sonarr cleanup

**Feature 008** · [Specification](spec.md) · [Plan](plan.md) · [Research](research.md) · [Data model](data-model.md) · [Job contract](contracts/jobs.md) · [Validation](quickstart.md)

## Working conventions

Paths start at the repository root. Story numbers follow the four [operator outcomes](spec.md#operator-outcomes). Field references use the entity name and its JSON field name. The linked model sections define the corresponding settings, transitions and evidence.

The [acceptance criteria](spec.md#acceptance) require the validation matrix. Write the listed tests before the corresponding change, reproduce the failure and rerun them at each checkpoint. Use temporary files and loopback fakes. A `[P]` marks work that can run together in the indicated group once its prerequisites are complete.

## Phase 1 — Setup

**Goal** — Establish a reproducible baseline for this checkout.

- [X] T001 Follow [the build and test guide](quickstart.md) for `src/Runarr.sln` and `package.json`. Verify FFmpeg, ffprobe and matching browser tools, provision disposable SQLite and PostgreSQL databases, and record existing failures and skipped media cases before edits.

## Phase 2 — Shared foundation

**Goal** — Give settings, dispatch checks and history one interpretation of saved preferences.

- [X] T002 Cover legacy options, explicit equivalents, ordering, invalid combinations and wrong-series rejection in `src/NzbDrone.Core.Test/JobTests/JobRepositoryFixture.cs`. Add equality cases in `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs`, including a changed effective method and equivalent reordered sets.
- [X] T003 In `src/NzbDrone.Core/Jobs/Job.cs`, resolve and validate [`Job.jobType`](data-model.md#stored-settings), [`CleanupOptions.matchMethod`](data-model.md#stored-settings), [`CleanupOptions.titleLanguages`](data-model.md#stored-settings) and [`CleanupOptions.keepAudioLanguages`](data-model.md#stored-settings). Normalize selections for persistence and value comparison, and use the effective method in `SameSettings`. Keep Audio only unavailable to saves and execution until US3 wires up its checks.

**Checkpoint** — Legacy records resolve without a migration. Only US3 may activate the new method.

## Phase 3 — US1 · Stay in control · P1 · MVP

**Goal** — Operators can switch off cleanup even after losing their last root. A preference change cannot inherit a previous confirmation.

**Independent test** — Save an enabled combined job, change one language by direct PUT with a stale true flag, reload and observe preview. Confirm separately, delete the last root, re-add it before a tick and restart. The next scheduled run sends zero writes. Repeat the preview save against a pre-existing enabled job with no roots.

### Tests

- [X] T004 [P] [US1] Extend `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs` for [POST, PUT, GET and Run Now](contracts/jobs.md#runarr-v1). Test both lists, mode changes, reordered IDs, stale confirmation, separate re-enabling, missing-root saves, rejected creates and manual conflicts. Split the existing combined selection-and-enable update into two saves. Add the deletion, re-addition and restart scenario to `src/NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs`. Seed a legacy enabled job without roots separately so the automatic reset cannot mask the disable-only case.
- [X] T005 [P] [US1] In `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs` and `src/NzbDrone.Core.Test/JobTests/JobWriteFixture.cs`, cover skipped due slots, changed settings during dispatch, stale revisions and checkpoints preserving an operator's preview save.
- [X] T006 [P] [US1] In `src/NzbDrone.Core.Test/RootFolderTests/RootFolderRepositoryFixture.cs`, cover the [final-root transaction](plan.md#1-make-preview-a-reliable-way-to-stop-cleanup) on both databases. Race two deletions and a confirmation save, inject rollback, and check affected revisions, nonfinal deletion, unrelated jobs and pending claims.
- [X] T007 [P] [US1] In `src/NzbDrone.Automation.Test/MainPagesTest.cs`, cover a checkbox, Select All, Clear and method changes, preview until reopen, the missing-root disable action, final-root warning, cancellation and removal followed by re-addition.

### Implementation

- [X] T008 [US1] In `src/NzbDrone.Core/Jobs/JobService.cs`, compare saved settings with the normalized draft before mutation. Apply [`CleanupOptions.confirmEnabled`](data-model.md#confirmation) to direct writes and allow the [missing-root exception](contracts/jobs.md#runarr-v1) only for an otherwise unchanged audio job. Preserve target checks and field errors. Reject language options for wrong-series cleanup.
- [X] T009 [US1] Coordinate `src/NzbDrone.Core/RootFolders/RootFolderRepository.cs` and `src/NzbDrone.Core/Jobs/JobRepository.cs` so root writes and audio confirmation writes serialize on SQLite and PostgreSQL. Recheck root availability inside the write transaction. On final deletion update [`CleanupOptions.confirmEnabled`](data-model.md#confirmation) using typed options, increment affected revisions and roll back both changes on conflict. Preserve targets, actions, schedules, run state and pending claims.
- [X] T010 [US1] In `src/NzbDrone.Core/RootFolders/RootFolderService.cs`, publish the existing jobs update event after a committed job change. Check `src/NzbDrone.Core/Jobs/JobRunner.cs` against [`Job.nextDueUtc`](data-model.md#confirmation) and the new settings comparison. Preserve manual and scheduled gates and prevent a stale in-flight decision from dispatching.
- [X] T011 [P] [US1] Add confirmation-reset, missing-root and last-root warning text to `src/NzbDrone.Core/Localization/Core/en.json`. Distinguish losing access to a path from removing its configuration.
- [X] T012 [P] [US1] Add the optional method and legacy resolution to `frontend/src/Jobs/JobHistoryTypes.ts` following [`CleanupOptions.matchMethod`](data-model.md#stored-settings). In `frontend/src/Jobs/Jobs.tsx` pass the saved options separately from the editable draft and refresh the job and root availability after changes.
- [X] T013 [P] [US1] After T011–T012, update `frontend/src/Jobs/EditJobModal.tsx` and `frontend/src/Jobs/JobApplicationPicker.tsx` to apply [`CleanupOptions.confirmEnabled`](data-model.md#confirmation) on actual set or method changes, explain the reset, prevent re-enabling before save and reopen, and permit the unchanged missing-root preview save.
- [X] T014 [P] [US1] After T011–T012, show the proposed last-root warning in `frontend/src/Settings/MediaManagement/MediaManagement.tsx`. Retain the path, disk-preservation message and cancel behavior. Use the committed server result for updates.
- [X] T015 [US1] Rerun T004–T007, including the restart case in `src/NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs`. Verify the [acceptance matrix](quickstart.md#acceptance-matrix) distinguishes a temporary mount failure from deliberate deletion and that an inaccessible mount alone never edits jobs.

**Checkpoint** — The two existing modes can ship with safe confirmation handling. Audio only stays unavailable.

## Phase 4 — US2 · Respect preferred audio · P1

**Goal** — A wanted or profile-protected track anywhere in the transfer protects every file.

**Independent test** — In combined mode select Spanish titles and keep English. Supply a Spanish-titled pack with a secondary Japanese track on the last file. A profile favoring Japanese must prevent all writes and identify its protecting format. Remove that preference and verify preview eligibility with complete evidence.

### Tests

- [X] T016 [P] [US2] Extend `src/NzbDrone.Core.Test/JobTests/LocalizedPreferenceFixture.cs` with multiple languages, Original, regional families, negative and zero scores, negation, except, malformed rules and competing formats. Verify a single protecting rule wins.
- [X] T017 [P] [US2] In `src/NzbDrone.Core.Test/JobTests/LocalizedRunnerFixture.cs` and `src/NzbDrone.Core.Test/JobTests/LocalizedScenario.cs`, generate silent labeled media for secondary tracks and packs. Change the profile or redistribute identical flattened tracks between files on recheck. Assert zero writes for vetoes and one profile/catalog read pair per evaluation.
- [X] T018 [P] [US2] In `src/NzbDrone.Core.Test/JobTests/AudioTrackProbeFixture.cs`, exercise the [probe failure cases](quickstart.md#acceptance-matrix), including missing executable, timeout, conflicting metadata, absent tracks, pointers, links and paths outside configured roots.

### Implementation

- [X] T019 [P] [US2] Extend `src/NzbDrone.Core/Jobs/SonarrLanguagePreference.cs` and `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs` to evaluate the relevant language set over one profile and format snapshot. Reuse existing rule validation and return the protecting language and format deterministically.
- [X] T020 [P] [US2] Extend `src/NzbDrone.Core/Jobs/LatestAttempt.cs` for [`LocalizedDecision.protectingLanguage`](data-model.md#evidence-per-transfer), [`LocalizedDecision.protectingFormat`](data-model.md#evidence-per-transfer) and [`LocalizedDecision.audioLanguages`](data-model.md#evidence-per-transfer). Keep the added evidence optional for prior runs.
- [X] T021 [US2] In `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs`, gather tracks from every candidate using `src/NzbDrone.Core/Jobs/AudioTrackProbe.cs`. Apply the [language policy](research.md#language-preferences) and [`CleanupItem.reason`](data-model.md#evidence-per-transfer). Keep title-only execution free of local probes. Preserve probe limits and retain uncertain transfers.
- [X] T022 [US2] In `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs` and `src/NzbDrone.Core/Jobs/SonarrCleanup.cs`, include per-file ordered tracks and profile evidence in [`CleanupItem.snapshot`](data-model.md#evidence-per-transfer) for value comparisons during the second evaluation. Veto changed or incomplete evidence before claiming a transfer. Rerun T016–T018.

**Checkpoint** — Combined mode protects audio preferences independently of the translated language. Title-only behavior remains stable.

## Phase 5 — US3 · Match by audio alone · P2

**Goal** — Offer Audio only explicitly and prove file ownership without relying on a translated name.

**Independent test** — Run an English-titled, Spanish-only transfer with English selected to keep. Only Audio only should qualify. Verify zero writes in preview and one removal with the chosen flags after confirmation against the fake. Add a secondary English track, an extra file or a changed episode binding and require zero writes.

### Tests

- [X] T023 [P] [US3] Extend `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs` to round-trip the [Audio only example](contracts/jobs.md#runarr-v1). Test invalid option shapes, omitted method with audio alone, missing roots, mode switches, old clients, preview, confirmation and scheduled operation.
- [X] T024 [P] [US3] Add the [Sonarr ownership fields](contracts/jobs.md#sonarr-and-ffmpeg) to `src/NzbDrone.Core.Test/JobTests/LocalizedScenario.cs` and fixture cases in `src/NzbDrone.Core.Test/JobTests/LocalizedClientFixture.cs`. Include missing, duplicate, conflicting and changed associations, multi-episode files and valid older title-mode responses.
- [X] T025 [P] [US3] In `src/NzbDrone.Core.Test/JobTests/LocalizedRunnerFixture.cs`, exercise an untranslated release and filenames without episode markers, both existing methods, pack protection, profile vetoes and changed evidence on manual and scheduled runs. Assert safe skips, exact queue flags, pending-claim suppression and no extra search.
- [X] T026 [P] [US3] Add an editor flow in `src/NzbDrone.Automation.Test/MainPagesTest.cs` for explicitly choosing Audio only, saving a wanted language without a title picker, editing it after reload and losing the last root. Check that the previous defaults remain intact.

### Implementation

- [X] T027 [US3] In `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs`, project the [verified Sonarr fields](research.md#ownership-without-a-translated-title) into value-comparable scalars for [`PreviewFile.downloadId`](data-model.md#evidence-per-transfer), [`PreviewFile.path`](data-model.md#evidence-per-transfer), [`PreviewFile.size`](data-model.md#evidence-per-transfer) and the candidate [`PreviewFile.seriesId`](data-model.md#evidence-per-transfer), [`PreviewFile.episodeId`](data-model.md#evidence-per-transfer), [`PreviewFile.seasonNumber`](data-model.md#evidence-per-transfer) and [`PreviewFile.episodeNumber`](data-model.md#evidence-per-transfer) binding. Preserve missing or ambiguous associations as unusable for Audio only.
- [X] T028 [US3] Update library validation in `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs` and the initial and fresh classifications in `src/NzbDrone.Core/Jobs/SonarrCleanup.cs`. Allow an audio candidate without translation metadata or a positive title match. Retain shared identity, membership, library path, output isolation and pending-transfer checks.
- [X] T029 [US3] In `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs`, validate one-to-one ownership against the complete queue group and Sonarr episode list. Reject missing or extra files and duplicate or conflicting IDs. Keep `src/NzbDrone.Core/Jobs/LocalizedTitleMatcher.cs` classification and filename coverage on both title paths. Preserve the binding in [`CleanupItem.snapshot`](data-model.md#evidence-per-transfer).
- [X] T030 [US3] Route verified audio candidates through US2's track and profile checks in `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs`. In `src/NzbDrone.Core/Jobs/SonarrCleanup.cs` preserve the blocklist checks on both evaluations and require fresh, matching evidence before verification, claim and dispatch. Preserve pending recovery, cancellation and the single Sonarr action.
- [X] T031 [US3] Enable explicit Audio only through `src/NzbDrone.Core/Jobs/JobService.cs`, `src/NzbDrone.Core/Jobs/JobRunner.cs` and `src/Runarr.Api.V1/Jobs/JobResource.cs` per [`CleanupOptions.matchMethod`](data-model.md#stored-settings). Enforce validation, root snapshots and confirmation on both run paths. Verify the existing endpoints round-trip the new shape and rerun T023–T025 before enabling the picker.
- [X] T032 [US3] In `frontend/src/Jobs/EditJobModal.tsx` and `frontend/src/Jobs/JobHistoryTypes.ts`, expose the [three methods and active pickers](contracts/jobs.md#editor-and-results). Localize choices and help in `src/NzbDrone.Core/Localization/Core/en.json`. Omit inactive fields on save and apply US1 resets and missing-root behavior. Rerun T026.

**Checkpoint** — All three methods are selectable and independently verifiable against fake services. Complete US4 before release so reports explain audio decisions.

## Phase 6 — US4 · Understand decisions · P2

**Goal** — Make the editor, job row and recorded outcome agree, including after a job is changed or deleted.

**Independent test** — Save a preview for each method and compare the row, latest attempt and History Details. Edit or delete the job and reopen the report. A protected Japanese track still names its format. An incomplete audio scan never claims a successful title match or absence of preferred audio.

### Tests

- [X] T033 [P] [US4] In `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs`, round-trip legacy and three-method snapshots. Test empty, partial, failed, protected and eligible results, distinct title counts, and history after edits and deletion.
- [X] T034 [P] [US4] In `src/NzbDrone.Integration.Test/ApiTests/JobHistoryFixture.cs`, compare GET detail with latest attempt per the [job contract](contracts/jobs.md#runarr-v1). Check that Audio only omits title counts and translation fields. Verify unknown totals and redaction of credentials, paths and probe output.
- [X] T035 [P] [US4] Extend `src/NzbDrone.Automation.Test/MainPagesTest.cs` for all three method labels, protecting language and format, affected episodes, skip reasons, changed settings, old reports and keyboard access at desktop and 375 px.

### Implementation

- [X] T036 [US4] Update `src/NzbDrone.Core/Jobs/LatestAttempt.cs` for [`CleanupEvidence.options`](data-model.md#evidence-per-transfer), [`CleanupEvidence.titleLanguageNames`](data-model.md#evidence-per-transfer), [`CleanupEvidence.keepAudioLanguageNames`](data-model.md#evidence-per-transfer), [`CleanupEvidence.matched`](data-model.md#evidence-per-transfer), [`CleanupEvidence.evaluated`](data-model.md#evidence-per-transfer), [`CleanupEvidence.eligible`](data-model.md#evidence-per-transfer) and [`CleanupEvidence.attempted`](data-model.md#evidence-per-transfer). Derive counts from recorded evidence, distinguishing incomplete evaluations from completed scans.
- [X] T037 [US4] In `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs` and `src/NzbDrone.Core/Jobs/LatestAttempt.cs`, populate [`LocalizedDecision.episodes`](data-model.md#evidence-per-transfer), [`LocalizedDecision.translation`](data-model.md#evidence-per-transfer), [`LocalizedDecision.languageId`](data-model.md#evidence-per-transfer), [`LocalizedDecision.languageName`](data-model.md#evidence-per-transfer), [`LocalizedDecision.eligible`](data-model.md#evidence-per-transfer) and [`CleanupItem.reason`](data-model.md#evidence-per-transfer) for applicable outcomes. Check that `src/NzbDrone.Core/Jobs/JobHistoryRepository.cs` preserves the sanitized snapshot for both read paths.
- [X] T038 [US4] In `frontend/src/Jobs/JobHistoryTypes.ts`, `frontend/src/Jobs/JobRow.tsx` and `frontend/src/Jobs/JobResult.tsx`, distinguish saved settings from run evidence. Render the method, wanted and detected languages, profile protection, counts and action results using [the reporting contract](contracts/jobs.md#editor-and-results). Add mode-specific explanations to `src/NzbDrone.Core/Localization/Core/en.json` and rerun T033–T035.

**Checkpoint** — Historical results remain accurate without the current job. No translated-title claim appears on an audio-only report.

## Phase 7 — Polish and cross-cutting validation

- [X] T039 [P] Update `docs/remove-releases-in-non-preferred-languages.md` and `docs/index.md` with method selection, Sonarr preference protection, non-default tracks, final-root behavior, preview resets and troubleshooting for incomplete evidence.
- [X] T040 [P] Regenerate `src/Runarr.Api.V1/openapi.json` from the debug host at `/docs/v1/openapi.json`. Compare the [example and response fields](contracts/jobs.md#runarr-v1) with the generated schemas and preserve unrelated changes.
- [X] T041 Run the full matrix in `specs/008-language-preferences/quickstart.md` and record results, counts and remaining gaps there. Check both database engines, actual FFmpeg execution, manual and scheduled paths, wrong-series regressions, old reports, browser controls, lint and builds. Run integration and browser harnesses sequentially.

## Dependencies and execution order

```text
Setup T001 → Foundation T002–T003
  → US1 T004–T015 (MVP)
  → US2 T016–T022
  → US3 T023–T032
  → US4 T033–T038
  → Polish T039–T041
```

US1 secures changes to both existing methods. US2 can be verified with combined mode alone. US3 depends on both safeguards. US4 uses the resulting method and evidence shapes. Work through the numbered phases in order to avoid competing edits to shared fixtures and components. Run each independent test before advancing.

## Parallel examples

| Story | Independent work | Join point |
| --- | --- | --- |
| US1 | Write T004–T007 together. After T010, do T011 and T012 together, then T013 and T014 together. | T015 verifies both UI and storage outcomes. |
| US2 | Write T016–T018 together, then T019 and T020 in separate files. | T021 combines profile and audio evidence. |
| US3 | Write T023–T026 together. The fake ownership payloads belong to T024. | Run against the same payloads before T027. |
| US4 | Write T033–T035 together using the evidence contract. | T036 starts the reporting changes. |

After all stories, T039 and T040 can run together. Finish both before T041.

## Implementation strategy

Deliver the US1 preview controls first. Verify the existing combined method with profile protection before broadening eligibility. Add the explicit audio path only after ownership and recheck cases fail safely. Finish with historical reporting and the complete acceptance matrix. Keep all destructive requests confined to test doubles during validation.
