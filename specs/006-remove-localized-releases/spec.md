# Feature Specification: Remove localized releases

**Feature Branch** — `main` (current branch)

**Created** — 2026-12-26

**Status** — Draft

**Input** — Find blocked Sonarr downloads whose series titles are in an unwanted language, clear them from Sonarr and the downloader, and ask Sonarr to search again for the affected episodes.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Preview unwanted title languages (Priority: P1)

As an operator, I want to select Spanish and see exactly which blocked releases use a Spanish translation of the intended series name before I risk removing downloads.

**Why this priority** — The same import warning covered translated titles, alternate episode numbering and downloads of the wrong show. Only an exact, unambiguous translation in a selected language should trigger this job.

**Independent Test** — Reproduce HD Balanced result 480 with its 49 transfers and 129 library series. Select Spanish, **Remove from Download Client** and **Blocklist and Search**. Leave **Confirm enabled** unchecked. Compare manual and scheduled previews.

**Acceptance Scenarios**

1. **Given** the 29 *La Vida Moderna de Rocko* releases and an English-original series with no Spanish preference, **when** the job runs, **then** it identifies all 29 as Spanish title matches. These include S02E01 “I Have No Son” and files with two segments. Each result shows the intended series, matched translation and proposed action.
2. **Given** *Total Drama* lists *Total Drama Island* as a Spanish translation and another series is named *Total Drama Island (2023)*, **when** the job checks “Drown Town Abbey” queued for the original series, **then** it reports a shared title, names both series and excludes the transfer from cleanup.
3. **Given** the 13 releases queued for *Total Drama Island (2023)*, four *Kauboi bibappu* releases, one *Star Trek* release and one *The X-Files* release, **when** the job runs, **then** none qualifies. Both previews leave all 49 transfers, library files, blocklists and searches unchanged.

---

### User Story 2 - Clear downloads and search again (Priority: P1)

As an operator, I want to clear the unwanted Rocko releases and have Sonarr look for replacements without manually processing 29 transfers.

**Why this priority** — A queue entry can reappear while the downloader still holds it. A new search can also grab the same release again.

**Independent Test** — Use Story 1's example with all 29 Rocko transfers completed, safely isolated and linked to known Sonarr episodes. Enable cleanup, run once with successful removal and replacement requests, then repeat with the 20 protected transfers still present.

**Acceptance Scenarios**

1. **Given** the preview settings and **Confirm enabled** checked, **when** the operator saves the job, **then** saving sends no requests to change Sonarr. On the next manual or scheduled run, Sonarr receives one **Remove from Download Client** action with **Blocklist and Search** for each qualifying transfer.
2. **Given** all actions succeed, **when** the job finishes, **then** the 29 original Rocko transfers are absent from Sonarr and the downloader. Sonarr has been asked to block those releases and search for their associated episodes. All 20 other original transfers and all existing library files remain intact.
3. **Given** multiple queue rows for one transfer across pages, **when** every member qualifies, **then** the job acts once for the whole transfer. The affected episodes come from Sonarr's existing associations. Runarr never infers additional episodes from paired segment titles or starts a second search for the same action.
4. **Given** a successful run followed by a repeat, **when** the original transfers are gone, **then** the job sends no further requests for them. An active replacement is left alone.
5. **Given** the operator selects **Ignore Download** with **Blocklist Only**, **when** the job runs, **then** Sonarr is asked to ignore and blocklist the release without deleting files or searching. With **Do not Blocklist**, the same action requests neither blocklisting nor a search.

---

### User Story 3 - Respect language preferences and changing evidence (Priority: P1)

As an operator, I want Sonarr's explicit language preferences to protect wanted releases even when I have enabled cleanup across multiple series.

**Why this priority** — The title identifies the release's naming language. It cannot establish which audio tracks the file contains.

**Independent Test** — Hold a Spanish title fixed and change the selected languages, the series' Sonarr profile and one transfer member independently. Compare preview and enabled decisions.

