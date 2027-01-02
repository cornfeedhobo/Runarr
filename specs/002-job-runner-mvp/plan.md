# Implementation Plan: Job runner MVP

**Branch**: `main` | **Spec Kit feature**: `002-job-runner-mvp` | **Date**: 2026-12-24 | **Spec**: [Job runner MVP](spec.md)

**Input**: `specs/002-job-runner-mvp/spec.md`

## Summary

Turn the Jobs home page into a place to save and run **Queue - remove downloads with hash filenames** against one or more Sonarr or Radarr connections. The runner reads the full queue, groups completed transfers awaiting import and checks the filenames in each app-provided preview. Report suspected matches only when every candidate qualifies. Distinguish unchecked downloads from a failed queue read.

Run Now and fixed intervals share one start operation. Store settings and the latest attempt together. Keep maintenance scheduling, app connection tests and notifications independent. This job has no Arr event trigger or cleanup action.

## Technical Context

| Area | Decision |
| --- | --- |
| Language and version | C# on .NET 10, SDK 10.0.405. React 18, TypeScript 5.9.3 and existing JavaScript helpers |
| Primary dependencies | ASP.NET Core v1 controllers, FluentValidation, DryIoc, SignalR, Runarr HTTP client, Dapper, FluentMigrator, Redux and existing UI components. No new packages |
| Storage | SQLite and PostgreSQL main database. Migration 046 stores the latest attempt. Migration 047 adds the job type and converts each app ID to a list |
| Testing | NUnit, Moq and FluentAssertions, database fixtures, real-host integration tests with loopback responses, browser automation, ESLint and production UI build |
| Target platform | Existing Runarr hosts on Linux, Windows and macOS. Desktop and mobile web clients. Validate on Linux x64 with both remote path styles |
| Project type | Existing single-process web application and bundled UI |
| Performance goals | First small-queue finding in under two minutes. Five consecutive idle starts within 60 seconds of due time. One preview per eligible download ID |
| Constraints | Read-only remote access, no download-client or filesystem dependency, no secrets or full paths in reports or logs, no overlapping attempts or replay |
| Scale and scope | One built-in scan, two app types, one or more targets per job. Page through all rows. Hold only current scan evidence and the latest persisted result per job |

## Constitution Check

**Before research — pass.** `.specify/memory/constitution.md` contains only unratified template text. It defines no enforceable gates. The feature boundaries come from the [specification](spec.md) and existing Runarr behavior.

**After design — pass.** The design adds no packages, service processes or permissions. The two outbound reads are bounded by the saved connection. Only job settings and the latest result persist. The plan preserves app tests, authentication, base paths, System → Tasks and existing maintenance commands. No exceptions require approval.

## Project Structure

### Documentation (this feature)

```text
specs/002-job-runner-mvp/
├── spec.md
├── checklists/requirements.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/
│   ├── arr.md
│   └── jobs.md
└── quickstart.md
```

### Source Code (repository root)

```text
src/
├── NzbDrone.Core/
│   ├── Jobs/                      job repository, lifecycle runner and scan
│   ├── Applications/              existing saved definitions and connection settings
│   ├── Datastore/                 migration 046 and TableMapping.cs
│   └── Localization/Core/         Jobs labels, states and reasons
├── Runarr.Api.V1/                 Jobs controller, resource and openapi.json
├── NzbDrone.Core.Test/            JobTests, Datastore/Migration and Applications
├── NzbDrone.Integration.Test/     ApiTests and Client
└── NzbDrone.Automation.Test/      Jobs and navigation checks
frontend/src/
├── Jobs/                          existing Jobs.tsx, form and result view
├── Components/SignalRConnector.js refresh the mounted Jobs page
└── Store/Actions/Settings/        reuse applications.js
```

**Structure decision.** Keep job-specific behavior in Core and translate it at the API boundary. Reuse the existing Jobs route, saved applications and app settings validation. Discover built-in implementations through the existing container’s collection of `IJobHandler` services. Each supplies a stable ID, localization keys and compatible provider names for the type dropdown.

## Phase 0 — Research

The [research record](research.md) resolves queue eligibility, preview completeness, credential handling, scheduling, restart recovery and persistence. The existing command queue replays pending commands and the maintenance task list is fixed. The runner therefore owns its own due check and shares the existing host lifecycle.

## Phase 1 — Design

### Save and inspect jobs

Follow the [data model](data-model.md) and [Jobs contract](contracts/jobs.md). Add the table with no seed jobs. Use the registered embedded document converter for the latest attempt and UTC timestamps for scheduling. Save the selected type and a nonempty list of distinct compatible IDs from the checkbox picker. Resolve current application definitions by ID. Keep the target snapshot on the attempt so a later reassignment cannot relabel old evidence. Validate locally on save. Opening Jobs and editing settings perform no external requests.

### Start and finish scans

Register the runner through its singleton interface and the existing application start and shutdown events. Recover unfinished attempts and advance missed intervals before accepting starts. Use a non-overlapping 30-second timer to query due jobs. A slow scan must never block further ticks or unrelated jobs.

Both triggers use the same conditional claim. Commit Waiting before dispatching a tracked asynchronous scan, then transition to Running. Visit selected apps sequentially within the attempt. Recheck each target before outbound work. Keep failures local to that app and aggregate only completed queue reads. Return partial when at least one app yields counts and another fails. Use the [Arr read contract](contracts/arr.md). Finish with a guarded update of the report and next due time. Observe worker exceptions, map them to safe reasons and release the busy state. Stop the timer and new work on shutdown. If a read cannot finish before exit, recover it as interrupted at the next start.

### Present the result

Follow the existing v1 REST resource and validation patterns. Use an explicit `jobs` route, a dedicated Run Now operation and a payload-free sync broadcast after writes. Update the published OpenAPI description. Keep `/api/v1/command` unchanged.

Use the existing Jobs heading and page shell, `fetchApplications`, `createAjaxRequest` and `pagePopulator`. Show saved settings, next due time, latest attempt and evidence. Distinguish a missing app, an empty queue, partial coverage and a failed scan. Use localized labels and accessible controls. Refresh on job updates, app changes and reconnect.

### Verification

The [quickstart](quickstart.md) maps all five success criteria to tests. Add active fixtures because the existing files in `JobTests` are commented out. Cover conditional writes on both databases, stale ticks, startup fencing, scan decisions against both provider response shapes, authenticated routes and browser recovery. Verify strict outbound request counts and absence of raw paths and credentials. Keep existing app connection and maintenance tests passing.
