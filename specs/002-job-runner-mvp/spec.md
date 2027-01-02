# Feature Specification: Job runner MVP

**Feature Branch**: `main` (current branch)

**Created**: 2026-12-24

**Status**: Draft

**Input**: Build a job runner MVP using one or more saved Arr connections. The first built-in job identifies completed downloads awaiting import where all media filenames look like hashes. It runs on demand or on a schedule. No Arr events trigger this job.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Find downloads with only hash-like filenames (Priority: P1)

As an operator, I want to run **Queue - remove downloads with hash filenames** from Jobs and see which completed downloads may need help importing, without changing the queue or files.

**Why this priority**: One readable filename can change the diagnosis. I need a finding for the whole download, with enough evidence to check it myself.

**Independent Test**: Use a saved app with a completed download containing only hash-like media filenames, a mixed-name download and an active download. Save a job, select Run Now and compare the findings with the source queue.

**Acceptance Scenarios**

1. **Given** no compatible connection, **When** I open Jobs, **Then** Add Job opens the type dropdown and offers Settings → Apps. Save stays disabled until I select a compatible app.
2. **Given** two compatible connections, **When** I save a named job for one and reopen Jobs, **Then** I see the selected app and “Never run”. Neither app has been scanned.
3. **Given** a completed download awaiting import with two hash-like media filenames and a subtitle, **When** I select Run Now, **Then** the job scans only the selected app, succeeds and reports one matching download with both media filenames and the reason.
4. **Given** two queue entries for the same download, **When** one import candidate has a readable name and the others look like hashes, **Then** the entire download counts as checked and produces no finding.
5. **Given** only active downloads and already imported items, **When** I run the job, **Then** it succeeds with zero eligible downloads and zero findings.
6. **Given** a scan with findings, **When** I compare the app and files before and after the run, **Then** the job has made no changes.

7. **Given** several saved apps, **When** I choose a job type, **Then** I see its description and a checkbox for each compatible app, with the app name and provider. I can select individual apps or use Select all and Clear.
8. **Given** a job targeting two apps, **When** I reopen it, **Then** the type and both selections are intact. A single Run Now or scheduled start checks both. Identical download IDs in different apps produce independent results.
9. **Given** one missing or unreachable app, **When** another app can be scanned, **Then** the run is partial and I see the issue and the other app's results separately.

---

### User Story 2 - Check the queue on a schedule (Priority: P1)

As an operator, I want to schedule the same scan and see when it will run next, even when my browser is closed.

**Why this priority**: Repeated checks help me notice new import problems without inspecting every download myself.

**Independent Test**: Set a two-minute interval and close the page. Reopen Jobs after the first run and note its start time. After the next due time, verify a new scheduled start. Remove the interval and verify that Run Now still works.

**Acceptance Scenarios**

1. **Given** a new interval, **When** I save it, **Then** the first run is due one interval later. Each following run is due one interval after the previous due time.
2. **Given** a scheduled job, **When** I run it manually between due times, **Then** the displayed next due time stays the same. An incoming Arr event never starts this job.
3. **Given** an idle job, **When** I change the interval, **Then** the new interval starts at save time. Removing it clears the next due time and leaves Run Now available.
4. **Given** a failed scheduled run, **When** the app recovers before the next due time, **Then** the next scheduled scan succeeds without intervention.

---

### User Story 3 - Tell a clean scan from an incomplete one (Priority: P1)

As an operator, I want to see what the job could inspect so I can trust a result of zero findings.

**Why this priority**: An inaccessible file list can hide a download with hashed filenames.

**Independent Test**: Compare an empty queue, a scan with one inaccessible download and a failed connection. Restore access and repeat the scan.

**Acceptance Scenarios**

1. **Given** one confirmed match and a download with missing candidate information, **When** the scan finishes, **Then** it reports a partial result, keeps the match and identifies the unchecked download and reason.
2. **Given** the queue cannot be read completely, **When** I inspect Jobs, **Then** I see a failed attempt and the reason. A previous result cannot appear as the current result.
3. **Given** a failed run, **When** I correct the connection in Settings → Apps and run again, **Then** the job uses the updated settings and shows the fresh result without asking for credentials.

### Edge Cases