**Acceptance Scenarios**

1. **Given** the series' assigned profile explicitly favors Spanish, **when** the job matches a Spanish title, **then** History shows the match and the protecting preference. The job takes no action. Changing the profile to favor Spanish after a preview also protects the transfer.
2. **Given** a Spanish-original series, an English series title with a Spanish episode title, or Spanish audio alone, **when** the job runs, **then** none qualifies on that evidence. Removing Spanish from the job's selection also protects Spanish releases.
3. **Given** a unique Spanish series title and no protecting preference, **when** the file is a stream pointer with unknown audio, **then** the title rule still applies. Preview explains that even a release containing English audio could be removed.
4. **Given** one member has a conflicting series name, a different target series or an active download, **when** the job checks the transfer, **then** it skips the whole transfer. A changed or missing transfer at final review receives no action.

---

### User Story 4 - Verify the outcome in History (Priority: P2)

As an operator, I want to distinguish a successful cleanup from a failed check, a rejected request or a search that has yet to find a replacement.

**Why this priority** — A cleared queue entry alone cannot prove that the downloader removed the release or a new download started.

**Independent Test** — Make one Sonarr instance unreadable. On another, reject one removal, delay confirmation for another and accept a third without finding a replacement.

**Acceptance Scenarios**

1. **Given** an incomplete queue or series catalog, **when** the job runs, **then** no cleanup occurs on that instance. History identifies the failed check once and the other instance proceeds.
2. **Given** a rejected request or an uncertain response, **when** the run ends, **then** History distinguishes rejection from uncertainty and reports a partial result. Runarr sends no separate search or duplicate removal for either transfer.
3. **Given** Sonarr accepts **Blocklist and Search** and the old transfer disappears from both systems, **when** no replacement has been observed, **then** History reports the removal and search request separately. It makes no claim that a replacement was found.

### Edge Cases

- A translation shared by multiple languages, a region that cannot be distinguished, a missing original language or an unavailable profile prevents action. A profile on one instance cannot authorize cleanup on another.
- A pack with an unknown member, an ambiguous downloader reference, a shared output folder or a path inside a protected library stays untouched.
- A re-grab with the same title and a different transfer identity cannot inherit the old removal decision. A previously accepted request with an uncertain outcome must be reconciled before another attempt.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001** — Jobs MUST offer **Remove localized releases** for one or more saved Sonarr instances with the usual name, optional interval and **Run Now**. Require an explicit selection of one or more **Title languages to remove**. Start with no languages selected and **Confirm enabled** unchecked. Saving alone MUST cause no cleanup.
- **FR-002** — Manual and scheduled runs MUST default to preview and use identical eligibility checks. Before enabling cleanup, explain that title matching can remove a release with wanted audio, client removal may delete downloaded files, and replacement searches may start downloads. Preview MUST show proposed actions without changing either system.
- **FR-003** — Read each selected instance's entire queue and series catalog before acting. Group all rows for the same client and transfer across pages. Only completed, import-blocked transfers with an unambiguous identity, one intended series and known affected episodes may qualify.
- **FR-004** — Match the series portion of the release name exactly to a recorded Sonarr translation of the intended series in a selected language different from its original language. Normalize Unicode, case, punctuation and spacing. Preserve words, accents and meaningful numbers. An original or usual series name, episode title, audio label, alias alone or import warning cannot qualify. Use deterministic comparisons without language models, guesses or show-specific exceptions.
- **FR-005** — Check the name against every series' usual name, original title, aliases and translations in that instance. Include comparisons without a trailing year to detect remakes and ordinary title variants. Require one series and one unambiguous translation language. Preserve conflicting or incomplete matches. The release title establishes the naming language only. Audio inspection and segment-to-episode mapping are outside this job.
- **FR-006** — Protect a match if the series' current Sonarr profile explicitly rewards or requires the matched language or regional variant. If the applicable preference is missing because the profile could not be read, is contradictory or cannot be interpreted, skip the transfer. A readable profile with no such preference leaves the operator's selected title rule in effect. Never change Sonarr preferences.
- **FR-007** — Apply the [existing cleanup safeguards](../005-remove-wrong-series-downloads/spec.md) to every member. Verify isolated output, candidate files, downloader identity and any configured downloader checks. Immediately before acting, recheck the current job settings, transfer, contents, episode associations, title match, profile and blocked state. A conflict, change or unsafe member MUST protect the whole transfer.
- **FR-008** — Use the existing **Removal Method** and **Blocklist Release** choices. For this job, preselect **Remove from Download Client** and **Blocklist and Search** in preview. Show both actions before confirmation. **Blocklist Only** MUST block without searching. **Do not Blocklist** MUST do neither. Honor non-deleting methods without falling back to deletion. Never import files, remap episodes, modify the library or write directly to the downloader.
- **FR-009** — Request the selected actions once per eligible transfer through Sonarr. For **Blocklist and Search**, request replacements as part of the removal for the affected episodes only. Do not launch an additional series or season search. Prevent duplicate actions on overlapping runs, retries and uncertain outcomes.
- **FR-010** — Confirm queue clearance separately from downloader removal. For **Remove from Download Client**, only report full removal when both are confirmed. Record a requested search separately from any observed replacement. An accepted request alone cannot establish either removal or a new download.
- **FR-011** — History Details MUST show the instance, mode, settings, totals checked, title matches, eligible transfers and attempted actions. For each transfer, show the release, intended series, matching translation and language, any collision or protecting preference, affected episodes, decision and observed outcomes where known. Distinguish preview, deliberate skip, failed check, rejection, unconfirmed action and confirmed result. Exclude credentials, full paths and raw responses.
- **FR-012** — A failed shared queue or catalog check MUST fail that instance before cleanup. Identify the failed operation and available status once. Preserve unknown counts as unknown. Individual lookup failures, rejected actions and unconfirmed outcomes MUST produce a partial result while independent work continues. A complete evaluation with deliberate skips alone may succeed.

