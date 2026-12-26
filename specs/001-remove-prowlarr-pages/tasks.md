---
description: "Implementation tasks for the Runarr boilerplate and Jobs home page"
---

# Tasks: Strip Prowlarr features and make Jobs home

**Input** — [Specification](spec.md), [plan](plan.md), [research](research.md), [data model](data-model.md), [navigation and services](contracts/surface.md), [connections](contracts/connections.md) and [validation guide](quickstart.md).

## Format and paths

IDs give the default execution order. A group marked `[P]` can run together once the preceding steps are complete. Story numbers match the specification. US3 precedes US2 so the seven app providers can stop using indexers before the indexer services disappear.

Paths start at the repository root. After T001, use the aligned Runarr paths. Each task includes removing its obsolete callers, imports and fixtures. Adapt existing coverage with the owning change and use the independent checks below. Field citations use the record and field descriptions in the linked data model.

## Phase 1: Setup

**Purpose** — Restore the build paths and record a baseline before changing behavior.

- [X] T001 Align `src/Prowlarr.sln` with `src/Runarr.sln`, rename the 24 Prowlarr project files and four Prowlarr project directories to the paths in the solution, and fix referenced icons in `src/NzbDrone.Host/Prowlarr.ico` and `src/NzbDrone/Resources/Prowlarr.ico`. Check every project reference against `src/Directory.Build.props` while preserving the NzbDrone namespaces and provider identities.
- [X] T002 [P] Build `src/Runarr.sln` in Debug with the SDK pinned in `global.json` and the output layout in [quickstart.md](quickstart.md). Check the console host and test assemblies resolve. Record unrelated baseline failures separately.
- [X] T003 [P] Install from `yarn.lock` using Yarn Classic and run the lint and production build scripts in `package.json`. Confirm `frontend/build/webpack.config.js` emits `_output/UI/index.html`.

## Phase 2: Foundational prerequisites

**Purpose** — Establish a reproducible starting point for fresh installations and upgrades.