- A hash-like folder or release title with a readable media filename produces no finding. A readable folder cannot disqualify a download whose candidate filenames all match.
- An empty list, a missing filename or an incomplete list leaves the download unchecked. A download with no known candidates never qualifies by default.
- If a manual start and scheduled start coincide, only one runs. Further manual starts show that the job is busy. A skipped scheduled run never runs late.
- A removed app stays visible as missing. Jobs blocks new starts only when no compatible target remains. Recreating an app with the same name does not reassign jobs.
- If Runarr restarts during a scan, the attempt shows as interrupted. Missed intervals are skipped and the next future due time remains visible.
- A blank job name or invalid interval leaves the saved job unchanged and identifies the field to correct. Editing or deleting a busy job is blocked until the attempt ends.
- Deleting an idle job removes its result and schedule. The saved connection, other jobs and System → Tasks remain unchanged.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Jobs MUST remain the home page under existing access rules and the configured base path. Authorized operators MUST be able to list, create, edit, run and delete jobs separately from System → Tasks. Jobs MUST link to Settings → Apps when no compatible app is saved.
- **FR-002**: Saving a job MUST require a nonblank name, a registered job type and one or more distinct compatible saved apps. Runarr MUST explain invalid fields and preserve previous settings on a failed save. Saving and viewing MUST NOT start scans.
- **FR-003**: Each run MUST use each selected connection's current settings to inspect its entire queue separately. It MUST consider only completed downloads still awaiting import and group all entries for the same download, even across queue pages.
- **FR-004**: For each eligible download, the job MUST inspect the media files the app identifies as import candidates, including rejected candidates. It MUST ignore directory names, release titles and non-media extras such as subtitles and artwork.
- **FR-005**: The job MUST flag a download exactly once if the candidate list is complete, contains at least one file and every filename matches the hash rule in Assumptions. One nonmatching filename rules out a finding. The job MUST label findings as suspected import problems.
- **FR-006**: For each finding, Jobs MUST show the download title, its identifying reference in the app, the matching filenames and why it was flagged. The scan MUST NOT import, rename, remove, retry or blocklist anything, change remote settings or request replacements.
- **FR-007**: A complete queue scan MUST report counts of eligible, checked, flagged and unchecked downloads. Flagged downloads are a subset of checked downloads. If any candidate list is empty, unavailable or incomplete, the result MUST be partial and identify each unchecked download and reason. A fully checked queue MUST report success regardless of the number of findings.
- **FR-008**: If a queue cannot be read in full, that app’s scan MUST fail and explain why, distinguishing rejected credentials, unreachable apps, timeouts and invalid responses. Results and logs MUST omit credentials, raw responses and full file paths.
- **FR-009**: This job MUST support Run Now and an optional interval in positive whole minutes, off by default. It MUST offer no event triggers and ignore all Arr events. Runarr MUST show the next due time and follow Story 2 even after a failure or restart, skipping missed intervals.
- **FR-010**: Runarr MUST allow at most one pending or running attempt per job. It MUST reject competing manual starts with a busy message, skip competing scheduled starts and block edits and deletion until the attempt ends.
- **FR-011**: Jobs MUST show the latest attempt's targets, manual or scheduled trigger, start and finish times when known, and state (waiting, running, succeeded, partial, failed or interrupted). Jobs with no attempts MUST show “Never run”. Job settings and the latest result MUST survive restarts. Unfinished attempts MUST become interrupted without replay.
- **FR-012**: Removing a connection MUST leave other targets usable. When all targets are missing, Run Now MUST be disabled and scheduled slots skipped. Deleting an idle job MUST remove only that job, its schedule and its result.
- **FR-013** — The create and edit forms MUST populate the job type dropdown from registered handlers. Only **Queue - remove downloads with hash filenames** exists today. The type determines the compatible applications. The app picker MUST support multiple selections including several instances of one provider. Selecting all saves the current IDs. Adding an app later never opts it in automatically.
- **FR-014** — Each attempt MUST continue after an app fails and show each app’s result. Totals MUST include only apps whose queues were read completely. A mix of successful and failed apps or any unchecked downloads means partial. If all apps fail, the attempt fails without stale totals. Editing selections MUST preserve the original report until the next start.

### Key Entities

- **Job** — A named definition with one job type, a list of saved app IDs and an optional interval.
- **Run** — One attempt, its trigger, targets, timing, overall outcome and per-app counts, reasons and findings.
- **Download** — One completed transfer awaiting import, potentially represented by multiple queue entries. Its candidate filenames determine whether it is flagged.
- **Finding** — Evidence from one run that every known import candidate in a fully inspected download has a hash-like name.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With a working saved app and the three downloads in Story 1's independent test, an operator can create a job, run it and identify the flagged download and its filenames in under two minutes without re-entering credentials or opening logs.
- **SC-002**: In a queue with two all-hash downloads, one mixed pack split across pages, one readable download, one empty candidate list, one inaccessible list and an active transfer, the result is partial with six eligible, four checked, two flagged and two unchecked. The active transfer contributes to no count.
- **SC-003**: Across manual and scheduled tests, the job makes zero changes to files, queue entries or remote configuration. Ten incoming Arr events produce zero runs.
- **SC-004**: With Runarr online and the job idle at each due time, five consecutive scheduled scans start within 60 seconds of their due times. Simultaneous manual and scheduled starts produce one attempt. Three missed intervals produce zero catch-up runs.
- **SC-005**: In separate trials for an empty queue, an unreadable candidate list, a failed queue request and an interrupted run, an operator can distinguish all four outcomes from Jobs alone and rerun after recovery.
- **SC-006** — Select two compatible apps in one definition. Verify that editing and restarting preserve both. Confirm two reports for matching IDs in different apps. Fail or remove the first app and verify partial status with the second app’s findings intact.

## Assumptions

- **Hash rule** — Remove the final extension from the filename. The entire remaining name must be exactly 32, 40 or 64 hexadecimal characters, ignoring case. For example, `0123456789abcdef0123456789abcdef.mkv` qualifies. Adding `.1080p` before `.mkv` disqualifies it. This is a filename heuristic. It cannot prove the cause of a stalled import.
- **App coverage** — The initial targets are Sonarr and Radarr. The saved app supplies the queue and candidate filenames. Runarr needs no direct access to download storage or download clients. No minimum waiting time is assumed.
- **Scope** — This is the only built-in job in the MVP. Arr events remain a future trigger for jobs that opt in. This job needs no event setup. Script execution, automatic cleanup, notifications, retries, calendar rules and history beyond the latest attempt are deferred.
