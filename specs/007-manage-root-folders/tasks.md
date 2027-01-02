---
description: "Implementation tasks for Manage media root folders"
---

# Tasks — Manage media root folders

**Inputs** — [Specification](spec.md) · [Plan](plan.md) · [Radarr source map and decisions](research.md) · [Data model](data-model.md) · [API contract](contracts/rootfolder.md) · [Settings contract](contracts/settings.md) · [Validation guide](quickstart.md)

## Format and path conventions

Paths start at the repository root. `[P]` marks independent work within the groups below. Story labels follow the specification. Write each story’s acceptance checks first, confirm the missing behavior and rerun them at the checkpoint. Use temporary directories, disposable databases and fake connected applications.

Field citations use `SavedRoot` for [Saved root](data-model.md#saved-root) and `FolderStatus` for [Folder status](data-model.md#folder-status). The links point to the field definitions in those sections.

## Phase 1 — Setup

**Goal** — Establish the baseline and confirm the next migration number.

- [X] T001 Check the [build prerequisites](quickstart.md#build-and-run-focused-checks) for `src/Runarr.sln` and `package.json`. Build the current tree and record existing failures before edits. Check tracked and untracked migrations including `src/NzbDrone.Core/Datastore/Migration/051_pending_cleanup.cs`. Use `052` below if still next, otherwise adjust the new filename and migration number together.

## Phase 2 — Foundational prerequisites

**Goal** — Provide the shared storage used by all three stories.

- [X] T002 Add fresh-install and upgrade checks in `src/NzbDrone.Core.Test/RootFolderTests/RootFolderMigrationFixture.cs` using the migration harness. Verify an empty root list, preserved existing jobs and applications, and the [saved root schema](data-model.md#saved-root) on SQLite and PostgreSQL.
- [X] T003 [P] Create `src/NzbDrone.Core/Datastore/Migration/052_add_root_folders.cs` with `TableForModel` in the main database. Apply [`SavedRoot.Id`](data-model.md#saved-root), [`SavedRoot.Path`](data-model.md#saved-root) and [`SavedRoot.PathKey`](data-model.md#saved-root).
- [X] T004 [P] Define the saved model in `src/NzbDrone.Core/RootFolders/RootFolder.cs` and register it in `src/NzbDrone.Core/Datastore/TableMapping.cs`. Map [`SavedRoot.Id`](data-model.md#saved-root), [`SavedRoot.Path`](data-model.md#saved-root) and [`SavedRoot.PathKey`](data-model.md#saved-root).

**Checkpoint** — Run the migration fixture on both databases before starting US1.

## Phase 3 — US1 · Register media roots (P1, MVP)

**Goal** — Let operators add and list local roots from both Settings entry points without a connected application. Covers FR-001 through FR-004 and FR-009 for load and create.

**Independent test** — From an empty list, add two known roots in one minute, including a read-only directory. Restart and find both exactly once. Cancel the picker and try each invalid input from SC-003. The saved list stays unchanged (SC-001, SC-003).

### Acceptance checks

- [X] T005 [P] [US1] Add `src/NzbDrone.Core.Test/RootFolderTests/RootFolderRepositoryFixture.cs` to exercise round trips, distinct roots and simultaneous inserts for one comparison key on both databases. Verify one winner, a duplicate result and propagation of unrelated errors.
- [X] T006 [P] [US1] Add `src/NzbDrone.Core.Test/RootFolderTests/RootFolderServiceFixture.cs` for the [identity cases](data-model.md#validation-and-identity), empty and populated read-only roots, failed and stalled reads, and no disk writes. Include Windows drive and share roots, Unix case variants and trailing separators.
- [X] T007 [P] [US1] Cover [GET and POST](contracts/rootfolder.md) in `src/NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs`. Check authentication, empty and sorted lists, creation and Location, item lookup and missing ID, ignored attempts to supply server fields, invalid inputs and the concurrent duplicate response.
- [X] T008 [P] [US1] Cover [navigation and add](contracts/settings.md) in `src/NzbDrone.Automation.Test/MainPagesTest.cs`. Exercise both entry points, the empty list, folder browsing, typing, cancellation, duplicate feedback, repeated Enter and reload with no configured apps.

### Implementation

- [X] T009 [P] [US1] Implement reads and the [atomic insert](data-model.md#validation-and-identity) in `src/NzbDrone.Core/RootFolders/RootFolderRepository.cs` using the basic repository and parameterized Dapper query. Return the assigned [`SavedRoot.Id`](data-model.md#saved-root) or identify a conflict on [`SavedRoot.PathKey`](data-model.md#saved-root).
- [X] T010 [P] [US1] Add English navigation, overview summary, page, picker, path, loading, stale-list, retry and add-error text to `src/NzbDrone.Core/Localization/Core/en.json`. Reuse existing keys where available.
- [X] T011 [US1] Implement `IRootFolderService` and its singleton implementation in `src/NzbDrone.Core/RootFolders/RootFolderService.cs`. Normalize [`SavedRoot.Path`](data-model.md#saved-root) and derive [`SavedRoot.PathKey`](data-model.md#saved-root) using the [identity rules](data-model.md#validation-and-identity). Use `FolderEmpty` for [`FolderStatus.accessible`](data-model.md#folder-status) outside database operations. Use the [plan](plan.md) for bounded, shared reads on add, list and detail. Return safe field errors for failed adds and retain unreadable saved rows.
- [X] T012 [US1] Define the create request and response mapping in `src/Runarr.Api.V1/RootFolders/RootFolderResource.cs` using the [create contract](contracts/rootfolder.md#create). Map [`SavedRoot.Id`](data-model.md#saved-root), [`SavedRoot.Path`](data-model.md#saved-root) and [`FolderStatus.accessible`](data-model.md#folder-status). Keep the comparison key internal.
- [X] T013 [US1] Add authenticated, uncached async list, detail and create actions to `src/Runarr.Api.V1/RootFolders/RootFolderController.cs`. Follow the [v1 contract](contracts/rootfolder.md), including path order, validation arrays, response annotations and `CreatedAtAction` using the prior observation.
- [X] T014 [US1] Build `frontend/src/Settings/MediaManagement/MediaManagement.tsx` and `frontend/src/Settings/MediaManagement/MediaManagement.css`. Use the Settings toolbar with Save hidden, one Root Folders table, full wrapping paths, `FileBrowserModal` and page-local `createAjaxRequest` calls. Implement [load, retry and add behavior](contracts/settings.md), including stale response guards, focus return, single submission and ordered updates after success. Generate the CSS declaration through the existing build.
- [X] T015 [US1] Register `/settings/mediamanagement` in `frontend/src/App/AppRoutes.tsx` and link it from `frontend/src/Settings/Settings.js` and `frontend/src/Components/Page/Sidebar/PageSidebar.js` under the existing access and URL-base rules.

**Checkpoint** — Run T005–T008 and the registration and rejection steps in [quickstart.md](quickstart.md). Verify restart persistence and recovery from failed list and create requests.

## Phase 4 — US2 · Check availability and free space (P2)

**Goal** — Show current storage status without allowing one stalled directory to block the rest. Covers FR-005 and the status portion of FR-006.

**Independent test** — Start with three saved roots. Stall one read, identify its row and use the other two within ten seconds. Restore access and refresh once. Separately check unknown space and a full volume (SC-002).

### Acceptance checks

- [X] T016 [P] [US2] Extend `src/NzbDrone.Core.Test/RootFolderTests/RootFolderServiceFixture.cs` with controllable read and space calls. Test the shared deadline, four-operation limit across requests, coalescing, expired waiters, late faults, saturation, recovery and the [status matrix](data-model.md#folder-status).
- [X] T017 [P] [US2] Extend `src/NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs` for the [response shapes](contracts/rootfolder.md#list-and-detail) on create, list and detail. Verify space on a readable test volume, retained identity through loss and recovery, and failure isolation. In a separate in-process fixture named `RootFolderFixtureResourceTests` in the same file, serialize controlled observations through the resource mapper and Runarr JSON settings to distinguish omitted space from zero.
- [X] T018 [P] [US2] Extend `src/NzbDrone.Automation.Test/MainPagesTest.cs` to verify the [status columns](contracts/settings.md#navigation-and-list), readable byte units, unavailable text, a dash for unknown space and recovery on reload without adding a second entry.

### Implementation

- [X] T019 [US2] Extend `src/NzbDrone.Core/RootFolders/RootFolderService.cs` with `GetAvailableSpace` after a successful read. Apply [`FolderStatus.accessible`](data-model.md#folder-status) and [`FolderStatus.freeSpace`](data-model.md#folder-status) across both stages. Share the five-second budget and four slots across stages, coalesce by path and stage, discard expired queued work and hold each slot until actual completion. Observe late faults and return fixed snapshots.
- [X] T020 [P] [US2] Map [`FolderStatus.freeSpace`](data-model.md#folder-status) in `src/Runarr.Api.V1/RootFolders/RootFolderResource.cs` for all three response paths using the existing JSON defaults.
- [X] T021 [P] [US2] Add Free Space and Unavailable translations to `src/NzbDrone.Core/Localization/Core/en.json`.
- [X] T022 [US2] Render the [status columns](contracts/settings.md#navigation-and-list) in `frontend/src/Settings/MediaManagement/MediaManagement.tsx` and adjust `frontend/src/Settings/MediaManagement/MediaManagement.css`. Check for missing space before calling `formatBytes`. Keep unavailable paths visible and update each row by ID on reload.

**Checkpoint** — Run T016–T018 and the SC-002 outage and recovery scenarios. Confirm that a space-only failure leaves a readable directory accessible.

## Phase 5 — US3 · Stop tracking a folder safely (P3)

**Goal** — Remove a registration after confirmation while preserving files and remote cleanup safeguards. Covers FR-004, FR-006 through FR-009.

**Independent test** — With two saved roots, cancel and confirm removal for accessible and offline paths. Restart, compare the remaining entries and file checksums, and replay the same simulated protected transfer (SC-004).

### Acceptance checks

- [X] T023 [P] [US3] Extend `src/NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs` for the [DELETE contract](contracts/rootfolder.md). Verify authentication, empty success body, missing and repeated IDs, removal while offline, unchanged sibling roots and intact files.
- [X] T024 [P] [US3] Extend `src/NzbDrone.Automation.Test/MainPagesTest.cs` for the [removal flow](contracts/settings.md#add-and-remove). Verify path-specific labels, confirmation copy, cancellation, keyboard focus, duplicate submission prevention and the result after reload.
- [X] T025 [P] [US3] Extend `src/NzbDrone.Core.Test/RootFolderTests/RootFolderServiceFixture.cs` to remove a root during a held probe. Assert no disk operations from deletion, no resurrection on late completion and no false success on repository failure.
- [X] T026 [P] [US3] Extend `src/NzbDrone.Core.Test/JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs` to replay a protected transfer before local registration, while registered and after removal. Compare settings, Sonarr requests and cleanup decisions with both valid and failed remote root reads. Use fakes and assert no remote writes.

### Implementation

- [X] T027 [P] [US3] Add parameterized removal by [`SavedRoot.Id`](data-model.md#saved-root) in `src/NzbDrone.Core/RootFolders/RootFolderRepository.cs`. Use the affected row count for the [removal outcome](data-model.md#lifecycle).
- [X] T028 [P] [US3] Add the path-specific accessible name, confirmation title, file preservation message and deletion failure text to `src/NzbDrone.Core/Localization/Core/en.json`.
- [X] T029 [US3] Expose removal through `IRootFolderService` in `src/NzbDrone.Core/RootFolders/RootFolderService.cs`. Dispatch directly to the repository without a status lookup, disk access or calls to connected applications.
- [X] T030 [US3] Add authenticated DELETE and response annotations in `src/Runarr.Api.V1/RootFolders/RootFolderController.cs`. Map the service result to the [documented responses](contracts/rootfolder.md) and propagate unexpected persistence failures.
- [X] T031 [US3] Add `IconButton` and `ConfirmModal` to `frontend/src/Settings/MediaManagement/MediaManagement.tsx` for every row. Follow the [removal contract](contracts/settings.md#add-and-remove), request a text response, guard pending clicks and Enter, restore focus and reconcile stale or uncertain results before retrying.

**Checkpoint** — Run T023–T026 and SC-004. Verify that a confirmed removal changes only the chosen registration, including during an outage.

## Phase 6 — Polish and cross-cutting concerns

- [X] T032 [P] Document Settings → Media Management in `docs/index.md`. Explain operator-provided mounts, read-only support, status indicators, record-only removal and the independence of Sonarr cleanup.
- [X] T033 [P] Regenerate `src/Runarr.Api.V1/openapi.json` from the debug host’s `/docs/v1/openapi.json`. Verify both routes, all four operations, response codes and examples against [the contract](contracts/rootfolder.md). Preserve unrelated workspace changes.
- [X] T034 Run the full [validation guide](quickstart.md) and record results and any unverified cases in `specs/007-manage-root-folders/quickstart.md`. Require nonzero fixture counts, check both databases and host path conventions, exercise keyboard navigation at desktop and 375 px, and verify retries, timing, file integrity and cleanup isolation.

## Dependencies and execution order

```text
Setup T001 → Foundation T002–T004 → US1 T005–T015 (MVP)
                                      ├─ US2 T016–T022 ─┐
                                      └─ US3 T023–T031 ─┴─ Polish T032–T034
```

US2 and US3 each need US1’s saved rows, service and page. Removal works by ID even without space reporting. Deliver US2 before US3 to avoid concurrent edits to the service, page, catalog and shared fixtures. Finish both before generating the final schema and running T034.

### Parallel examples

| Phase | Independent tasks | Join point |
| --- | --- | --- |
| Foundation | After T002, write the migration (T003) and model mapping (T004) separately. | Run T002 before US1. |
| US1 | Write T005–T008 in separate fixtures. Then work on the repository (T009) and translations (T010) together. | Continue with T011–T015. |
| US2 | Write T016–T018 independently. After T019, map the response (T020) alongside localization (T021). | Integrate both in T022. |
| US3 | Write T023–T026 independently. Then implement removal storage (T027) alongside confirmation text (T028). | Continue with T029–T031. |
| Polish | Write documentation (T032) while reviewing the generated schema (T033). | Run T034 after both. |

## Implementation strategy

1. **MVP** — Complete phases 1–3. Demonstrate independent registration, validation and restart persistence with no apps configured.
2. **Status** — Complete phase 4 and repeat registration checks with a stalled mount.
3. **Removal and release checks** — Complete phases 5–6. Run integration and browser harnesses sequentially in isolation because they share local ports and process management. Keep the feature out of production job logic.