- [X] T004 Start the baseline Debug host from `src/NzbDrone.Console/Runarr.Console.csproj` in isolation following `specs/001-remove-prowlarr-pages/quickstart.md`. Record pre-change suite results, routes and startup requests. Save a stopped, disposable version 044 installation matching the [upgrade fixture](data-model.md#upgrade-fixture) with synthetic credentials and controlled remote responders.

**Checkpoint** — The host and UI load together. Keep the original fixture unchanged and use copies for each upgrade check. Run browser automation only on an isolated host because the runner stops other Runarr processes.

## Phase 3: User Story 1 — Start on Jobs (P1, MVP)

**Goal** — Make the empty Jobs page usable at home without waiting for Prowlarr data. Covers FR-001, FR-002 and the main navigation in FR-003.

**Independent check** — On desktop and mobile, complete sign-in, open the root, reload and return via the logo with and without a URL base. Expect Jobs active, only Jobs, Settings and System in the main menu, no setup prompts and a separate System → Tasks page. Block retired requests and verify Jobs still renders.

- [X] T005 [P] [US1] Create `frontend/src/Jobs/Jobs.tsx` with PageContent, a visible heading and accessible empty state. Add the title and empty message to `src/NzbDrone.Core/Localization/Core/en.json`. Keep this page free of job controls, sample rows and service calls.
- [X] T006 [P] [US1] Replace the first group in `frontend/src/Components/Page/Sidebar/PageSidebar.js` with Jobs at the root. Remove the Stats, Search and History entries, keep Settings and System, and preserve mobile and active-item behavior.
- [X] T007 [P] [US1] Remove indexer, status, category, profile and retired filter requests, readiness gates and error props in `frontend/src/Components/Page/PageConnector.js` and `frontend/src/Components/Page/ErrorPage.js`. Retain shared configuration, sign-in and error handling. Keep app checks off the startup path.
- [X] T008 [US1] Mount Jobs at the exact root in `frontend/src/App/AppRoutes.tsx`, remove Stats, Search and History routes, and keep base-path redirects, missing-page behavior and the existing logo destination. Replace MovieNavIcon and IndexerIndex expectations in `src/NzbDrone.Automation.Test/PageModel/PageBase.cs` and `src/NzbDrone.Automation.Test/MainPagesTest.cs`.

**Checkpoint** — Demonstrate SC-001. This is a navigation MVP. Backend removal is still pending.

## Phase 4: User Story 3 — Keep app connections (P1)

**Goal** — Preserve connection management and read-only validation while removing app synchronization. Covers FR-005, FR-009 and FR-010.

**Independent check** — Use all seven provider types with controlled responders. Upgrade and restart, add a connection, edit it without re-entering masked credentials, apply tags, test individually and in a mixed batch, then delete locally. Include a previously disabled row, invalid credentials, an offline app and a malformed response. Expect a result per ID, only allowed status reads, no secrets in failures and no remote changes.

- [X] T009 [US3] Add `src/NzbDrone.Core/Datastore/Migration/045_application_sync_level_default.cs` following [data-model.md — `Applications.SyncLevel`](data-model.md#migration-and-compatibility) and cover it in `src/NzbDrone.Core.Test/Datastore/Migration/045_application_sync_level_defaultFixture.cs` using `src/NzbDrone.Core.Test/Framework/MigrationTest.cs`. Exercise fresh and 044 databases, SQLite table rebuilds, PostgreSQL, new inserts and restart. Leave earlier migrations intact.
- [X] T010 [US3] Remove the sync service, event subscriptions, mapping service and command starting at `src/NzbDrone.Core/Applications/ApplicationService.cs`. Remove the sync schedule in `src/NzbDrone.Core/Jobs/TaskManager.cs` and the mapping registration in `src/NzbDrone.Core/Datastore/TableMapping.cs`. Remove the map types when the provider constructors stop using them in T012–T014. Ensure edits, deletion and key rotation cannot trigger remote writes.
- [X] T011 [US3] Reduce `src/NzbDrone.Core/Applications/IApplication.cs`, `src/NzbDrone.Core/Applications/IApplicationSettings.cs`, `src/NzbDrone.Core/Applications/ApplicationBase.cs` and `src/NzbDrone.Core/Applications/ApplicationDefinition.cs` to connection behavior. Remove sync defaults and indexer dependencies. Apply [data-model.md — `App connection.ID`, `App connection.name`, `App connection.implementation`, `App connection.config contract`, `App connection.settings`, `App connection.tag IDs`](data-model.md#retained-data) and [data-model.md — `App connection.eligibility`](data-model.md#migration-and-compatibility).
- [X] T012 [P] [US3] Convert the providers, settings and proxies at `src/NzbDrone.Core/Applications/Sonarr/SonarrV3Proxy.cs`, `src/NzbDrone.Core/Applications/Radarr/RadarrV3Proxy.cs` and `src/NzbDrone.Core/Applications/Whisparr/WhisparrV3Proxy.cs` to the [v3 status checks](contracts/connections.md#outbound-requests). Remove indexer models, test indexers, schema caches, sync options and mutation code in these directories.
- [X] T013 [P] [US3] Convert the providers, settings and proxies at `src/NzbDrone.Core/Applications/Lidarr/LidarrV1Proxy.cs` and `src/NzbDrone.Core/Applications/Readarr/ReadarrV1Proxy.cs` to the [v1 status checks](contracts/connections.md#outbound-requests). Remove indexer models, schema lookups, sync options and remote mutations from both providers.
- [X] T014 [P] [US3] Keep only authenticated version reads in `src/NzbDrone.Core/Applications/Mylar/MylarV3Proxy.cs` and `src/NzbDrone.Core/Applications/LazyLibrarian/LazyLibrarianV1Proxy.cs` per [connections.md](contracts/connections.md#outbound-requests). Remove follow-up provider lists, sync validation, indexer models and writes from both implementations.
- [X] T015 [US3] Check all seven settings validators and request builders against [data-model.md — `Connection settings.Base URL`, `Connection settings.API key`, `Connection settings.basic auth username`, `Connection settings.password`](data-model.md#retained-data). Preserve masking and edit/test restoration in `src/Runarr.Http/ClientSchema/SchemaBuilder.cs`. Sanitize validation errors and logs including query keys, prevent credential forwarding across origins and reject unusable responses.
- [X] T016 [US3] Remove sync filtering in `src/NzbDrone.Core/Applications/ApplicationFactory.cs`. Preserve saved test outcomes and orphan cleanup through `src/NzbDrone.Core/Applications/ApplicationStatusService.cs` and `src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupOrphanedApplicationStatus.cs` per [data-model.md — `Application status.connection ID`, `Application status.test result`](data-model.md#retained-data).
- [X] T017 [US3] Strip sync fields from `src/Runarr.Api.V1/Applications/ApplicationResource.cs` and `src/Runarr.Api.V1/Applications/ApplicationBulkResource.cs`. Keep schema, local CRUD, bulk tags and deletion per [connections.md](contracts/connections.md). Remove the sync enum after its last caller is gone.
- [X] T018 [US3] Adapt `src/Runarr.Api.V1/Applications/ApplicationController.cs` and `src/Runarr.Api.V1/ProviderControllerBase.cs` for app-only Test All selection and local validation. Follow the [batch response contract](contracts/connections.md), including HTTP 200 and 400 arrays. Make sure per-app exceptions cannot abort the batch. Keep notification tests unchanged.
- [X] T019 [P] [US3] Remove the sync toolbar action, profile section, sync-level fields and bulk sync editing in `frontend/src/Settings/Applications/ApplicationSettings.tsx`, `frontend/src/Settings/Applications/Applications/EditApplicationModalContent.js`, `frontend/src/Settings/Applications/Applications/Manage/ManageApplicationsModalContent.tsx` and `frontend/src/typings/Application.ts`. Remove the matching labels from app cards and rows, and keep tag editing, Test, Test All and deletion.
- [X] T020 [P] [US3] Handle both batch result arrays and transport errors in `frontend/src/Store/Actions/Creators/createTestAllProvidersHandler.js` and `frontend/src/Store/Actions/Settings/applications.js`. Apply [data-model.md — `Connection test results.connection ID`, `Connection test results.persistence`](data-model.md#migration-and-compatibility) and preserve other provider behavior.
- [X] T021 [US3] Present per-app outcomes in `frontend/src/Settings/Applications/Applications/Application.js` through `frontend/src/Settings/Applications/Applications/ApplicationsConnector.js` and `frontend/src/Settings/Applications/Applications/Applications.js`. Remove sync-derived link gating and distinguish an unsuccessful request from a completed batch with failures.

**Checkpoint** — Demonstrate SC-006 on both database engines. Confirm that app configuration and tests no longer need any indexer functionality.

## Phase 5: User Story 2 — Run without Prowlarr services (P1)

**Goal** — Eliminate the retired services, entry points and background activity while keeping the administration services operational. Covers FR-004 through FR-007 and the backend portion of SC-003.

**Independent check** — Start a fresh instance and an upgraded copy. Exercise maintenance, health, key rotation, reconnect and two starts with controlled due times. Probe every retired route and command as an authorized client using [surface.md](contracts/surface.md#external-clients). Expect client errors, no HTML success for numeric aliases, no retired tasks or outbound traffic, and working general commands.

- [X] T022 [P] [US2] Remove retired registrations, relationships and release-specific converters in `src/NzbDrone.Core/Datastore/TableMapping.cs` per [data-model.md](data-model.md#migration-and-compatibility). Keep provider settings, application status, notification status, commands and update history mapped.
- [X] T023 [P] [US2] Remove the activity-history dependency and its optional activity parameter in `src/NzbDrone.Core/Analytics/AnalyticsService.cs` and both request paths in `src/NzbDrone.Core/Update/UpdatePackageProvider.cs`. Preserve update checks and unrelated analytics preferences.
- [X] T024 [P] [US2] Remove history cleanup and definition updates in `src/NzbDrone.Core/Jobs/TaskManager.cs`. Reconcile old schedules and handle obsolete stored commands through `src/NzbDrone.Core/Datastore/Converters/CommandConverter.cs` and `src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs` per [data-model.md — `Scheduled task and command.task type`, `Scheduled task and command.schedule`, `Scheduled task and command.command ID`, `Scheduled task and command.serialized body`, `Scheduled task and command.status`](data-model.md#retained-data). Exercise replay through `src/NzbDrone.Core.Test/Messaging/Commands/CommandQueueManagerFixture.cs` and `src/NzbDrone.Core.Test/Datastore/Converters/CommandConverterFixture.cs`.
- [X] T025 [P] [US2] Detach retired providers from `src/NzbDrone.Core/Tags/TagService.cs`, `src/NzbDrone.Core/Tags/TagDetails.cs`, `src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupUnusedTags.cs` and `src/Runarr.Api.V1/Tags/TagDetailsResource.cs`. Apply [data-model.md — `Tag.ID`, `Tag.label`, `Tag.applications`, `Tag.notifications`](data-model.md#retained-data) consistently to usage, deletion and housekeeping, including `src/NzbDrone.Core.Test/Housekeeping/Housekeepers/CleanupUnusedTagsFixture.cs`.
- [X] T026 [P] [US2] Remove grab triggers, message types and handlers from `src/NzbDrone.Core/Notifications/NotificationDefinition.cs`, `src/NzbDrone.Core/Notifications/INotification.cs`, `src/NzbDrone.Core/Notifications/NotificationService.cs`, the factory, base and concrete providers, and `src/Runarr.Api.V1/Notifications/NotificationResource.cs`. Apply [data-model.md — `Notification.provider settings`, `Notification.tags`, `Notification.health issue`, `Notification.warning inclusion`, `Notification.health recovery`, `Notification.application update`, `Notification.grab`, `Notification.manual-grab`](data-model.md#retained-data) to existing and new definitions.
- [X] T027 [US2] Remove definition, indexer, proxy and download client checks starting at `src/NzbDrone.Core/HealthCheck/Checks/IndexerCheck.cs` and `src/NzbDrone.Core/HealthCheck/Checks/OutdatedDefinitionCheck.cs`. Remove retired orphan and timestamp cleanup from `src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupOrphanedHistoryItems.cs` and its indexer and client counterparts. Preserve general proxy and retained provider checks.
- [X] T028 [US2] Delete sync profile seeding, retired validators and obsolete settings from `src/NzbDrone.Core/Profiles/AppSyncProfileService.cs`, `src/NzbDrone.Core/Validation/AppProfileExistsValidator.cs`, `src/NzbDrone.Core/Validation/DownloadClientExistsValidator.cs`, `src/NzbDrone.Core/Configuration/IConfigService.cs` and `src/NzbDrone.Core/Configuration/ConfigService.cs`. Remove corresponding properties in `src/Runarr.Api.V1/Config/DevelopmentConfigResource.cs` and the controller and resource rooted at `src/Runarr.Api.V1/Config/DownloadClientConfigController.cs`.
- [X] T029 [US2] Remove the retired controller families, schemas, resources and realtime publishers listed in [surface.md](contracts/surface.md#external-clients) from the source tree of `src/Runarr.Api.V1/Runarr.Api.V1.csproj`, including `src/Runarr.Api.V1/Indexers/NewznabController.cs`, `src/Runarr.Api.V1/Profiles/App/AppProfileController.cs` and `src/Runarr.Api.V1/CustomFilters/CustomFilterController.cs`. Keep the shared provider base and Apps routes.
- [X] T030 [US2] Delete release search, grab and dispatch, download clients, indexer statistics and activity recording with their events, commands and repositories starting at `src/NzbDrone.Core/IndexerSearch/ReleaseSearchService.cs`, `src/NzbDrone.Core/Download/DownloadService.cs`, `src/NzbDrone.Core/IndexerStats/IndexerStatisticsService.cs` and `src/NzbDrone.Core/History/HistoryService.cs`. Preserve `src/NzbDrone.Core/Update/History/UpdateHistory.cs`.
- [X] T031 [US2] Delete the indexer and proxy implementations, definition updater, remaining profiles and custom filter services rooted at `src/NzbDrone.Core/Indexers/IndexerFactory.cs`, `src/NzbDrone.Core/IndexerProxies/IndexerProxyService.cs`, `src/NzbDrone.Core/IndexerVersions/IndexerDefinitionUpdateService.cs` and `src/NzbDrone.Core/CustomFilters/CustomFilterService.cs`. Remove exclusive parser types, validators and references in `src/NzbDrone.Core/Runarr.Core.csproj`. Verify startup discovery has no retired implementations.
- [X] T032 [P] [US2] Handle missing command types before deserialization or enqueue in `src/Runarr.Api.V1/Commands/CommandController.cs` and adapt `src/NzbDrone.Integration.Test/ApiTests/CommandFixture.cs` to distinguish retired commands from CheckHealth.
- [X] T033 [P] [US2] Exclude only the retired numeric feed and download aliases from UI fallback in `src/Runarr.Http/Frontend/Mappers/IndexHtmlMapper.cs`. Keep normal browser paths, auth and configured base paths intact.
- [X] T034 [US2] Remove retired setup, clients and fixtures from `src/NzbDrone.Integration.Test/IntegrationTest.cs` and `src/NzbDrone.Integration.Test/IntegrationTestBase.cs`. Update the affected core fixtures and parser benchmarks in `src/Runarr.Benchmark.Test/Program.cs` and its project. Preserve historical migration coverage and confirm `src/Runarr.sln` builds with all retained suites.
- [X] T035 [US2] Remove retired realtime subscriptions and reconnect fetches in `frontend/src/Components/SignalRConnector.js`, proxy loads in `frontend/src/Settings/Tags/TagsConnector.js` and retired health actions in `frontend/src/System/Status/Health/Health.tsx`. Retain application status, notifications, general commands and refreshes.

**Checkpoint** — Verify SC-003 against the running host and runtime route list. The final phase compares the regenerated document. Do not release until the remaining administration UI is aligned.

## Phase 6: User Story 4 — Use the remaining administration tools (P2)

**Goal** — Finish removing retired views and controls and verify the retained administration workflows. Covers FR-003, FR-007 and FR-008.

**Independent check** — Follow [surface.md](contracts/surface.md#browser) on both screen sizes. Open each remaining Settings and System destination. Save a preference, sort Apps, filter Events, inspect tags, compare grab-only and mixed notifications, then refresh all five retired bookmarks with query strings. Verify the missing-page view, functioning navigation, no stale controls or requests, and unchanged delivery of retained events.

- [X] T036 [P] [US4] Remove Indexers and Download Clients from `frontend/src/Settings/Settings.js`, `frontend/src/Components/Page/Sidebar/PageSidebar.js` and `frontend/src/App/AppRoutes.tsx`. Remove stale health links in `frontend/src/System/Status/Health/HealthItemLink.tsx` and indexer logging in `frontend/src/Settings/Development/DevelopmentSettings.js`. Keep the five remaining listed categories, including Apps, accessible through their existing links.
- [X] T037 [P] [US4] Remove the indexer search box and dedicated header files from `frontend/src/Components/Page/Header/PageHeader.js`, its obsolete styling from `frontend/src/Components/Page/Header/PageHeader.css` and search bindings and help entries from `frontend/src/Components/keyboardShortcuts.js`. Preserve navigation, shortcut help and Settings save.
- [X] T038 [P] [US4] Update `frontend/src/App/State/TagsAppState.ts`, `frontend/src/Settings/Tags/Tag.js` and `frontend/src/Settings/Tags/Details/TagDetailsModalContentConnector.js` with its view to show only retained references and enforce usage from [data-model.md — `Tag.applications`, `Tag.notifications`](data-model.md#retained-data).
- [X] T039 [P] [US4] Remove grab defaults, controls and enabled-state checks from `frontend/src/Store/Actions/Settings/notifications.js`, `frontend/src/Settings/Notifications/Notifications/NotificationEventItems.js` and `frontend/src/Settings/Notifications/Notifications/Notification.js` per [data-model.md — `Notification.grab`, `Notification.manual-grab`](data-model.md#retained-data). Check the edit dialog and inactive state without enabling other subscriptions.
- [X] T040 [US4] Remove retired custom filter lookups from `frontend/src/Store/Selectors/createClientSideCollectionSelector.js` and `frontend/src/Store/Actions/Creators/createFetchServerSideCollectionHandler.js`. Keep Apps sorting and built-in event filters. Remove obsolete form cases, filter builders and selectors starting at `frontend/src/Components/Form/FormInputGroup.js` and `frontend/src/Components/Filter/Builder/FilterBuilderRow.js`.
- [X] T041 [US4] Delete the disconnected view trees rooted at `frontend/src/Indexer/Index/IndexerIndex.tsx`, `frontend/src/Search/SearchIndexConnector.js`, `frontend/src/History/HistoryConnector.js`, `frontend/src/Settings/Indexers/IndexerSettings.js`, `frontend/src/Settings/Profiles/App/AppProfilesConnector.js` and `frontend/src/Settings/DownloadClients/DownloadClientSettings.js`. Remove their actions, selectors, types, commands and state from `frontend/src/Store/Actions/index.js`, `frontend/src/Store/Actions/settingsActions.js`, `frontend/src/App/State/AppState.ts`, `frontend/src/App/State/SettingsAppState.ts` and `frontend/src/Commands/commandNames.js`.
- [X] T042 [US4] Handle missing browser state and drop obsolete history, releases, indexerIndex and indexerStats slices in `frontend/src/Store/Migrators/migrate.js` before the merge in `frontend/src/Store/Middleware/createPersistState.js` per [data-model.md — `Client.persisted page slices`, `Client.preferences`](data-model.md#migration-and-compatibility). Verify a pre-change browser profile loads cleanly after reload and reconnect.

**Checkpoint** — Demonstrate SC-002, SC-004 and SC-005. Recheck Jobs and the Apps screen with an offline connection.

## Phase 7: Polish and cross-cutting concerns

- [X] T043 Remove stale descriptions and unused translation keys, update the Apps summary and check Jobs labels in `src/NzbDrone.Core/Localization/Core/en.json` and the other locale files. Review retained links and references against `specs/001-remove-prowlarr-pages/contracts/surface.md`.
- [X] T044 Regenerate `src/Runarr.Api.V1/openapi.json` from the Debug host configured by `src/NzbDrone.Host/Startup.cs`. Compare runtime routes, paths and schemas with both contracts. Confirm no retired operations remain and connection, notification and tag resources match the design.
- [X] T045 Run the build, lint, production bundle, NUnit suites, isolated browser checks and acceptance scenarios in `specs/001-remove-prowlarr-pages/quickstart.md`. Check nonzero test counts, both database engines, controlled network traces, clean and upgraded starts, and SC-001 through SC-006. Report failures against the baseline and correct regressions.

## Dependencies and execution order

```text
Setup → Baseline ┬→ US1 Jobs ─┐
                 └→ US3 Apps ─┴→ US2 Services → US4 Administration → Polish
```

- Finish T001 before building either side. T004 needs both builds. Use a separate copy of the fixture for each run.
- US1 and US3 can start after T004. US2 depends on US3 because the old application providers call indexer services. Complete US1 before checking US2 startup behavior in the browser.
- US4 uses the final service responses and the new home route. Complete all four stories before regenerating OpenAPI and running release checks.
- Within a phase, finish each consecutive group of parallel tasks before continuing with the next serial task. Validate the integrated phase before moving on.

## Parallel examples

| Story | Independent work |
|---|---|
| US1 | T005 builds the view while T006 updates the menu and T007 removes startup gates. Join at T008. |
| US3 | After T011, split the provider directories across T012–T014. After T018, T019 and T020 can proceed together. |
| US2 | T022–T026 cover separate mappings, analytics, scheduling, tags and notifications. T032 and T033 change different HTTP entry points. |
| US4 | T036–T039 cover navigation, the header, tags and notifications in separate files. Join before removing shared state. |

## Implementation strategy

1. **MVP** — Complete T001–T008 and demonstrate the Jobs landing page. No job creation, scheduling or execution is included.
2. **Preserve connections** — Complete US3 before cutting backend dependencies. Compare saved connections before and after upgrade.
3. **Remove retired services and finish administration** — Integrate US2 and US4, then run the final checks. Keep old data inert and remote configurations untouched.