### Key Entities

- **Localized release job** — The selected instances, unwanted title languages, schedule, confirmation state and Sonarr cleanup choices.
- **Title decision** — The release's series name, intended series, matching translation, language, competing names and applicable Sonarr preferences.
- **Blocked transfer** — One downloader entry with all associated queue rows, files and affected Sonarr episodes.
- **Cleanup result** — The decision, requested actions, queue and downloader observations, and replacement search status.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001** — Repeated previews of the 49-transfer example identify exactly 29 unique Spanish title matches, one shared-title conflict and 19 other transfers regardless of page order. Preview causes zero changes.
- **SC-002** — With all 29 Rocko transfers passing the safety checks and Story 2's settings, one enabled run makes 29 removal requests with replacement searches. All 29 original transfers clear from both systems on success. The 20 other transfers and all library files remain unchanged.
- **SC-003** — Tests covering protected languages, original titles, ambiguous translations, mixed packs, changed downloads and incomplete scans produce zero destructive actions or searches for the affected transfers. Repeating a completed run produces zero duplicate requests.
- **SC-004** — From History alone, an operator can distinguish a protected title, a preview, a failed scan, a rejected removal, an unconfirmed downloader result and a requested search without a confirmed replacement in all six cases.

## Assumptions

- The existing [job controls](../002-job-runner-mvp/spec.md), [History](../003-separate-job-history/spec.md) and [cleanup choices](../../docs/queue-remove-downloads-from-the-wrong-series.md) apply. The wrong-series job remains separate.
- Selecting Spanish expresses a preference against releases with Spanish series titles. The operator accepts that a translated title can accompany any audio language. The 29 recorded matches establish detection coverage. Live eligibility depends on current preferences and transfer safety.
- Sonarr manages blocklisting and replacement selection. It may find no suitable replacement. The job preserves the series' quality and language settings and does not guarantee the audio of a future download.
