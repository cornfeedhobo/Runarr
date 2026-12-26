# Feature Specification: Search for Missing content

**Feature Branch**: `main` (current branch)

**Created**: 2026-12-25

**Status**: Draft

**Input**: Add a job that randomly selects missing movies in Radarr and seasons with missing episodes in Sonarr. Skip queued content on each affected instance. **Search scope** controls the draw. **Concurrent Searches** controls whether one random eligible instance or all eligible instances search for the selected content.

## Clarifications

### Session 2026-12-25

- Q: Which search scopes should a job offer? → A: One per provider (default), one combined draw, or one random provider followed by one item.
- Q: Does a queue match on one instance block the same item on other instances? → A: No. Exclude only queued instances. Redraw if none remain for that item.
- Q: Which queue entries block a search on that instance? → A: Every matching queue entry blocks the item for as long as it remains in the queue, regardless of status.
- Q: Which Sonarr monitoring settings must be on? → A: Require both the series and the season to be monitored before checking episode counts.
- Q: Which missing movies can enter the draw? → A: Only monitored movies that the reporting Radarr instance marks available.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Search for a missing movie (Priority: P1)

As an operator, I want each missing movie to have the same chance of being picked, even if several Radarr instances are missing it.

**Why this priority** — A movie missing in three libraries should get one entry in the draw.

**Independent Test** — Set up Radarr A missing films X and Y and Radarr B missing only X. Both movies are monitored and available wherever missing. Leave both queues empty. Save a job for both instances with Concurrent Searches off and use Run Now.

**Acceptance Scenarios**

1. **Given** this setup, **When** the job chooses a movie, **Then** X and Y each have a one-half chance. If X wins, A and B each have a one-half chance of receiving the single search. If Y wins, only A can receive it.
2. **Given** X is queued in B only, **When** X wins, **Then** A searches X and B skips it, with either concurrency setting. If X is queued in both, draw Y instead.
3. **Given** X is the only missing movie and is queued everywhere it is missing, **When** the job runs, **Then** it finishes without sending a movie search and History explains why.
4. **Given** X is the only missing movie and remains unqueued, **When** two runs occur in succession, **Then** each requests a search for X. Once X is present everywhere, the next run reports no missing movies.
5. **Given** a movie missing in three Radarr instances, **When** A marks it unavailable, B leaves it unmonitored and C marks it monitored and available, **Then** only C can receive a search, even with Concurrent Searches on.

---

### User Story 2 - Search a season with missing episodes (Priority: P1)

As an operator, I want an incomplete season to get one chance in the draw, whether it lacks one episode or every episode.

**Why this priority** — A season search lets Sonarr choose releases for that season.

**Independent Test** — Give Sonarr A a monitored series with three monitored seasons. The seasons have 0, 9 and 10 episodes on disk respectively, out of 10 counted in each. Give Sonarr B the same monitored series and monitored second season with a different episode missing.

**Acceptance Scenarios**

1. **Given** these seasons, **When** the job chooses a season, **Then** seasons 1 and 2 each have a one-half chance. Season 3 never qualifies.
2. **Given** season 2 wins, **When** Concurrent Searches is on, **Then** both A and B receive a season 2 search concurrently, even though they lack different episodes.
3. **Given** an episode of season 2 is waiting for import in A only, **When** season 2 wins, **Then** only B searches season 2. If both instances have a season 2 queue match, draw season 1 instead.
4. **Given** a season with four files, four counted episodes and ten planned episodes, **When** the job evaluates it, **Then** it is complete for this draw. A season with zero counted episodes also stays out.
5. **Given** a season missing one episode, **When** the series or season is unmonitored on A but both are monitored on B, **Then** only B can participate, even if the missing episode itself is monitored on A.

---

### User Story 3 - Control how many instances search (Priority: P1)

As an operator, I want to schedule the same job for Radarr, Sonarr or both and control whether matching instances search together.

**Why this priority** — I can choose how many distinct items get a turn independently of how many instances search for each item.

**Independent Test** — Save a mixed job with two Radarr instances missing the same movie and two Sonarr instances missing the same season. Leave queues empty. Start with One per provider. Compare a manual run with the switch off and a scheduled run with it on.

**Acceptance Scenarios**

1. **Given** a new job, **When** I select **Search for Missing content**, **Then** I see the usual name, applications and interval fields plus **Search scope** set to **One per provider** and **Concurrent Searches** off. Saving and reopening preserves both choices and sends no search.
2. **Given** the test libraries, **When** the switch is off, **Then** one randomly chosen Radarr searches for the movie and one randomly chosen Sonarr searches for the season.
3. **Given** the same missing content, **When** the switch is on, **Then** each eligible instance receives exactly one search. Within each group, all requests start without waiting for another instance's reply.
4. **Given** every missing movie is queued, **When** an eligible season exists, **Then** the movie selection ends and the season search still proceeds.
5. **Given** concurrent searches, **When** one instance rejects its request, **Then** History shows that instance's failure and the other results. The job sends no replacement request.
6. **Given** two Radarr instances missing the same movie, **When** one queue cannot be read and the other is clear, **Then** only the readable instance receives a request and History shows a partial run.
7. **Given** a movie listed twice on one instance and once on another, **When** concurrent searches are enabled and the movie wins, **Then** each instance receives exactly one search using its own movie reference.
8. **Given** 90 eligible movies and 10 eligible seasons, **When** I select **One combined draw**, **Then** the chance of selecting Sonarr is 10%. With **One random provider**, the chance of selecting Sonarr is 50%.
9. **Given** only Sonarr has eligible items, **When** I run any scope, **Then** the job chooses one season and no movie.
10. **Given** an item queued in A and clear in B, **When** A’s matching entry is paused, stalled, failed, downloading or awaiting import, **Then** only B can search it. After the last matching entry disappears, A can participate again if the item is still missing.

