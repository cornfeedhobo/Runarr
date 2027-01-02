# Implementation Plan — Search - missing content

**Git branch** `main` · **Spec Kit feature** `004-search-missing-content` · **Date** 2026-12-25 · [Specification](spec.md)

## Summary

Add `searchMissing` alongside the existing filename scan. Collect the missing content and queue for each selected application. Remove queued instances from each movie or season, then draw from the remaining distinct items. **Search scope** selects the pool. **Concurrent Searches** determines whether one or all eligible instances receive a request for each winner.

The existing runner retains ownership of scheduling, claims, per-app History and recovery. A run-level handler coordinates the draw. Only two definition fields and a short result on each existing History row persist. No background reconciliation, extra service, search ledger or library mirror is needed.

## Technical Context

| Area | Decision |
| --- | --- |
| Language and version | C# on .NET 10, SDK 10.0.405. TypeScript 5.9, React 18, existing JavaScript, Node 22 and Yarn Classic. |
| Primary dependencies | ASP.NET Core, DryIoc, existing Arr HTTP client, System.Text.Json, Dapper, FluentMigrator, SignalR and the Jobs editor. Use the platform random generator. No new packages. |
| Storage | Main SQLite or PostgreSQL database. Migration 049 adds two nullable Jobs columns. Existing JobRunApps evidence and 30-day History retention suffice. |
| Testing | NUnit core, database and HTTP integration fixtures, browser automation, lint, UI build and isolated loopback walkthrough. |
| Target platform | Existing self-hosted Runarr and authenticated browser, including configured URL bases. Linux x64 for the validation guide. |
| Project type | Existing full-stack web application and API. |
| Performance goals | One Sonarr series read per instance, paged Radarr Missing and queue reads, no per-episode lookups. Linear work in rows and memberships. One pass over blocked items, bounded draws and at most one command per selected instance. Start all sends for a winner before waiting for replies. |
| Constraints | One active run per job. Keep the old scan read-only. Use only saved compatible connections, fixed routes, per-request timeouts and redacted results. Never retry a possibly delivered command. |
| Scale and scope | Multiple instances of either provider, two independent pools or one mixed choice, up to two distinct items. Memory proportional to the observed candidates, memberships and queue identities for this run. No cross-job locks, outcome polling, rate budgets or previous-search filters. |

## Constitution Check

**Before research — pass.** The [constitution](../../.specify/memory/constitution.md) contains unfilled examples and no ratified gates. The [clarified specification](spec.md#clarifications) governs the feature. The design must preserve the existing [job lifecycle](../002-job-runner-mvp/spec.md), [History](../003-separate-job-history/spec.md) and the scan's read-only behavior.

**After design — pass.** The only new remote writes are explicitly selected movie and season searches. The contracts retain authorization, compatibility, per-instance failures, bounded selection, restart handling and the existing report expiry. All five decisions have acceptance checks. No exceptions or unresolved planning questions remain.

## Project Structure

### Documentation (this feature)

```text
specs/004-search-missing-content/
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
│   ├── Datastore/Migration/         049 search settings
│   ├── Jobs/                        existing runner, registry, repository and evidence
│   │                                new SearchMissingContent handler, selector and Arr reads
│   └── Localization/Core/en.json    type, options, guidance and report text
├── Runarr.Api.V1/                   Jobs/ and openapi.json
├── NzbDrone.Core.Test/              JobTests/ and Datastore/Migration/
├── NzbDrone.Integration.Test/       ApiTests/JobsFixture.cs and JobHistoryFixture.cs
└── NzbDrone.Automation.Test/        MainPagesTest.cs
frontend/src/
├── Jobs/                            Jobs, EditJobModal, JobHistoryTypes, JobHistoryDetailsModal, JobResult
└── Components/Form/                 reuse SelectInput and CheckInput
```

**Structure decision** — Keep the feature in Jobs. Share only the HTTP setup and page checks that the two handlers actually need. Keep the new selector independent of storage and transport. Keep the current table, job actions and draft restoration intact.

**Registration order** — Exercise the concrete SearchMissingContent handler directly in provider fixtures. DryIoc discovers implementations of the handler interfaces automatically. Attach the run-level interface and publish the single descriptor for both providers in T031, after both provider paths, mixed selection, editor controls and draft handling are ready. Keep Add Job on the existing scan.

## Phase 0 — Research

[Research](research.md) resolves where to coordinate the draw, how to identify queued content without parsing titles, how scope affects probability, how to avoid concurrent writes to one job revision and which state to keep. The existing registry can discover both execution contracts. Run-local data prevents one invocation from affecting another.

## Phase 1 — Design and validation

| Boundary | Design | Acceptance evidence |
| --- | --- | --- |
| Definition and editor · FR-001–002 | Apply the [model](data-model.md) and [Jobs contract](contracts/jobs.md). Extend Job, JobService.Save, JobRepository.Write, JobSettingsResource, JobResource.From and JobController.Save. Update the type picker, draft initialization, edit and save field lists, translations and OpenAPI. | SC-004. Check defaults, round trips, both database engines, validation, type changes and legacy input. |
| Collection · FR-003–004, FR-006, FR-008 | Follow the [Arr contract](contracts/arr.md). Read each app's current library then its entire queue. Keep data isolated until that app passes validation. Resolve conflicting Sonarr identities conservatively on the affected instance and replace unsafe display titles before recording evidence. | SC-002–003. Check monitored flags, availability, incomplete counts, page boundaries, paused entries, conflicting identities, title fallbacks, differing local IDs and missing apps. |
| Selection · FR-005–007, FR-010 | Implement the [selection rules](data-model.md#run-local-selection) in a pure selector. Keep distinct items separate from recipient choices. Test every legal index in small pools and both provider orders. | SC-001, SC-003, SC-006. Prove odds with deterministic choices and cover empty, uneven and fully blocked pools. |
| Execution · FR-007–009 | Keep existing per-app scan execution. For search, mark selected targets running in order, draw once, launch sends per winning item, and yield independent results in completion order. Serialize guarded checkpoints in JobRunner. Finish with the last outstanding result. On coordinator failure, [checkpoint failed rows separately from the parent aggregate](data-model.md#coordinator-failure). | SC-004–005. Hold responses to verify overlapping requests, out-of-order completion, no fallback on refusal, uncertainty, a partial parent after a committed success and interrupted recovery. |
| Evidence · FR-008–010 | Project search evidence into JobHistoryDetail and latest attempts. Use recorded job type in the details modal and a search branch ahead of scan-only formatting. Preserve sync-only notifications. | SC-005. Check skip reasons, incomplete reads, redaction, retention, old reports and type edits. |

**Automated coverage** — The [task list](tasks.md#coverage-guide) assigns database, deterministic selection, provider, execution, API and History, and browser fixtures to their implementation phases. Run each group at its checkpoint and use the quickstart for the combined release check.

**Validation and rollout** — Follow the [quickstart](quickstart.md) after implementation. Use synthetic providers before any real search. Verify the debug OpenAPI document against the checked-in schema and deploy UI and API together. Back up the main database before migration. Rolling back local changes cannot cancel downloads accepted by an external app. Scheduled runs stay opt-in.
