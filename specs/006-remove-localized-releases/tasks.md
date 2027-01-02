---
description: "Implementation tasks for Remove localized releases"
---

# Tasks — Remove localized releases

**Inputs** — [Specification](spec.md) · [Plan](plan.md) · [Research](research.md) · [Data model](data-model.md) · [Jobs contract](contracts/jobs.md) · [Remote contract](contracts/remotes.md) · [Validation guide](quickstart.md)

Paths start at the repository root. Story labels retain the specification's numbering. US3 precedes US2 because the language and transfer checks must protect the first enabled run. Use synthetic data and isolated services throughout. The constitution contains no additional ratified gates.

## Format and path conventions

Each checkbox has a sequential ID. `[P]` marks independent work in the groups listed below. Within a story, write the specified acceptance checks first, establish why they fail, implement the behavior and rerun them. A checkpoint describes the observable result.

Field links cite the corresponding section of `data-model.md`. `Job` and `CleanupOptions` use wire names. `SeriesCatalog`, `Preference`, `Transfer` and `Decision` name the four in-memory entities. `PendingCleanup` uses column names. `CleanupEvidence` and `CleanupItem` use History field names, with nested fields detailed in the [History contract](contracts/jobs.md#history-details).

## Phase 1 — Setup

**Goal** — Establish a reproducible baseline for existing jobs.

- [X] T001 Follow [environment setup](quickstart.md#prepare-a-disposable-environment) for `src/Runarr.sln` and `package.json`. Build the existing app and run the Jobs baseline including `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs`. Identify the strict HTTP fake, isolated databases and host ports before adding fixtures.

## Phase 2 — Foundational prerequisites

**Goal** — Prepare shared settings, evidence and a safe cleanup workflow. Leave existing job behavior intact.

- [X] T002 [P] Add a reusable synthetic scenario in `src/NzbDrone.Core.Test/JobTests/LocalizedScenario.cs` following [the 49-transfer example](quickstart.md#reproduce-the-49-transfer-example). Model paged queue and grab history, profiles, library roots, files and verifier observations. Log each request, reject unexpected destinations and simulate changes only after the expected Sonarr action.
- [X] T003 [P] Extend `src/NzbDrone.Core/Jobs/Job.cs` and `src/NzbDrone.Core/Jobs/IJobHandler.cs` for [`Job.cleanupOptions.titleLanguages`, `CleanupOptions.titleLanguages`, `CleanupOptions.confirmEnabled`, `CleanupOptions.removalMethod`, `CleanupOptions.blocklistMethod`](data-model.md#saved-job). Add [`JobType.titleLanguages`](contracts/jobs.md#editor-and-api) descriptor choices backed by the [supported Sonarr IDs](research.md#which-languages-can-an-operator-select). Preserve existing constructors, omitted legacy fields and API defaults.
- [X] T004 [P] Add optional [`CleanupItem.localized`](data-model.md#history-and-state-transitions) to `src/NzbDrone.Core/Jobs/LatestAttempt.cs`. Preserve [`CleanupEvidence.options`, `CleanupEvidence.items`, `CleanupItem.intended`, `CleanupItem.reason`, `CleanupItem.outcome`](data-model.md#history-and-state-transitions). Map [`CleanupItem.localized.match`, `CleanupItem.localized.translation`, `CleanupItem.localized.languageId`, `CleanupItem.localized.languageName`, `CleanupItem.localized.eligible`, `CleanupItem.localized.profile`, `CleanupItem.localized.protectingFormat`, `CleanupItem.localized.conflicts` and `CleanupItem.localized.episodes`](data-model.md#history-and-state-transitions) per the [History contract](contracts/jobs.md#history-details). Keep historical documents readable without new fields.
- [X] T005 Pass [`AppJobContext.ApplicationId`, `AppJobContext.RunId` and `AppJobContext.Attempted`](data-model.md#dispatch-claims) through `src/NzbDrone.Core/Jobs/IJobHandler.cs` and `src/NzbDrone.Core/Jobs/JobRunner.cs`. Apply the [`JobRunner.Current` comparison](data-model.md#saved-job) after reload. Exercise unchanged arrays, changed selections, target and credential changes in `src/NzbDrone.Core.Test/JobTests/JobRunnerFixture.cs`.
- [X] T006 Extract the common transfer workflow from `src/NzbDrone.Core/Jobs/QueueRemoveDownloadsFromTheWrongSeries.cs` into `src/NzbDrone.Core/Jobs/SonarrCleanup.cs`. Share safe text handling, [`Transfer.client`, `Transfer.downloadId`, `Transfer.rows`, `Transfer.episodeIds`, `Transfer.files`](data-model.md#per-application-evidence-in-memory), isolation, rechecks, dispatch locking and confirmation. Keep the wrong-series matcher and its remote calls separate. Define the catalog and decision inputs shared by T010 and T011. Run `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs` before adding localized behavior.

**Checkpoint** — Existing scan, search and wrong-series tests pass. No new job can issue a write.

## Phase 3 — US1 · Preview unwanted title languages (P1, MVP)

**Goal** — Find exact translations, show collisions and expose a read-only preview. Covers FR-001–005 and the preview portion of FR-011.

**Independent test** — Compare manual and scheduled runs against 129 series and 49 blocked transfers in both page orders. Expect 29 Spanish title matches, one shared title and 19 outside scope, with zero remote writes (SC-001).

### Acceptance checks

- [X] T007 [P] [US1] Cover the [Jobs contract](contracts/jobs.md#editor-and-api) in `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs`. Check type discovery, create, update, reopen, type changes, invalid selections, incompatible targets, omitted API options, save without execution and scheduled versus manual previews.
- [X] T008 [P] [US1] Add `src/NzbDrone.Core.Test/JobTests/LocalizedTitleMatcherFixture.cs` for Spanish Rocko with English episode titles, paired segments, ambiguous translations, remakes, aliases, accented words, digits, original titles, ambiguous markers and normalized separators.
- [X] T009 [P] [US1] Add `src/NzbDrone.Core.Test/JobTests/LocalizedRunnerFixture.cs` using T002 to exercise the real runner against the full sample. Assert the SC-001 breakdown, order independence, no TVmaze calls and no actions. Include unknown members and missing catalog collections.

### Implementation

- [X] T010 [P] [US1] Extend the localized series read in `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs` for [`SeriesCatalog.id`, `SeriesCatalog.tvdbId`, `SeriesCatalog.title`, `SeriesCatalog.originalTitle`, `SeriesCatalog.originalLanguage`, `SeriesCatalog.alternateTitles`, `SeriesCatalog.translations`, `SeriesCatalog.qualityProfileId`, `SeriesCatalog.path`](data-model.md#per-application-evidence-in-memory). Apply the [read boundary](contracts/remotes.md#read-boundary) without tightening the legacy reader's input requirements.
- [X] T011 [P] [US1] Implement prefix parsing, normalized title comparison and full versus yearless ownership indexes in `src/NzbDrone.Core/Jobs/LocalizedTitleMatcher.cs` per [title decision](contracts/remotes.md#title-decision). Return [`Decision.match`, `Decision.translation`, `Decision.languageId`, `Decision.conflicts`](data-model.md#per-application-evidence-in-memory) with distinct explanations for shared names, ambiguous language and nonmatches.
- [X] T012 [P] [US1] Add the localized job and evidence types to `frontend/src/Jobs/JobHistoryTypes.ts` and the job name, explanation, language label and preview text to `src/NzbDrone.Core/Localization/Core/en.json` using the [descriptor and result contract](contracts/jobs.md).
- [X] T013 [US1] Register `removeLocalizedReleases` through a Sonarr-only app handler in `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs`. Classify complete grouped queues using one catalog index per snapshot. Capture per-transfer evidence before safety checks. Keep dispatch disabled until T031–T032. Show classification only until full eligibility checks are available.
- [X] T014 [US1] Validate and canonicalize [`Job.jobType`, `Job.applicationIds`, `Job.intervalMinutes`, `Job.cleanupOptions` and `CleanupOptions.titleLanguages`](data-model.md#saved-job) in `src/NzbDrone.Core/Jobs/JobService.cs` and validate persisted options again in `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs`. Verify round trips, bad values and type resets in `src/NzbDrone.Core.Test/JobTests/JobRepositoryFixture.cs` using the existing Jobs JSON column and `src/Runarr.Api.V1/Jobs/JobResource.cs`.
- [X] T015 [US1] Wire the descriptor, accessible language selection, action defaults, disabled Save and type reset into `frontend/src/Jobs/EditJobModal.tsx`. Preserve the draft through `frontend/src/Jobs/Jobs.tsx`, show preview in `frontend/src/Jobs/JobRow.tsx` and keep confirmation unavailable until the guarded action is connected.
- [X] T016 [US1] Derive [`CleanupEvidence.evaluated`, `CleanupEvidence.matched`, `CleanupEvidence.eligible`, `CleanupEvidence.attempted`](data-model.md#history-and-state-transitions) in `src/NzbDrone.Core/Jobs/LatestAttempt.cs`. Render the localized preview, chosen actions and conflicting owners in `frontend/src/Jobs/JobResult.tsx` and the type label in `frontend/src/Jobs/JobHistoryDetailsModal.tsx`. Rerun T007–T009.

**Checkpoint** — A reviewer can identify all title matches and the conflicting series without changing Sonarr. Defer the final eligibility count to the complete preflight in US3.

---

## Phase 4 — US3 · Respect language preferences and changing evidence (P1)

**Goal** — Turn title matches into verified decisions before enabling any destructive action. Covers FR-006–007 and the preconditions for FR-008–009.

**Independent test** — Hold the title constant and vary the profile, regional translation, files, grab history, redownload settings and verifier. The complete valid example yields 29 eligible in preview. Any protection or changed evidence suppresses the affected action (SC-003).

### Acceptance checks

- [X] T017 [P] [US3] Add `src/NzbDrone.Core.Test/JobTests/LocalizedPreferenceFixture.cs` covering both score signs for all four [profile conditions](contracts/remotes.md#profile-decision), the recorded English/original example, regional relatives, mixed conditions, zero scores and missing, conflicting or unsupported rules.
- [X] T018 [P] [US3] Add `src/NzbDrone.Core.Test/JobTests/LocalizedClientFixture.cs` for profile and format joins, filtered history pagination, missing or extra grabs, interactive sources, redownload disabled, malformed responses, cancellation, permission failures and the read set for each action.
- [X] T019 [P] [US3] Extend `src/NzbDrone.Core.Test/JobTests/LocalizedRunnerFixture.cs` for active or conflicting pack members, shared output, changed credentials, stale profile or language settings, replaced files, uncertain identity, unsupported category and failed verifier checks. Include matching stream pointers with unknown audio and a safe transfer spanning pages.

### Implementation

- [X] T020 [P] [US3] Implement [`Preference.qualityProfileId`, `Preference.formatItems`, `Preference.score`, `Preference.specifications` and `Decision.protectingFormat`](data-model.md#per-application-evidence-in-memory) in `src/NzbDrone.Core/Jobs/SonarrLanguagePreference.cs`. Join structured rules and compare normalized inputs using the [profile table](contracts/remotes.md#profile-decision). Distinguish a protecting preference from a failed read.
- [X] T021 [P] [US3] Factor the existing validated paging loop in `src/NzbDrone.Core/Jobs/ArrQueueReader.cs` for filtered history requests. Preserve current queue and wanted semantics, cancellation and error labels. Verify unchanged request sequences in `src/NzbDrone.Core.Test/JobTests/ArrQueueReaderFixture.cs`.
- [X] T022 [US3] Implement localized-only profile, format, grab history and redownload settings reads in `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs`. Follow the [read boundary](contracts/remotes.md#read-boundary) for [`Transfer.episodeIds`, `Transfer.grabHistory` and `Decision.actions`](data-model.md#per-application-evidence-in-memory). Fetch only applicable evidence, discard raw dictionaries and compare verified episode sets.
- [X] T023 [US3] Compose profile and transfer checks in `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs` with [`Decision.eligible` and `Decision.reason`](data-model.md#per-application-evidence-in-memory). Verify every file, episode association, protected path, category capability and configured verifier. Keep the match visible on a veto. Preserve all other jobs' read sets.
- [X] T024 [US3] Re-evaluate the complete decision under the shared lock in `src/NzbDrone.Core/Jobs/SonarrCleanup.cs` against current settings, queue, contents, catalog, language rules and applicable search evidence. Compare both snapshots and check the final queue before reporting readiness. Show the decisive preference and skip reason in `frontend/src/Jobs/JobResult.tsx` with labels in `src/NzbDrone.Core/Localization/Core/en.json`. Run T017–T019.

**Checkpoint** — The preview identifies safe candidates without mutations. Use the same decision path in US2 and replay T019 with confirmed execution when dispatch is connected.

## Phase 5 — US2 · Clear downloads and search again (P1)

**Goal** — Apply one guarded Sonarr action per eligible transfer and prevent repeat sends across jobs and restarts. Covers FR-007–010.

**Independent test** — Run the enabled 49-transfer scenario with successful verification. Expect 29 single-row actions, no additional search commands, 20 unchanged transfers and no duplicate sends on repeat. Test all nine action combinations and uncertain results independently (SC-002 and SC-003).

### Acceptance checks

- [X] T025 [P] [US2] Add `src/NzbDrone.Core.Test/JobTests/PendingCleanupRepositoryFixture.cs` to the database test category. Cover upgrade from migration 050, unique claim races, owner-only release, changed bindings, interruption, history expiry and reconciliation on SQLite and PostgreSQL.
- [X] T026 [P] [US2] Extend `src/NzbDrone.Core.Test/JobTests/LocalizedRunnerFixture.cs` to assert the [action flags](contracts/remotes.md#action-and-verification), all nine combinations, SC-002, confirmed manual and scheduled parity, T019 vetoes, overlapping definitions, response loss, restart, pending collisions and genuinely new download IDs.
- [X] T027 [P] [US2] Add cross-handler regression cases in `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs`. Verify shared reservation behavior, unchanged old options and no new localized profile, history or redownload requests for wrong-series cleanup.

### Implementation

- [X] T028 [P] [US2] Add [`PendingCleanup.TransferKey`, `PendingCleanup.DownloadId`, `PendingCleanup.SonarrKey`, `PendingCleanup.ApplicationId`, `PendingCleanup.RunId`, `PendingCleanup.CreatedAt`, `PendingCleanup.RemovalMethod` and `PendingCleanup.VerifierBound`](data-model.md#dispatch-claims) with both unique keys and independent lifetime in `src/NzbDrone.Core/Datastore/Migration/051_pending_cleanup.cs`. Confirm the migration number is still free.
- [X] T029 [P] [US2] Extend `src/NzbDrone.Core/Jobs/NzbDavVerifier.cs` with a read-only check for a stored transfer ID when its queue row has vanished. Cover active, historical, absent and unreadable entries without sending Sonarr credentials in `src/NzbDrone.Core.Test/JobTests/LocalizedClientFixture.cs`.
- [X] T030 [US2] Implement stable identity derivation, pending queries, conflict-safe atomic acquisition and ownership-checked release in `src/NzbDrone.Core/Jobs/PendingCleanupRepository.cs` following the [dispatch claim lifecycle](data-model.md#dispatch-claims). Prove T025 on both engines. Keep database transactions outside HTTP waits.
- [X] T031 [US2] Integrate claim lookup, enabled-run reconciliation and guarded sends into `src/NzbDrone.Core/Jobs/SonarrCleanup.cs` for both cleanup handlers. Wire `src/NzbDrone.Core/Jobs/RemoveLocalizedReleases.cs` to the existing single-row removal in `src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs`. Check cancellation and current settings after acquisition. Never claim during preview, resend an uncertain action or start a separate search.
- [X] T032 [US2] Implement the [`CleanupItem.sonarr`, `CleanupItem.downloader`, `CleanupItem.localized.replacement`, `CleanupEvidence.pendingReferences`, `CleanupEvidence.removed`, `CleanupEvidence.cleared` and `CleanupEvidence.unconfirmed`](data-model.md#history-and-state-transitions) observations in `src/NzbDrone.Core/Jobs/SonarrCleanup.cs` and `src/NzbDrone.Core/Jobs/LatestAttempt.cs`. Reconcile bound and unbound cases, preserve unresolved claims and keep vanished rows outside current totals.
- [X] T033 [US2] Enable the localized confirmation control and display the deletion, audio, verification and search warnings in `frontend/src/Jobs/EditJobModal.tsx` and `src/NzbDrone.Core/Localization/Core/en.json`. Extend `src/NzbDrone.Integration.Test/ApiTests/JobsFixture.cs` to exercise enabled manual and scheduled runs against loopback fakes. Check no write on save or connection test, then run T025–T027.

**Checkpoint** — Verify the per-transfer action log, both queue observations and unchanged library snapshots. A requested replacement is never counted as a new grab.

---

## Phase 6 — US4 · Verify the outcome in History (P2)

**Goal** — Show what happened on each instance, including incomplete checks and unknown outcomes. Covers FR-010–012.

**Independent test** — Make one catalog unreadable, reject one action on a second instance, withhold downloader confirmation for another and accept a search without returning a replacement. Distinguish all six SC-004 cases from History alone.

### Acceptance checks

- [X] T034 [P] [US4] Exercise authenticated summary, details and single- and multi-app latest projections in `src/NzbDrone.Integration.Test/ApiTests/JobHistoryFixture.cs`. Cover simultaneous failed and healthy apps, unknown totals, previous unresolved actions, rejected sends, search requests and redaction per the [History contract](contracts/jobs.md#history-details).
- [X] T035 [P] [US4] Extend `src/NzbDrone.Core.Test/JobTests/JobHistoryRepositoryFixture.cs` for legacy and localized snapshots, job edits and deletion, restart and expiry. Check that pending claims survive history removal and existing job counts retain their meanings.
- [X] T036 [P] [US4] Cover the six SC-004 explanations and the [editor and History journey](quickstart.md#ui-and-contract-acceptance) in `src/NzbDrone.Automation.Test/MainPagesTest.cs`. Exercise keyboard controls, narrow screens, no initial language, saved selections, cleared confirmation after a type switch and a direct History link.

### Implementation

- [X] T037 [US4] Complete [`CleanupEvidence.failure`, `CleanupEvidence.kept`, `CleanupEvidence.failed`, `CleanupEvidence.unevaluated`, `CleanupItem.failure` and `CleanupItem.verificationFailure`](data-model.md#history-and-state-transitions) handling in `src/NzbDrone.Core/Jobs/LatestAttempt.cs` and `src/NzbDrone.Core/Jobs/SonarrCleanup.cs`. Capture fixed operation labels and status codes once for shared failures and preserve earlier per-transfer observations.
- [X] T038 [US4] Apply [`JobRunApp.State`, `JobRunApp.Evidence` and `JobRun.State`](data-model.md#history-and-state-transitions) in `src/NzbDrone.Core/Jobs/JobRunner.cs`. Keep independent applications running, freeze settings, preserve interruption behavior and verify `src/NzbDrone.Core/Jobs/JobHistoryRepository.cs` returns the snapshot without adding evidence to summary rows or SignalR messages.
- [X] T039 [US4] Finish detailed transfer reasons, decisions, affected episodes, action settings, search and independent verification states in `frontend/src/Jobs/JobResult.tsx` and `frontend/src/Jobs/JobHistoryDetailsModal.tsx`. Align `frontend/src/Jobs/JobHistoryTypes.ts` and `src/NzbDrone.Core/Localization/Core/en.json`. Distinguish unknown totals, no attempts and confirmed zero matches. Run T034–T036.

**Checkpoint** — History alone explains decisions and resulting system states without exposing raw remote data.

## Phase 7 — Polish and cross-cutting validation

**Goal** — Publish compatible interfaces and operator guidance and verify all four stories together.

- [X] T040 [P] Regenerate `src/Runarr.Api.V1/openapi.json` from the disposable debug host. Compare the [Jobs examples](contracts/jobs.md) against the schema and exercise the API project in `src/Runarr.Api.V1.Test/Runarr.Api.V1.Test.csproj`. Verify unchanged routes and compatibility of old job payloads.
- [X] T041 [P] Add `docs/remove-releases-in-non-preferred-languages.md` and link it from `docs/index.md`. Explain the Rocko example, explicit language selection, title versus audio, protection rules, editor versus API defaults, scoped permissions, verification limits, pending recovery and every skip outcome. Link to existing cleanup settings where appropriate.
- [X] T042 Run the full isolated matrix in `specs/006-remove-localized-releases/quickstart.md`. Require nonzero matching tests on each filter, both databases, regression suites, browser checks, lint and production build. Compare request counts to `specs/006-remove-localized-releases/plan.md`, inspect redaction and verify the rendered documentation links. Record results and any remaining limitations.

**Checkpoint** — SC-001 through SC-004 pass with no production traffic.

## Dependencies and execution order

```text
T001 Setup → T002–T006 Foundation → T007–T016 US1 → T017–T024 US3
T017–T024 US3 → T025–T033 US2 → T034–T039 US4 → T040–T042 Polish
```

- Finish the foundation before the stories. US1 supplies the title evidence that US3 checks. US2 consumes the verified decision. US4 verifies terminal states from US2. Polish follows the four checkpoints.
- Complete each acceptance group before the corresponding implementation. Follow numeric order outside explicitly parallel groups. The two cleanup handlers share one dispatch boundary. Integrate T031 and T032 together before enabling the control in T033.
- In the foundation T002–T004 are independent. T005 uses T003. T006 uses the shared types and runner context. After US4, run T040 and T041 together, then T042. Serialize host and browser suites that share ports or processes.

## Parallel examples by story

| Story | Independent work after the preceding checkpoint | Next dependency |
| --- | --- | --- |
| US1 | T007 API, T008 matcher and T009 runner checks. Then T010 catalog reads, T011 pure title rules and T012 frontend types work against the agreed evidence shape. | Join the catalog and title rules in T013. T015 uses T012 and T014. |
| US3 | T017 preference cases, T018 read contracts and T019 transfer cases. Then T020 profile rules and T021 paging. | Join in T022 before composing and rechecking decisions. |
| US2 | T025 database, T026 runner and T027 wrong-series regression coverage. Then T028 migration and T029 verifier. | T030 needs T028. T031–T032 require both the repository and verifier. |
| US4 | T034 authenticated API, T035 persistence and T036 browser scenarios can be authored in different fixtures. | T037–T039 integrate the results. Run the browser suite separately from API host tests. |

## Implementation strategy

1. **MVP** — Complete T001–T016. Demonstrate classification and proposed actions with all writes disabled. Report matches separately from eligibility.
2. **Full preview** — Add US3. Verify the safety checks and explain every veto with the same inputs required for live dispatch.
3. **Confirmed cleanup** — Add US2. Demonstrate the 29-action scenario and interrupted-run recovery against fakes before exposing confirmation.
4. **Operational review** — Complete US4 and polish. Validate the explanations, schema, documentation and regressions. Keep deployment and live queue changes outside this checklist.
