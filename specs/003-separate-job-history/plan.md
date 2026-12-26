# Implementation Plan — Jobs and run history

**Git branch** `main` · **Spec Kit feature** `003-separate-job-history` · **Date** 2026-12-25 · [Specification](spec.md)

## Summary

Replace the Jobs cards with a compact table on the home page. Keep the four definition fields in one small dialog. Put reports on a separate sidebar page, with a filtered shortcut on each job. Use [Indexers](../../example-indexers-table.html) for job rows and [History](../../example-history-table.html) for result rows and paging.

One accepted run creates a group and one durable row per selected app. Checkpoint each result so recovery can preserve finished work. Capture names and IDs at acceptance. Keep evidence through edits and deletion, then expire the entire group 720 hours after completion. The Jobs screen requests definitions without reports. Existing v1 consumers can still read the latest retained attempt.

## Technical Context

| Area | Decision |
| --- | --- |
| Language and version | C# on .NET 10, SDK 10.0.405. TypeScript 5.9 and existing JavaScript, React 18, Node 22 and Yarn Classic. |
| Primary dependencies | ASP.NET Core v1 controllers, Dapper, FluentMigrator, existing job runner, housekeeping and SignalR. React Router 5, Redux, Runarr Table, TablePager, Modal, form and icon controls. No new packages. |
| Storage | Main SQLite or PostgreSQL database. Migration 048 follows 047. JobRuns owns JobRunApps. Keep evidence out of definition storage and list queries used by the UI. |
| Testing | NUnit core and migration fixtures on both engines, API and integration suites, Selenium automation, lint, production UI build and a loopback smoke test. |
| Target platform | Existing self-hosted Runarr service and authenticated browser UI, including configured URL bases. Linux x64 for the validation guide. |
| Project type | Existing web application and API in one repository. |
| Performance goals | Ten visible 38 ± 4 px rows at 1280 × 800. No height increase for 20 apps or 100 findings. Closed editor at most 440 × 420 px. Page 20 app rows server-side and fetch one report on demand. |
| Constraints | Keep current manual and interval starts, one active run per job, read-only scans, access rules and retired surfaces. Preserve keyboard and 375 px access. Keep remote I/O outside database transactions. |
| Scale and scope | All definitions on Jobs, rolling 30 days of completed runs plus active runs on History. No changes to providers, scan heuristics, event triggers, system tasks or user-facing cleanup controls. |

## Constitution Check

**Before research — pass.** [The repository constitution](../../.specify/memory/constitution.md) contains template placeholders and no ratified gates. The feature spec governs behavior. Preserve the [retired routes](../001-remove-prowlarr-pages/contracts/surface.md) and [Arr read boundaries](../002-job-runner-mvp/contracts/arr.md).

**After design — pass.** The design keeps the existing shell, service, database engines, authentication and read-only handlers. The new history routes are scoped under Jobs. The contracts cover upgrade, deletion, expiry, compatibility and failure recovery. No exceptions or unresolved design questions remain. Implementation checks are specified in the [validation guide](quickstart.md).

## Project Structure

### Documentation (this feature)

```text
specs/003-separate-job-history/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/
│   ├── jobs-api.md
│   └── browser.md
└── quickstart.md
```

### Source Code (repository root)

```text
src/
├── NzbDrone.Core/
│   ├── Datastore/                 TableMapping and Migration/048
│   ├── Jobs/                      definitions, runner, run records and history reads
│   ├── Housekeeping/Housekeepers/ expired group cleanup
│   └── Localization/Core/         en.json
├── Runarr.Api.V1/                 Jobs/ and openapi.json
├── NzbDrone.Core.Test/            JobTests/ and Datastore/Migration/
├── NzbDrone.Integration.Test/     ApiTests/JobsFixture.cs and History coverage
└── NzbDrone.Automation.Test/      MainPagesTest.cs and PageModel/
frontend/src/
├── App/                           AppRoutes.tsx and State/AppState.ts
├── Components/                    Page/Sidebar/, Table/ and existing SignalR connector
├── Jobs/                          Jobs, EditJobModal, History, Details and local styles
├── Store/                         Actions/ and Middleware/createPersistState.js
└── Utilities/                     existing pagePopulator and AJAX helpers
```

**Structure decision** — Keep jobs and history in the existing Jobs modules. Extend the current repository's guarded write path. Use its connection for atomic job and run changes. Reuse the existing refresh events and table preferences. Limit shared component changes to missing keyboard and accessible control behavior. Test the System Events table when shared headers or paging controls change.

## Phase 0 — Research

[Research decisions](research.md) cover the two legacy report shapes, transactional acceptance, per-app checkpoints, expiry, versioned API compatibility, group ordering and the supplied layouts. The migration can preserve only the last attempt still stored for each job. Original job names and timestamps that were never recorded remain unknown.

## Phase 1 — Design and validation

| Design boundary | Implementation approach | Proof |
| --- | --- | --- |
| [Data model](data-model.md) · FR-005, FR-012, FR-014, FR-015 | Introduce migration 048 and read/write mappings together. Adapt JobRepository, JobRunner and legacy report types. Use one claim for both triggers. Import recorded targets once and expire by parent deadline. | SC-005, SC-006, SC-007. Exercise JobWriteFixture, JobRunnerFixture, ArrQueueReaderFixture and migration tests, including failed claims and restart between targets. |
| [HTTP contract](contracts/jobs-api.md) · FR-009, FR-010, FR-011, FR-012, FR-013, FR-014 | Add authenticated paged metadata and single-result reads. Project retained v1 reports for existing callers. Update OpenAPI and JobsFixture. Keep sync events free of evidence. | SC-004, SC-005, SC-007. Verify 19 groups, 21 rows, stable ties, partial coverage, deleted IDs and exact expiry on every read path. |
| [Jobs and editor](contracts/browser.md#jobs) · FR-001, FR-002, FR-003, FR-004, FR-005, FR-006, FR-007, FR-008 | Replace sections in Jobs.tsx. Keep per-job action state, an independent draft, a registry dropdown and bounded multiselect. Move Delete to Edit and report formatting to Details. | SC-001, SC-002, SC-003. Replace card and inline report assertions in MainPagesTest. Verify dimensions, field errors, disconnected apps and focus return. |
| [History and refresh](contracts/browser.md#history) · FR-009, FR-010, FR-011, FR-013, FR-016, FR-017 | Register the sidebar page and per-job shortcut. Keep independent columns, route state and selection by immutable result ID. Revalidate on reconnect and expiry. | SC-003, SC-004, SC-005, SC-007. Verify two actions to Details, page continuation, narrow view, simultaneous refresh, missing references and clamped paging. |

**Rollout** — Back up the main database before the first upgrade. Validate migration and recovery on disposable copies first. Deploy the API and UI together. A rollback needs the matching older binary and pre-upgrade backup. That backup cannot contain runs accepted after upgrade.
