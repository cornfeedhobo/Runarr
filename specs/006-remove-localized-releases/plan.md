# Implementation Plan: Remove localized releases

**Branch** — `main` | **Spec Kit feature** — `006-remove-localized-releases` | **Date** — 2026-12-26 | **Input** — [Feature specification](spec.md)

## Summary

Add **Remove localized releases** as a Sonarr-only job. The operator selects unwanted series title languages and previews the result. Require a unique translation in Sonarr's own catalog, protect explicit language preferences and recheck the entire transfer before requesting removal. The example targets 29 Spanish Rocko titles out of 49 blocked transfers. It does not establish their audio language or current eligibility.

Use the existing cleanup controls. Preselect **Remove from Download Client** and **Blocklist and Search** in the new editor with confirmation off. Validate affected grabs and replacement settings before sending one Sonarr queue operation per eligible transfer. Keep verified removal and requested replacement distinct in History.

## Technical Context

| Area | Decision |
| --- | --- |
| Language and version | C# on .NET 10, SDK 10.0.405, React 18, TypeScript 5.9, Node 22 and Yarn Classic. |
| Primary dependencies | Existing ASP.NET Core, DryIoc handler discovery, HTTP client, System.Text.Json, Dapper, FluentMigrator, SignalR and form components. Sonarr v3 API and optional NZBdav read-only verification. No new packages. |
| Storage | SQLite and PostgreSQL. Extend embedded job options and history evidence. Add a migration for durable pending actions with independent lifetime. |
| Testing | NUnit, strict HTTP fixtures, both database backends, loopback API integration, browser automation, lint, UI build and generated OpenAPI comparison. |
| Platform and project | Self-hosted Runarr web application. Validate on Linux x64. No external worker or new service. |
| Performance goals | Index all library names once per catalog snapshot. With P queue pages and K qualifying transfers, bound queue reads to the initial P pages plus at most four additional complete reads per qualifying transfer, excluding reconciliation. Defer per-transfer remote checks until a title matches. Use bounded verification and sequential dispatch. |
| Constraints | Existing 30-second request limit, cancellation checks, no automatic write retries, no imports or audio probes. Fail closed on incomplete identity, profile or grab evidence. No direct downloader writes. |
| Scale and scope | Multiple saved Sonarr instances. Baseline 129 series, 49 distinct blocked downloads and 29 title matches. Count transfers across pages, including multi-row packs. |

## Constitution Check

**Before research — pass.** The [constitution](../../.specify/memory/constitution.md) is an unratified template with no active project gates. Follow the [spec](spec.md#functional-requirements), existing [job lifecycle](../002-job-runner-mvp/spec.md), [History](../003-separate-job-history/spec.md) and [cleanup behavior](../005-remove-wrong-series-downloads/spec.md). Live queues and deployment policies are outside planning scope.

**After design — pass.** The design preserves authenticated access, preview defaults, independent instance outcomes and existing job contracts. Each requirement has a validation path below. The durable claim closes a retry gap that expiring per-app History cannot cover. No constitutional exception applies.

## Project Structure

### Documentation (this feature)

```text
specs/006-remove-localized-releases/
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
│   ├── Jobs/
│   │   ├── Job.cs, IJobHandler.cs, JobService.cs, JobRunner.cs
│   │   ├── RemoveLocalizedReleases.cs, LocalizedTitleMatcher.cs, SonarrLanguagePreference.cs
│   │   ├── QueueRemoveDownloadsFromTheWrongSeries.cs, SonarrCleanup.cs, SonarrCleanupClient.cs
│   │   ├── ArrQueueReader.cs, NzbDavVerifier.cs, LatestAttempt.cs
│   │   └── PendingCleanupRepository.cs
│   ├── Datastore/Migration/051_pending_cleanup.cs
│   └── Localization/Core/en.json
├── Runarr.Api.V1/Jobs/ and openapi.json
├── NzbDrone.Core.Test/JobTests/ and Runarr.Api.V1.Test/
├── NzbDrone.Integration.Test/ApiTests/JobsFixture.cs and JobHistoryFixture.cs
└── NzbDrone.Automation.Test/MainPagesTest.cs
frontend/src/Jobs/
├── EditJobModal.tsx, JobRow.tsx, Jobs.tsx
└── JobHistoryTypes.ts, JobHistoryDetailsModal.tsx, JobResult.tsx
docs/
├── index.md
└── remove-releases-in-non-preferred-languages.md
```

**Structure decision** — Keep the new handler beside wrong-series cleanup. Extract a single shared Sonarr cleanup workflow from that job's nested run, preserving grouping, path safety, revalidation, dispatch, verification and failure reporting. Keep separate evidence evaluators. Pass a qualifying decision and its recheck evidence to shared dispatch without requiring a wrong-series alternative on a localized match. Extend the existing NZBdav verifier with an absence check by download ID for pending claims. Expose application and run IDs through the runner context. Do not relax the existing episode matcher. The job catalog supplies language choices. Existing API resources, history projections and Jobs transport can carry the additive fields.

## Phase 0 — Research

[Research decisions](research.md) resolve title collisions, regional IDs, scored language conditions, Sonarr's search prerequisites and restart protection. The observed Spanish translation alone suffices for classification. Cleanup requires additional evidence. The profile guard protects wanted languages even with unknown audio. A missing grab or disabled redownload must be surfaced before a destructive request.

## Phase 1 — Design and verification

1. **Configuration and preview** — Extend `CleanupOptions` and the job descriptor. Validate a nonempty set of supported language IDs and compare values structurally on reload. Reuse the existing editor and reset unsafe choices on type changes. Follow the [Jobs contract](contracts/jobs.md).
2. **Classification** — Determine title evidence for every known group from a complete series snapshot. Preserve the match through later safety checks. Keep unmatched and conflicting titles visible. Bound reads to selected instances and never send metadata to public services. Follow the [remote contract](contracts/remotes.md).
3. **Action** — Revalidate current settings, files, queue, profile and relevant grabbed history under the shared dispatch lock. Check configured verification and claim availability in preview. Claim only on enabled runs. Use one queue deletion with explicit flags, then observe each system independently. The [data model](data-model.md) defines claim lifetime, outcome counts and interruption behavior.
4. **Operator experience** — Extend History Details, latest attempt and localization. Document permissions, risks and example actions. Preserve historic snapshots, existing job defaults and old API clients. Deployment policy edits are outside this feature.
5. **Validation** — Follow the [quickstart](quickstart.md) with isolated fixtures. The design is ready for task breakdown after checking the following coverage.

| Requirements | Acceptance evidence |
| --- | --- |
| FR-001–002 | Editor, API defaults, manual and scheduled previews, save without execution, warnings and type switches. |
| FR-003–005 | SC-001 and SC-003 across the full 49 transfers, collision, original-language, incomplete and mixed-pack tests. |
| FR-006–007 | SC-003 profile polarity, regional variants, stale decisions, isolation, current settings and verifier failures. |
| FR-008–010 | SC-002 and SC-003 with all nine action combinations, grabbed history, overlap, interruption and independent confirmation. |
| FR-011–012 | SC-004 authenticated History, multi-instance failures, unknown totals, masked evidence and compatibility tests. |