### Edge Cases

- A provider with no eligible items cannot win a draw. If neither provider has eligible items, finish without searching. Never draw a discarded candidate twice in the same run.
- Identical titles or local numbers can refer to different works. A season with the same number in another series is a different candidate. Duplicate listings within an instance count once.
- An unreadable queue cannot establish whether the item is already queued. Report the affected instance and exclude it from the draw. Other readable instances remain usable.
- An unchanged item may win again on the next run. A movie or season that is now complete drops out.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001** — Jobs MUST offer **Search for Missing content** for one or more selected Radarr or Sonarr instances, including mixed selections. Preserve the existing manual and interval scheduling rules. Only Run Now and scheduled starts may initiate searches.
- **FR-002** — The job editor MUST save two job-specific settings, **Search scope** and **Concurrent Searches**. Default to **One per provider** with Concurrent Searches off. Explain both controls and that receiving apps may start downloads.
- **FR-003** — Each run MUST collect the complete current missing movie list from every selected, readable Radarr instance. Include only monitored movies that the reporting instance marks available. Group the same movie across qualifying instances by its shared TMDB movie identifier. Include each reporting instance once.
- **FR-004** — Each run MUST examine every season of every series in each selected, readable Sonarr instance. Include a season only if both the series and the season are monitored on that instance and the episode file count is less than the counted episode count. Group by the shared TVDB series identifier and season number. Use Sonarr's counted episodes even when the total planned episode count is higher.
- **FR-005** — **Search scope** MUST offer three modes. **One per provider** draws up to one movie and one season independently. **One combined draw** chooses one item uniformly from all eligible movies and seasons together. **One random provider** chooses uniformly among providers with eligible items, then draws one item uniformly from that provider. Within the chosen pool, each distinct movie or season has equal weight regardless of how many instances report it or how many episodes are missing. If only one provider has eligible content, all modes draw one item from it.
- **FR-006** — For each candidate Runarr MUST exclude only the instances where that movie or season is queued. Any matching entry on any queue page counts, including active, paused, stalled, failed and completed downloads. Any queued episode or season pack blocks its entire season on that instance until the last matching entry leaves the queue. Keep the candidate at full weight while any eligible instance remains. If none remain, discard the candidate for this run and draw from the remaining eligible items under the chosen scope. Stop when no eligible items remain.
- **FR-007** — For each chosen item, Runarr MUST choose one eligible instance uniformly at random with Concurrent Searches off. With it on, send one search concurrently to every eligible instance for that item. Use each instance's own reference. Always request a season search for Sonarr, even for one missing episode.
- **FR-008** — Runarr MUST keep failures isolated by instance. Exclude instances with incomplete library or queue reads and report the reason. Skip records whose content identity cannot be established and flag incomplete coverage. Never match by title alone. After attempting a search, never substitute another target or recipient because of rejection, timeout or a lost reply.
- **FR-009** — Existing History MUST show each selected instance's target when chosen and whether the search was submitted, skipped, failed or unconfirmed. Distinguish no missing content, all candidates queued, a local queue match and an instance not selected by the draw. A complete check with no search succeeds. An unreadable library or queue fails that instance. If every instance fails, the run fails. Otherwise any failure, incomplete coverage or unconfirmed submission makes the run partial. All other runs succeed. Submission alone never establishes a download or import.
- **FR-010** — Each run MUST use current library and queue information alone for selection. Earlier searches, elapsed time, quality profiles and scores MUST NOT influence the draw. Preserve the existing job reports without maintaining a duplicate library or per-item search history.

### Key Entities

- **Search job** — A saved name, selected instances, optional interval and the two settings Search scope and Concurrent Searches.
- **Candidate** — One distinct missing movie or series and season, together with the instances where it passes the library checks in this run. An eligible instance is one of these instances with a readable queue and no queue match for that item.
- **Instance result** — The search or skip decision for one selected instance and any failure or uncertainty.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001** — In the two-movie example with clear queues, X and Y each have a 50% chance of selection. With concurrency off, the three possible requests have probabilities of 25% for X in A, 25% for X in B and 50% for Y in A.
- **SC-002** — In the Sonarr example, only the two monitored, incomplete seasons enter the draw. Disabling series or season monitoring excludes the affected seasons on that instance. Every Sonarr request targets one season. No individual episode searches are sent.
- **SC-003** — With 100 candidates queued everywhere they are missing and one clear candidate, the clear candidate wins within 101 distinct draws. With all 101 queued, selection terminates within 101 draws and sends zero searches.
- **SC-004** — In the four-instance mixed job, **One per provider** sends two requests with Concurrent Searches off and four with it on. Either single-item mode sends one request with it off and two for the same item with it on. In each concurrent pair the second request starts before the first reply if that reply is held.
- **SC-005** — From History alone, an operator can distinguish no missing content, an all-queued draw, a failed queue read and an unconfirmed submission in each of four test runs.
- **SC-006** — With 90 distinct eligible movies and 10 eligible seasons, the probability that the run includes a season is 100% for One per provider, 10% for One combined draw and 50% for One random provider.

## Assumptions

- Radarr determines availability separately for each instance. Sonarr's counts define incomplete seasons within monitored series and seasons. The job requests no upgrades or individual episodes. Each receiving app controls release selection.
- The existing [job controls](../002-job-runner-mvp/spec.md) and [History](../003-separate-job-history/spec.md) apply. This specification replaces the earlier search proposals. Rotation, backoff, outcome polling and additional search settings are outside scope.
