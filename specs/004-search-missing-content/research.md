# Research — Search for Missing content

The [five decisions](spec.md#clarifications) govern selection. The questions below concern implementation and compatibility. Evidence comes from the local Runarr code, adjacent provider checkouts and upstream source. No live commands were sent.

## 1. How can one job draw across libraries?

**Decision** — Use the existing registry and job claim. Keep the scan's per-app execution contract and add a run-level contract for the search handler. The runner resolves selected connections, persists transitions and consumes one result per ordinal. The handler performs collection, selection and submission. Keep all mutable search data local to the invocation.

**Rationale** — [JobRunner](../../src/NzbDrone.Core/Jobs/JobRunner.cs) currently finishes one target before calling the next. A combined draw needs the full pool first. [Registration](../../src/NzbDrone.Common/Composition/Extensions.cs) makes interface services singletons, so a field on the handler would mix simultaneous jobs. [JobService](../../src/NzbDrone.Core/Jobs/JobService.cs) already owns the handler registry. Resolving targets in the runner avoids a dependency cycle.

**Alternatives considered** — Drawing once per app biases shared titles. A second scheduler or a permanent candidate table duplicates existing scheduling or remote library state. Keep the current per-job exclusion and allow independent job definitions to overlap.

## 2. Which data determines eligibility?

**Decision** — Read the paged, monitored [Radarr Missing list](https://github.com/Radarr/Radarr/blob/develop/src/Radarr.Api.V3/Wanted/MissingController.cs#L40-L57). Require [availability](https://github.com/Radarr/Radarr/blob/master/src/Radarr.Api.V3/Movies/MovieResource.cs#L109-L154) and no file. Read [all Sonarr series](https://github.com/Sonarr/Sonarr/blob/main/src/Sonarr.Api.V3/Series/SeriesController.cs#L90-L116) once per instance. Require both monitoring flags and compare season file count with counted episodes. Use shared TMDB or TVDB identifiers for grouping and local identifiers for queue membership and commands.

**Rationale** — Sonarr [attaches statistics to seasons](https://github.com/Sonarr/Sonarr/blob/main/src/Sonarr.Api.V3/Series/SeriesController.cs#L233-L249). Its [count calculation](https://github.com/Sonarr/Sonarr/blob/main/src/NzbDrone.Core/SeriesStats/SeriesStatisticsRepository.cs#L68-L75) includes episodes with files and monitored episodes whose air time has arrived. A planned total can include future episodes. A series can be unmonitored independently of its counts.

**Alternatives considered** — Per-episode reads add requests and can produce a different test for missing content. Comparing release dates locally can disagree with Radarr's minimum availability. Exclude upgrade lists, profile reads, previous attempts and time-based filtering.

## 3. What blocks an instance?

**Decision** — Read all queue pages with no status filter. Compare [Radarr movie IDs](https://github.com/Radarr/Radarr/blob/master/src/Radarr.Api.V3/Queue/QueueResource.cs) or [Sonarr series and season](https://github.com/Sonarr/Sonarr/blob/main/src/Sonarr.Api.V3/Queue/QueueResource.cs#L61-L69) within the reporting instance. Accept season zero. Keep distinct episode rows even for a shared download. Exclude the affected instance only.

**Rationale** — [ArrQueueReader](../../src/NzbDrone.Core/Jobs/ArrQueueReader.cs) checks page integrity, then groups downloads and discards most statuses. Share its request setup and page checks before that filtering. Preserve the scan's flags and strict scan-specific validation. A download ID or a status string is unnecessary for a queue identity match. The existing connection tests admit older versions. Validate field presence, and apply the [failure rules](contracts/arr.md) on unsupported responses.

**Alternatives considered** — Matching on release titles can block unrelated remakes. Dropping a whole movie because one queue contains it denies the other libraries their turn. Ignoring paused or failed rows contradicts the operator's choice.

## 4. How do the three draws stay fair?

**Decision** — Remove blocked memberships before sampling. Discard empty groups. Draw a uniform integer index over distinct remaining keys, then over that key's distinct recipients when concurrency is off. Use the platform random generator in production and a supplied bounded index picker for deterministic tests.

**Rationale** — In a random ordering of keys, every unblocked key has the same chance of appearing first. Pre-filtering gives the same outcome as redrawing without replacement and guarantees termination. For One random provider, choose only among nonempty providers after filtering. With 90 movies and 10 seasons the chance of a season is 1/2 in that mode and 1/10 for One combined draw.

**Alternatives considered** — Sampling rows weights popular content by instance count. Repeated draws with replacement can loop forever. Sorting by search history reintroduces a policy the operator removed.

## 5. How should requests and results overlap?

**Decision** — Create all sends for a chosen item before awaiting any reply. Return results as they finish, but let one runner write checkpoints serially. Report acceptance separately from uncertain delivery. Never replace a failed recipient or automatically replay a command.

**Rationale** — [JobRepository](../../src/NzbDrone.Core/Jobs/JobRepository.cs) increments the same revision on every checkpoint. Parallel writers can lose a result. [Radarr](https://github.com/Radarr/Radarr/blob/master/src/NzbDrone.Core/IndexerSearch/MoviesSearchService.cs#L36-L45) and [Sonarr](https://github.com/Sonarr/Sonarr/blob/main/src/NzbDrone.Core/IndexerSearch/SeasonSearchService.cs#L20-L25) can start downloads. Sonarr can consider existing episodes during a whole-season search. User-invoked commands may bypass [Sonarr](https://github.com/Sonarr/Sonarr/blob/main/src/NzbDrone.Core/DecisionEngine/Specifications/RssSync/DelaySpecification.cs#L25-L34) and [Radarr](https://github.com/Radarr/Radarr/blob/master/src/NzbDrone.Core/DecisionEngine/Specifications/RssSync/DelaySpecification.cs#L30-L38) delay profiles. The editor must make this visible.

**Alternatives considered** — Waiting for one submission before starting the next violates concurrency. Polling command outcomes cannot prove a particular download came from the search. A shutdown after delivery can leave an interrupted report. The next scheduled run draws afresh.

## 6. What should survive a restart?

**Decision** — Add two nullable fields on Jobs, use the existing embedded per-app evidence for search reports and preserve History retention. Keep the existing default hash scan in Add Job. Reuse the type catalogue, editor, History Details and SignalR refresh.

**Rationale** — [JobRepository.Write](../../src/NzbDrone.Core/Jobs/JobRepository.cs) explicitly lists mutable columns. [Latest](../../src/NzbDrone.Core/Jobs/JobHistoryRepository.cs) explicitly copies evidence. Both require changes. [Jobs](../../frontend/src/Jobs/Jobs.tsx) and [EditJobModal](../../frontend/src/Jobs/EditJobModal.tsx) explicitly select draft and save fields. The current [report renderer](../../frontend/src/Jobs/JobResult.tsx) assumes counts mean a scan completed.

**Alternatives considered** — A generic settings designer is excessive for two fields. Storing candidate lists or a second log of attempts would duplicate remote data. A skipped search has its own reason and must never appear as a clean filename scan.
