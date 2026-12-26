# Implementation Plan: Strip Prowlarr features and make Jobs home

**Branch**: `main` (Git checkout) | **Spec Kit feature**: `001-remove-prowlarr-pages` | **Date**: 2026-12-24 | **Spec**: [spec.md](spec.md)

**Input**: `specs/001-remove-prowlarr-pages/spec.md`, including the requirement to keep app connections.

## Summary

Make Jobs the empty home page. Keep all seven app connections and switch their tests to authenticated, read-only status checks. Remove the indexer, proxy, search, download, activity history and app sync code from the UI, runtime and public interfaces. Preserve system maintenance, settings and saved connection data.

## Technical Context

| Area | Decision |
|---|---|
| Language and version | C# targeting .NET 10, SDK 10.0.405. JavaScript and TypeScript 5.9.3. |
| Primary dependencies | ASP.NET Core, SignalR, FluentValidation, Dapper, FluentMigrator, React 18, React Router 5, Redux 4, Webpack 5 and Yarn Classic. Reuse installed project conventions. |
| Storage | SQLite and PostgreSQL, existing serialized provider settings, browser preferences. One forward default change. |
| Testing | NUnit 4 unit, migration and integration fixtures, Selenium automation, frontend lint and production bundle, Debug OpenAPI comparison. |
| Target platform | Existing Linux, Windows and macOS host targets. Desktop and mobile web clients. Linux x64 validation path. |
| Project type | Self-hosted web application with a versioned HTTP interface and realtime updates. |
| Performance | No remote app checks on the Jobs startup path. Zero retired requests, background tasks or extra clicks to reach Jobs. |
| Constraints | Preserve access controls, URL base, existing IDs, credentials, notification scope and remote configuration. No new dependency or job execution engine. |
| Scope | Five retired page addresses plus the old root view. Seven app types, five listed Settings categories and six System destinations remain. |

## Constitution Check

**Before research** — Pass. `.specify/memory/constitution.md` contains an unratified template with no enforceable project gates. The feature specification supplies the acceptance criteria.

**After design** — Pass. The contracts cover FR-001 through FR-010 and the validation guide covers SC-001 through SC-006. The design preserves shared services and avoids a destructive data purge. No constitution exception or unresolved design choice remains. Implementation tests are pending.

## Project Structure

### Documentation (this feature)

```text
specs/001-remove-prowlarr-pages/
├── spec.md
├── checklists/requirements.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/
│   ├── connections.md
│   └── surface.md
└── quickstart.md
```

### Source Code (repository root)

```text
frontend/src/
├── App/                     routes and application state
├── Jobs/                    new landing page
├── Components/              page, shortcuts, forms and SignalR
├── Settings/                Apps, Tags, Notifications and overview
├── Store/                   actions, selectors and preferences
├── System/                  health and maintenance
└── Indexer/, Search/, History/   remove
src/
├── Prowlarr.sln             align with Runarr.sln
├── NzbDrone.Core/           Applications, Datastore, Jobs and shared services
├── NzbDrone.Host/           startup and dependency registration
├── Prowlarr.Http/           client schema and web fallback
├── Prowlarr.Api.V1/         resources, controllers and openapi.json
├── NzbDrone.Core.Test/      database, scheduling and provider tests
├── Prowlarr.Api.V1.Test/    resource and controller tests
├── NzbDrone.Integration.Test/
└── NzbDrone.Automation.Test/
```

**Structure decision** — Keep the current projects and shared provider model. The tree shows the checkout's original names. Follow the paths referenced by the solution after the first step. See [research](research.md) for the dependency findings.

## Implementation sequence

### 1. Verify the clone builds

Resolve the 24 missing project paths by aligning the Prowlarr-prefixed project files and directories with the existing Runarr references, plus the solution and referenced icon paths. Keep namespace and provider identities stable. Check project references, Debug startup and baseline tests in an isolated workspace. Record unrelated failures separately. Keep unrelated branding and packaging out of scope.

### 2. Separate connections from sync (FR-005, FR-009, FR-010)

- Cover the [upgrade fixture](data-model.md) and [connection contract](contracts/connections.md) first. Add the default migration. Keep provider class names, settings deserialization, secret masking and status tracking.
- Remove sync members from application interfaces, base classes, settings, validators, resources, bulk edits and UI. Remove indexer builders and remote mutation methods from all seven providers. Delete the mapping service, sync handlers and command, including triggers on provider edits and key rotation.
- Reuse each proxy's status read with its provider-specific response checks. Retain existing validation for save and test. Make Test All include every saved app with local failures reported per ID. Scope that change to Apps. Display both successful and failed batch results. Keep tag management, deletion and connection links independent of sync state.

### 3. Cut the web dependencies (FR-001 through FR-003, FR-007 and FR-008)

- Replace the exact home route and first sidebar item. Use PageContent, a visible translated Jobs heading and an accessible empty state. Preserve the URL base redirect, logo and mobile behavior. Follow [the navigation contract](contracts/surface.md).
- Remove retired screens and settings, proxies, sync profiles, search header and shortcuts. Clean health links and test actions, tag dialogs, development logging, obsolete form inputs, translation strings and notification grab defaults.
- Remove startup gates in PageConnector and ErrorPage, SignalR handlers and reconnect fetches, related actions, selectors, types, command names and persisted page slices. Remove saved filter support dedicated to deleted views. Preserve shared collection sorting and built-in event filters without dereferencing deleted state. Verify Apps and System Events after reload and reconnect.

### 4. Remove backend behavior (FR-004 through FR-007)

- Remove retired controllers, providers, parsers used only by them, definition downloads, release handling, profiles, seeding, status checks, realtime publishers and command executors. Remove the custom filter endpoints used only by the deleted pages. Verify no retired provider remains discoverable through automatic registration.
- Reconcile scheduled and queued work following the [data model](data-model.md). Handle unknown command submissions and prevent numeric client URLs falling through to the web shell. Preserve system update checks while removing the history-derived analytics parameter.
- Remove grab triggers and handlers throughout notification providers. Keep health and update delivery. Update tag usage, housekeeping, table registrations, converters, config and validators together. Keep update history, application health, general network proxy, system logs and system maintenance. Prune exclusive package references and fixtures after checking remaining callers.

### 5. Verify the result

Replace indexer setup in the integration harness and home assertions in the browser page model. Update tests, sample data, affected benchmarks and client helpers with their owning change. Regenerate the checked-in OpenAPI document from a Debug host. Run the [validation guide](quickstart.md) including both database engines, valid and failing app tests, retired routes, stale commands, maintenance and restart. Compare generated contracts and outbound activity against the acceptance criteria.
