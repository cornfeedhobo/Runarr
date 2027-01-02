# Feature Specification: Queue - remove downloads from the wrong series

**Feature Branch** — `main` (current branch)

**Created** — 2026-12-26

**Status** — Draft

**Input** — Add a Runarr job that removes completed downloads matched to the wrong series from both Sonarr's queue and the downloader.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Clear confirmed mismatches (Priority: P1)

As an operator, I want one job to clear downloads that belong to another series so they stop blocking the intended episodes in Sonarr.

**Why this priority** — A release can carry the requested series ID even when it contains a different show. Removing only the queue entry can let it return.

**Independent Test** — Configure the job for one Sonarr instance with the two blocked releases below. Select **Remove from Download Client**, leave **Do not Blocklist** selected and check **Confirm enabled**. Supply episode listings for both pairs of shows. Use Run Now and check both Sonarr and its downloader.

**Acceptance Scenarios**

1. **Given** Sonarr expects *Star Trek: The Next Generation* S02E11 “Contagion”, **when** the release names *Star Trek* S02E11 “Friday's Child” and the episode listing confirms the original series, **then** remove that download from both places even if the original series is outside the library.
2. **Given** Sonarr expects *Total Drama* (2007) S01E03 “The Big Sleep”, **when** the release names *Total Drama Island* S01E03 “Drown Town Abbey” and the listing confirms the 2023 series, **then** remove that download from both places. Keep the existing copy of “The Big Sleep” and leave both series unchanged.
3. **Given** the operator saves the job with an interval, **when** the first scheduled run starts, **then** it applies the same rules as Run Now. Saving alone changes neither queue. A second run on the cleared queues removes nothing.
4. **Given** Confirm enabled is unchecked, **when** a manual or scheduled run finds a match, **then** History shows a preview and the job sends no writes.
5. **Given** confirmation is enabled, **when** the operator selects Ignore Download or Change Category, **then** request that action through Sonarr and preserve the download. Skip Change Category when the client has no post-import category.

---

### User Story 2 - Preserve ambiguous downloads (Priority: P1)

As an operator, I want localized titles, alternate numbering and mixed downloads left for review so cleanup cannot discard usable episodes.

**Why this priority** — All 35 downloads in the observed queue shared the same warning about matching by ID. Only two identified another series.

**Independent Test** — Add the 29 *Rocko's Modern Life* releases and four *Cowboy Bebop* releases to the first test. Give all 35 the same warning.

**Acceptance Scenarios**

1. **Given** Spanish releases named *La Vida Moderna de Rocko*, many with two segments per file, **when** the numbering or title differs from Sonarr, **then** retain all 29 downloads.
2. **Given** *Kauboi bibappu* S01E13–16, **when** the episode titles match *Cowboy Bebop* under different numbers, **then** retain all four even if the library already has those episodes.
3. **Given** several queue rows refer to one download, **when** any part could belong to the intended series or cannot be identified, **then** leave the entire download alone. If every part confirms the same wrong series, remove it once.
4. **Given** a release changes, starts importing or disappears before removal, **when** the job rechecks it, **then** skip it and leave any replacement untouched.

---

### User Story 3 - Verify cleanup in History (Priority: P2)

As an operator, I want to see why each blocked download was removed or kept and whether the downloader actually removed it.

**Why this priority** — An empty Sonarr queue alone cannot confirm the downloader's result.

**Independent Test** — Run against two Sonarr instances. Make one queue unreadable and let the other clear a queue entry without confirming downloader removal.

**Acceptance Scenarios**

1. **Given** one queue cannot be read in full, **when** the job runs, **then** it makes no removals for that instance, reports the failure and continues with other selected instances.
2. **Given** Sonarr clears an entry but the downloader's result is unknown, **when** I open History, **then** I see which side is unconfirmed, why the release qualified and a partial result. The job makes no second attempt in that run.
3. **Given** a complete check with no qualifying downloads, **when** I open History, **then** I see a successful run with zero removals and can distinguish it from an incomplete check.
4. **Given** an episode lookup fails for one download and the downloader rejects removal of another, **when** the run finishes, **then** History shows a partial result, the skipped lookup and the rejected removal separately. Other eligible downloads still receive cleanup.

