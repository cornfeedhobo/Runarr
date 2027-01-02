# Implementation Plan: Queue - remove downloads from the wrong series

**Branch** — `main` | **Spec Kit feature** — `005-remove-wrong-series-downloads` | **Date** — 2026-12-26 | **Input** — [Feature specification](spec.md)

## Summary

Add a Sonarr-only job that removes a completed blocked download through Sonarr when the release and every preview file identify one other series. Verify names and episodes against the intended Sonarr library and independent TVmaze records. For the observed queue, the target is two removals and 33 preserved downloads. Never act on the shared ID warning alone.

Preview by default. When enabled, use one queue request per transfer with the selected removal method and blocklist option. For downloader removal, apply the following checks. Confirm the Sonarr queue independently of NZBdav's active queue and history. The optional verifier needs its own credentials. Without one the job still requests removal through Sonarr, reports an unknown downloader result and finishes Partial. A contradictory or failed configured precheck prevents removal.

## Technical Context

| Area | Decision |
| --- | --- |
| Language and version | C# on .NET 10, SDK 10.0.405. React 18, TypeScript 5.9, Node 22 and Yarn Classic. |
| Primary dependencies | Existing ASP.NET Core, DryIoc, System.Text.Json, HTTP client and limiter, Dapper, SignalR and schema-driven forms. Sonarr v3 API, TVmaze and optional NZBdav SAB-compatible reads. No new packages. |
| Storage | SQLite or PostgreSQL. Existing application settings and per-app evidence JSON. Migration 50 adds a nullable cleanup options JSON column to Jobs. |
| Testing | NUnit, Moq HTTP fixtures, database round trips, loopback API integration, browser automation, lint and UI build. |
| Platform and project | Existing self-hosted Runarr web app and API. Linux x64 validation. |
| Performance | For P queue pages and K qualified transfers, one initial P-page read and O(K × P) revalidation and confirmation work. Cache episode evidence within one app invocation. Throttle TVmaze by host. Limit each remote operation to 30 seconds. |
| Constraints | No credentials crossing services. Never forward full releases to TVmaze. No direct file or downloader mutations, fallback deletes, retries or imports. Only explicit operator choices can request category changes, blocklisting or a replacement search through Sonarr. A remote write may outlive its response. |
| Scale and scope | Multiple saved Sonarr instances, one optional NZBdav binding per instance. Process transfers sequentially and store one result per blocked transfer. Saving a definition alone never starts removal. |

## Constitution Check

**Before research — pass.** The [constitution](../../.specify/memory/constitution.md) is an unratified template with no active gates. Apply the [feature requirements](spec.md#functional-requirements), existing [Jobs](../002-job-runner-mvp/spec.md) and [History](../003-separate-job-history/spec.md) behavior. Preserve the read-only scan and the existing search job.

**After design — pass.** All eight requirements and three outcomes have verification paths below. Existing access controls, target validation, scheduler, retention and failure isolation remain in place. The only remote mutation is the specified Sonarr queue operation. No constitutional exceptions apply.

## Project Structure

### Documentation (this feature)

```text
specs/005-remove-wrong-series-downloads/
├── spec.md
├── checklists/requirements.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/
│   ├── jobs.md
│   └── remotes.md
└── quickstart.md
```

### Source Code (repository root)

```text
src/
├── NzbDrone.Core/
│   ├── Applications/Sonarr/SonarrSettings.cs
│   ├── Jobs/
│   │   ├── QueueRemoveDownloadsFromTheWrongSeries.cs, WrongSeriesMatcher.cs
│   │   ├── SonarrCleanupClient.cs, TvmazeLookup.cs, NzbDavVerifier.cs
│   │   ├── ArrQueueReader.cs, IJobHandler.cs, JobRunner.cs
│   │   └── LatestAttempt.cs, JobHistoryRepository.cs
│   └── Localization/Core/en.json
├── Runarr.Api.V1/Applications/ and openapi.json
├── NzbDrone.Core.Test/JobTests/ and Applications/ApplicationConnectionFixture.cs
├── Runarr.Api.V1.Test/
├── NzbDrone.Integration.Test/ApiTests/JobsFixture.cs and JobHistoryFixture.cs
└── NzbDrone.Automation.Test/MainPagesTest.cs
frontend/src/Jobs/
├── Jobs.tsx, EditJobModal.tsx
└── JobHistoryTypes.ts, JobHistoryDetailsModal.tsx, JobResult.tsx
```

**Structure decision** — Keep the new handler and service-specific readers in Jobs. Reuse ArrReader for validation and HTTP setup. Leave the existing hashed filename filter intact. Use the generated application fields, descriptor-driven editor and History details. Change existing views only where the new evidence or warning requires it.

## Phase 0 — Research

[Research](research.md) records the two verified episode identities, the misleading Sonarr preview associations, the deletion side effects and how to verify NZBdav without taking client credentials from Sonarr. Metadata proves a catalog match only. Revalidation cannot make Sonarr's deletion atomic.

## Phase 1 — Design and validation

| Requirement | Integration decision | Proof |
| --- | --- | --- |
| FR-001 | Register `removeWrongSeriesDownloads` through the existing per-app handler interface. Keep the scan default and Sonarr-only compatibility. Follow the [Jobs and Apps contract](contracts/jobs.md). Use a Sonarr-specific mapping check for masked key changes. | Manual and scheduled starts, no writes on save, incompatible targets, visible warning, secret round trip. |
| FR-002–003 | Read all pages before grouping. Build the [working data](data-model.md#per-app-working-data), preserve unknown members and run a pure matcher against all unfiltered preview files and independent listings. | SC-001 and SC-002. Both confirmed cases, all 33 controls, member conflicts, aliases and changed pages. |
| FR-004–005 | Follow the [remote contract](contracts/remotes.md). Pass the per-run attempted set and a target validation callback from JobRunner into per-app execution. Compare the saved target and credential settings again before dispatch. Update the existing scan signature and test callers without changing scan behavior. Serialize final rechecks and dispatch across cleanup jobs in one process with a cancellation-aware gate. Release it in all outcomes. | SC-002. Simulate overlapping definitions, changed settings, reused row IDs, shared output, cancellation and stale membership. Inspect the complete write log. |
| FR-006–008 | Check both sides, attach [cleanup evidence](data-model.md#stored-evidence) to the existing per-app checkpoint, branch on that evidence before scan counts in JobRunner, and retain aggregate and restart behavior. Project it into History and latest attempts. Localize reasons and update OpenAPI. | SC-003. Confirm no false success on unknown client results, per-app isolation, no automatic replay, both databases, accessible reports and redaction. |

**Delivery order** — Start with synthetic matcher and client cases. Wire the guarded handler, settings and evidence into the existing runner. Publish the descriptor together with the warning and result presentation. Follow the [validation guide](quickstart.md) before enabling a schedule. Disabling a job stops future cleanup. A rollback cannot restore downloaded files.
