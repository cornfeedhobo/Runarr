# Implementation Plan: Manage media root folders

**Branch** — `main` (Git) · **Feature** — `007-manage-root-folders` (Spec Kit) · **Date** — 2026-12-27 · **Spec** — [spec.md](spec.md)

**Input** — [Manage media root folders](spec.md) in `specs/007-manage-root-folders/`.

## Summary

Bring Radarr’s Root Folders section to Settings → Media Management. Operators can add readable local folders, inspect availability and free space, and remove registrations without touching media. Keep the instance-wide list independent of connected applications. Preserve Sonarr cleanup’s existing source of protected paths.

Use Runarr’s current folder browser, settings components and v1 API conventions. Store paths in the main database and check them on demand. The [source map and decisions](research.md) pin the Radarr references and explain the differences.

## Technical Context

| Area | Choice |
| --- | --- |
| Language and version | C# on .NET 10, SDK 10.0.405. TypeScript 5.9 and existing JavaScript components. |
| Primary dependencies | ASP.NET Core MVC, FluentValidation, Dapper, FluentMigrator, DryIoc, React 18, existing Redux picker and AJAX client. No new packages. |
| Storage | Main SQLite or PostgreSQL database. One new table with a unique path comparison key. |
| Testing | NUnit, FluentAssertions, existing database and integration harnesses, Selenium with Chrome, ESLint and webpack. |
| Target platform | Existing Runarr hosts and containers. Use the server’s path conventions. Validate Linux read-only mounts and Windows path identity. |
| Project type | Existing web application and API. |
| Performance goals | Add two known roots within one minute. With two responsive roots and one stalled root, keep both good rows usable and identify the stalled path within ten seconds. |
| Constraints | No writes to media, library scan, remote root discovery, changes to cleanup, job configuration or automatic mounts. Keep existing access controls. |
| Scale and scope | One settings page, one small list per instance and four operations. No paging, background refresh or new settings subsystem. |

## Constitution Check

**Before research — Pass.** [The constitution](../../.specify/memory/constitution.md) contains the unfilled template. It defines no ratified gates. The [requirements checklist](checklists/requirements.md) is complete.

**After design — Pass.** No constitutional exceptions apply. The contracts cover all nine requirements and the guide covers all four outcomes. Review confirmed read-only checks, record-only removal and isolation from Sonarr. Runtime validation remains part of implementation.

## Project Structure

### Documentation (this feature)

```text
specs/007-manage-root-folders/
├── spec.md
├── checklists/requirements.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/
│   ├── rootfolder.md
│   └── settings.md
└── quickstart.md
```

### Source Code (repository root)

Planned changes use the existing projects. The tree shows both new files and integration points.

```text
src/
├── NzbDrone.Core/
│   ├── Datastore/{Migration/052_add_root_folders.cs,TableMapping.cs}
│   ├── RootFolders/{RootFolder,RootFolderRepository,RootFolderService}.cs
│   └── Localization/Core/en.json
├── Runarr.Api.V1/
│   ├── RootFolders/{RootFolderController,RootFolderResource}.cs
│   └── openapi.json
├── NzbDrone.Core.Test/
│   ├── RootFolderTests/{RootFolderService,RootFolderRepository,RootFolderMigration}Fixture.cs
│   └── JobTests/QueueRemoveDownloadsFromTheWrongSeriesFixture.cs
├── NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs
└── NzbDrone.Automation.Test/MainPagesTest.cs
frontend/src/
├── App/AppRoutes.tsx
├── Components/Page/Sidebar/PageSidebar.js
└── Settings/
    ├── Settings.js
    └── MediaManagement/{MediaManagement.tsx,MediaManagement.css}
docs/index.md
```

**Structure decision** — Put normalization, read checks and registration in Core. Map only saved fields in [TableMapping](../../src/NzbDrone.Core/Datastore/TableMapping.cs#L36). Keep transport types in v1. Use page-local state for the list and the existing Redux flow for browsing. Document the operator-provided mount requirement in the existing guide.

## Phase 0 — Research

[Research](research.md) resolves the reference scope, path comparison, duplicate handling, read-only validation, stalled operations, API errors and page state. The current workspace has an untracked migration `051_pending_cleanup.cs`. Reserve `052` provisionally and recheck the sequence before coding. The new feature has no dependency on cleanup data.

## Phase 1 — Design

### Register and list roots · FR-001–004, FR-009

- Follow the [data model](data-model.md). Use the existing basic repository for reads, a conflict-aware insert for creation and an affected-row check on deletion. Keep disk calls outside database operations.
- Implement the [v1 contract](contracts/rootfolder.md) under `[V1ApiController("rootfolder")]` using the existing authenticated fallback policy. Validate even manually submitted paths. Use the created row and observation in `CreatedAtAction`. Regenerate the checked-in OpenAPI document from the debug host and review only the intended changes.
- Follow the [UI contract](contracts/settings.md). Wire both navigation links and the route. Reuse `FileBrowserModal`, `Table`, `Alert`, `IconButton` and `ConfirmModal`. Use existing CSS conventions and generated declarations where required. Apply successful responses immediately and ignore stale requests. Handle an empty DELETE response as text.

### Observe status · FR-005–006

- Resolve `IRootFolderService` through Runarr’s singleton interface registration. Start independent checks under a shared five-second request budget. Limit synchronous disk operations to four at a time across requests, coalesce matching unfinished work, and drop queued work when its wait expires.
- First attempt a read through `IDiskProvider.FolderEmpty`, ignoring its boolean answer. On success call `GetAvailableSpace` with the remaining budget. Preserve successful read status if only the second call stalls. Render zero and unknown differently.
- A timeout cannot interrupt a blocked OS call. Release its slot only after it returns and observe late faults. Never apply a late result to a completed response. If all slots are occupied, deadline expiry still returns saved paths with unknown or unavailable status and permits removal.

### Remove safely · FR-007–009

- Ask for confirmation with the complete saved path. Delete by ID with no disk check, no filesystem mutation and no remote request. Retain the visible entry on a failed mutation and reconcile stale state by refreshing.
- Leave production jobs, Sonarr’s protected-path reads, application definitions, deployment manifests and the filesystem endpoint unchanged.

### Verification

Run the [quickstart](quickstart.md) after implementation. Cover migration and concurrent adds on both databases, failed and delayed reads, unknown and zero space, recovery, no writes, stale IDs and retry behavior. Verify keyboard access, full paths and persistence across restart. Use controlled fake Sonarr responses to show that adding or removing a local root cannot change cleanup eligibility.
