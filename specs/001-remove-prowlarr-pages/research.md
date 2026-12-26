# Phase 0 research

The evidence below comes from this checkout. Paths use the names on disk before the build path corrections.

## 1. Establish a buildable baseline

**Decision** Align the solution, project filenames, project directories and required icons with the Runarr paths already in the build. Keep the NzbDrone namespaces and provider names.

**Rationale** `src/Prowlarr.sln` references 26 projects. Only the two ServiceHelpers files resolve. All 24 missing paths have a Prowlarr counterpart. `src/Directory.Build.props` keys assembly output, analyzers and test paths off project names. The project references, `build.sh` and `docs.sh` expect Runarr. Capture a working Debug build before removing features.

**Alternatives considered** Changing only the solution filename leaves broken references. A repository-wide rename risks altering serialized names and unrelated packaging.

## 2. Keep Jobs independent of the removed pages

**Decision** Render a small localized page at the existing exact root. Remove the retired requests from startup, realtime updates and persisted state in the same change as the navigation.

**Rationale** `frontend/src/Components/Page/PageConnector.js` waits for app profiles, indexers, status and categories. `Components/SignalRConnector.js` refreshes them after reconnect. `Store/Middleware/createPersistState.js` merges old state. The header, Settings overview, tag details, developer settings and System health actions offer other ways into deleted features. Apps sorting and System Events filtering share collection selectors.

**Alternatives considered** Hiding menu entries leaves live requests and direct links. A Jobs service would add work outside the empty landing page.

## 3. Keep the seven existing app providers

**Decision** Preserve each provider and its settings identity. Reduce `IApplication`, `ApplicationBase` and the existing proxies to connection management and authenticated status checks. Reuse each provider's `GetStatus` and request builder. See the [connection contract](contracts/connections.md).

**Rationale** Five providers build test indexers. Mylar and LazyLibrarian already request a version but then list providers. The shared `ProviderFactory` can remove definitions whose implementation disappears. `ProviderRepository` resolves settings by contract name. The application service also syncs on edits and key rotation. Removing only the timer leaves remote writes.

**Alternatives considered** A replacement generic connector risks losing settings. Retaining sync behind a switch violates the removal requirement.

## 4. Make Test All account for every saved app

**Decision** Keep the existing result format. Provide an app-specific way to include every saved row, validate it locally, then call the read-only test for each valid row. Show successes and failures by ID. Use existing schema masking and sanitize failure details.

**Rationale** `ApplicationDefinition.Enable` comes from SyncLevel. The base property defaults to false. `ProviderControllerBase.TestAll` excludes disabled and invalid definitions. `createTestAllProvidersHandler.js` discards both response bodies. Removing the enum alone could make a test of zero apps look successful.

**Alternatives considered** Changing the rules for every provider would affect notifications. A new batch endpoint duplicates the current one.

## 5. Preserve data across SQLite and PostgreSQL

**Decision** Keep historical migrations through 044. Add a main database migration giving the unused Applications.SyncLevel column a default of zero. Keep old values inert. Remove live mappings for retired models. See the [data model](data-model.md).

**Rationale** `001_initial_setup.cs` defines a required integer without a default. New connections must insert successfully after the field leaves the model. `NzbDroneSQLiteProcessor` rebuilds the table when changing a default, so verify IDs, uniqueness and new inserts. Migration 029 already defaults grab flags to false. Both `TagService` and `CleanupUnusedTags` determine usage.

**Alternatives considered** Dropping tables or rewriting existing provider records risks data loss. Retaining a writable sync property would keep a retired concept in the application.

## 6. Remove executable paths and preserve maintenance

**Decision** Delete retired commands and their handlers. Use existing scheduler reconciliation and unknown-command handling for stored work. Reject new unknown commands before enqueue. Reserve the old numeric feed and download paths from the web fallback.

**Rationale** `TaskManager` deletes obsolete schedules. `CommandQueueManager` can replay queued rows. `CommandConverter` and `UnknownCommandExecutor` already handle missing types. `CommandController.StartCommand` uses a throwing lookup. `StaticResourceController` excludes the API prefix but `IndexHtmlMapper` accepts extensionless numeric paths. `AnalyticsService.InstallIsActive` queries retired history for two update requests. Omit that activity parameter while retaining update checks.

**Alternatives considered** Purging the queue discards valid maintenance work. Relying on controller deletion alone can yield a server error or a successful HTML response to a former client.

## 7. Verification

**Decision** Use the existing NUnit, migration, integration and browser fixtures, disposable database instances and controlled HTTP responders. Compare Debug OpenAPI output with the checked-in document.

**Rationale** `test.sh` returns success even for positive failure counts. `NzbDroneRunner` expects a specific Debug layout and can stop other Runarr processes. Direct test runs in an isolated environment give reliable results. Live integrations could affect existing installations.

**Alternatives considered** Browser-only checks miss scheduler, migration and external interface regressions. A new test framework adds no coverage here.