### Edge Cases

- An ID match, unfamiliar title, episode title difference, duplicate or import warning alone never qualifies. A shared series name or reboot without a unique episode match stays queued.
- An active, paused, failed, pending or already imported download stays untouched. A missing or ambiguous link to the downloader prevents removal.
- A pack split across queue pages is one download. A valid or unknown member protects the whole pack. Identical release names on different clients do not link the downloads.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001** — Jobs MUST offer **Queue - remove downloads from the wrong series** for one or more saved Sonarr instances using the usual name, Run Now and optional interval. Explain before saving that removal also affects the downloader and may delete downloaded files. Only manual and scheduled starts may perform cleanup. Both MUST default to preview until the operator checks **Confirm enabled**.
- **FR-002** — Runarr MUST read each selected instance's entire current queue, including unknown entries, before acting on that instance. Evaluate all rows belonging to the same downloader and download together. Only completed downloads blocked at import with a known intended series and an unambiguous downloader reference may qualify.
- **FR-003** — The release's series name or recognized alias, season and episode number, and episode title MUST together identify the same single alternative series for every episode in the download. Verify against episode listings independent of the grab. Ignore case, punctuation and spacing. Check the intended series for alternate titles, combined segments and different episode ordering. If it also fits or any part lacks confirmation, keep the download. The grab's series ID alone cannot establish the release's actual series.
- **FR-004** — Immediately before removal, Runarr MUST confirm that the same download, contents, intended series and blocked state still qualify. Skip changed or missing items. Apply the selected **Removal Method** once through Sonarr. Default to Remove from Download Client. Never act on a title alone.
- **FR-005** — The job MUST preserve library files, series, monitoring settings and unrelated downloads. It MUST NOT import, remap or directly delete files. **Blocklist Release** defaults to Do not Blocklist. Only Blocklist Only and Blocklist and Search may request blocklisting. Only the latter may request a replacement.
- **FR-006** — Runarr MUST report removal as complete only when both sides confirm it. Record a rejection or an unknown outcome separately for each side. Never retry an uncertain removal during the same run. Later runs MUST evaluate the current queue afresh.
- **FR-007** — History Details MUST show counts by outcome for each selected instance and give each blocked download's title, reference when available, intended series, identified alternative when known, reason and removal outcome. Exclude credentials, full paths and raw responses.
- **FR-008** — An incomplete queue read MUST fail that instance without cleanup. A failed evidence lookup, rejected removal or unconfirmed result MUST mark an otherwise readable instance Partial. A complete check with only deliberate skips or confirmed removals succeeds. Continue with other downloads and instances and use the existing overall run outcomes.

### Key Entities

- **Cleanup job** — A named selection of Sonarr instances with an optional interval, confirmation checkbox, removal method and blocklist choice.
- **Blocked download** — One transfer, its associated queue entries, intended series and release details.
- **Removal result** — The evidence for keeping or removing a download and the observed outcome in Sonarr and the downloader.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001** — In one enabled Remove from Download Client run against the 35-download example with complete episode listings and successful removals, exactly two downloads disappear from both places. All 33 others remain and zero library files change.
- **SC-002** — Across tests with ambiguous titles, incomplete packs, stale entries and active downloads, zero affected downloads are removed. A confirmed pack with multiple rows receives one removal. An immediate repeat run causes zero additional removals.
- **SC-003** — From History alone, an operator can explain both confirmed mismatches and distinguish a deliberate skip, an unreadable queue, a rejected removal and an unconfirmed downloader result in all four test cases.

## Assumptions

- The existing [job controls](../002-job-runner-mvp/spec.md) and [History](../003-separate-job-history/spec.md) apply. The job targets Sonarr only.
- Confirmation depends on access to episode listings independent of the grab, including shows outside the local library. Missing information leaves the download in place. The job uses release metadata and does not inspect video content.
- Removal covers the associated downloader entry and any files its normal removal policy deletes. If the downloader outcome cannot be verified, the operator can follow up from History. Cleanup of orphaned downloader entries is outside scope.
