# Feature Specification: Jobs and run history

**Feature Branch**: `main` (current branch)

**Created**: 2026-12-25

**Status**: Draft

**Input**: Follow Prowlarr’s table presentation for Jobs and History. Keep the job editor compact. Show one History row per app, grouped by job and run time. Retain runs for 30 days even after job deletion.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Manage jobs from a compact table (Priority: P1)

As an operator, I want to compare saved jobs, see which can run and start or edit one without scrolling past other jobs’ reports.

**Why this priority** — Large reports should never push other jobs out of view.

**Independent Test** — Open Jobs with a manual job, a scheduled job, a running job and a job missing an application. Give one a previous report containing 100 findings. Compare the table with the supplied [Prowlarr Indexers example](../../example-indexers-table.html).

**Acceptance Scenarios**

1. **Given** those four definitions, **when** I open Jobs, **then** I see four aligned, single-line rows ordered by job name, a status legend and a count of four. No report, filename or error narrative appears in the list.
2. **Given** a job with several apps, **when** their labels exceed the available space, **then** I can see how many are hidden and inspect all names without opening the editor or increasing row height.
3. **Given** an available job, **when** I choose Run Now from its row, **then** its status changes in place. Run Now, Edit and Delete stay unavailable for that job until it finishes. Other jobs remain usable.
4. **Given** no definitions or no connected apps, **when** I open Jobs, **then** Add Job remains visible and opens the editor. With no compatible app I can reach Settings → Apps, and Save is disabled.
5. **Given** both tables, **when** I hide Type on Jobs and Elapsed Time on History, **then** each table changes independently. I can restore both columns from their header gears.

---

### User Story 2 - Add or edit a definition in a small dialog (Priority: P1)

As an operator, I want the editor to show just the settings for one job, with the app choices and help available when needed.

**Why this priority** — The common case should fit without scrolling, however many apps are connected.

**Independent Test** — With two compatible apps, create a job targeting both. Reopen it, change the schedule, then repeat with 20 available apps. Compare the closed picker and dialog size in both cases.

**Acceptance Scenarios**

1. **Given** the current built-in job, **when** I choose Add Job, **then** the type dropdown shows **Queue - remove downloads with hash filenames**, the name is prefilled and the schedule defaults to manual. The editor contains no previous run information.
2. **Given** multiple compatible apps, **when** I open the app picker, **then** I can select several without holding a modifier key, use Select all or Clear, and close the picker to see a concise summary. The form does not grow by one line per app.
3. **Given** an existing job, **when** I open its name or wrench, **then** the same compact form shows its saved type, name, apps and interval. Cancel discards edits. Save changes future runs without starting one.
4. **Given** invalid input, **when** I try to save, **then** the editor identifies the affected field and keeps my other choices. A background update cannot overwrite an open draft.

---

### User Story 3 - Inspect runs independently of job definitions (Priority: P1)

As an operator, I want to review what ran, when it ran and what happened across all jobs, including definitions that have since changed.

**Why this priority** — Operators need earlier reports to check whether a connection recovered.

**Independent Test** — Use 19 runs across two jobs within the past 30 days. Include 17 single-app runs and two runs of the same job against two apps. Make the first two-app run partial and the second successful. Compare the 21 app rows with the [Prowlarr History example](../../example-history-table.html).

**Acceptance Scenarios**

1. **Given** those 19 runs, **when** I open History from the sidebar, **then** I see 20 app rows on page 1 and one on page 2. Rows for the same run share the job name and run time. Selecting Date reverses the group order.
2. **Given** two jobs, **when** I choose the History shortcut on one job, **then** I see just that job’s app rows under a visible filter. Clearing it restores all retained history.
3. **Given** one app failed and another succeeded, **when** I inspect their group, **then** I see Partial for the run and distinct Failed and Succeeded rows. Each information icon opens just that app’s evidence. Closing Details preserves the filter, sort and page.
4. **Given** a run finished 29 days ago, **when** I rename or delete the job or remove a connection, **then** the original rows and evidence remain available for one more day. A new job with the same name starts with empty history.
5. **Given** a start targeting two apps, **when** their statuses change, **then** the same two rows update. A rejected request adds no rows.
6. **Given** existing jobs at upgrade, **when** I open History, **then** each known, unexpired app result appears once under its original run. I can distinguish unknown dates and names from recorded values.

### Edge Cases

- A never-run job has an empty filtered History view and no placeholder run. A loading error offers Retry and cannot appear as an empty list or a clean scan.
- If the job or app no longer exists, keep the recorded name and indicate the missing reference. For older reports without an original name, show the known reference and mark the name unknown. Never infer identity from a name.
- If Runarr restarts during a run, mark the run and its unfinished app rows Interrupted. Preserve completed app results. Show a dash for unknown durations. Missed slots and rejected requests leave no rows.
- Two jobs with the same name or two runs with the same displayed time remain distinct groups. When a page splits a group, repeat the job, run time and overall outcome on the next page and mark the continuation.
- If the final row on a page expires, show the nearest remaining page or the empty state. Expiry removes access to the associated details as well.
- If a job becomes busy while its editor is open, preserve the draft, explain why Save and Delete are unavailable and keep the active run unchanged.
- A new run arriving while an older record is open must not change which report the operator sees.

## Requirements *(mandatory)*

### Functional Requirements

#### Jobs table

- **FR-001** — Jobs MUST remain the home page under the current access rules and configured base path. Keep Add Job in the page toolbar. Preserve Settings → Apps and System → Tasks.
- **FR-002** — Match the [Indexers table](../../example-indexers-table.html). Replace cards with one full-width table, a shared header and thin row separators. Keep lengthy help and execution reports out of the list.
- **FR-003** — Use the following default column order. The job name starts sorted A–Z with a visible direction indicator. Selecting the name header reverses it.

| Column | What the operator sees |
| --- | --- |
| Status | Narrow indicator for Ready, Waiting, Running, Some apps missing or All apps missing. Active work takes precedence. |
| Job Name | A link to edit the definition. Names stay identifiable when shortened. |
| Type | The registered job type, shown once per row. |
| Applications | Compact labels for selected apps. Show a remaining count on overflow and make the complete list available by keyboard or touch. |
| Schedule | Manual only or the interval in minutes. |
| Next Run | Local date and time for a scheduled slot, or a dash for manual jobs. |
| Actions | Small, labeled Run Now, History and Edit icons aligned at the right. Use a wrench for Edit. |

- **FR-004** — Below the table, show a status legend and totals for all, scheduled and manual-only jobs. Past outcomes and reports belong in History.
- **FR-005** — Allow Run Now when at least one compatible app remains and the job is idle. Explain missing targets and disabled actions. Keep one run at a time per job. Continue scanning other apps when one fails.

#### Compact job editor

- **FR-006** — Add Job and Edit Job MUST use the same compact dialog. Show job type, name, applications and interval. Preview the selected type’s description and supported apps beside the fields, or below the selector on small screens. Put Save and Cancel in the footer and offer confirmed Delete only while editing an idle job.
- **FR-007** — Populate the type dropdown from available job types. Offer compatible saved apps by name and provider, including several instances of the same provider. Show the selected name or count when closed. Keep the expanded list scrollable and support individual choices, Select all and Clear. Selecting all captures the apps available at that moment.
- **FR-008** — Saving requires a nonblank name, a registered type, one or more distinct compatible apps and a blank or positive whole-minute interval. Preserve selected values and identify invalid fields. Saving, editing, opening details or refreshing MUST never start a scan.

#### Run history

- **FR-009** — Provide a separate History entry in the sidebar and a History shortcut for each job. The shortcut filters by the specific definition, even when names repeat. Show the filter and offer a way to clear it.
- **FR-010** — Follow the [History table](../../example-history-table.html) with a narrow app status icon, Job Name, Application, Trigger, Date, Elapsed Time and a right-aligned History Details icon. Each read-only row represents one selected app in one accepted run, including missing or unreachable apps. Keep rows for the same run together in selection order. Use the recorded job name, shared run time and overall outcome to identify the group. Do not add a separate summary row.
- **FR-011** — Sort groups by run date, newest first, with a direction indicator and stable order for ties. Show the local acceptance time for the group and the individual app’s elapsed time on its row. For older records use the actual start time if acceptance time is unknown. Label undated records Unknown and place them last. Page by 20 app rows. Show first, previous, current/total pages, next, last and total matching app rows. Disable unavailable directions.
- **FR-012** — Update each app row in place from Waiting or Running to Succeeded, Partial, Failed or Interrupted. A failed app and a successful app produce a Partial run. Preserve the existing rules for unchecked downloads and all-app failures. Never copy another app’s evidence or an earlier run’s results into a row.
- **FR-013** — History Details MUST identify the recorded job name, type, trigger, run time and overall outcome. Show only the selected app’s name, outcome, available timing, counts, findings and failure or unchecked reasons. Include titles, references and candidate filenames when available. Distinguish zero findings from incomplete coverage. Exclude credentials, full paths and raw responses.
- **FR-014** — Retain all app rows and details together for 30 days from the end of the run. At expiry, remove the whole group and its details from History. Edits, deletion and restarts MUST neither erase history early nor reset the clock. The deletion confirmation MUST explain that future runs stop and history remains until its original expiry.
- **FR-015** — On upgrade preserve each definition and schedule. Bring forward each available, unexpired attempt once, with one row per recorded target. Use the recorded targets even if the current definition has changed. Never reconstruct overwritten runs.

#### Shared table behavior

- **FR-016** — Both tables MUST use compact rows, aligned headers, a row highlight on hover or keyboard focus and a header gear for column visibility. Keep status, job name and actions visible on both tables. Keep Application and Date visible on History. Other data columns are optional. Changing one table leaves the other unchanged.
- **FR-017** — Provide accessible names and text equivalents for every status and icon action. Preserve keyboard focus on return from a dialog. At narrow widths keep the table layout, allow horizontal scrolling, and keep editor actions reachable. Refreshing or reconnecting preserves drafts, unexpired reports, sorting and filters.

### Key Entities

- **Job definition** — Current name, type, selected apps and schedule. A definition can have zero or many runs. Availability and next run describe its current state.
- **Run** — A manual or scheduled attempt that groups app results under the recorded job name and run time. It has one overall outcome and one expiry for the group.
- **App result** — One History row and its details for a single app in a run. The same download reference on another app represents independent evidence.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001** — At 1280 × 800 and standard zoom, at least ten ordinary job rows fit below the shared header without vertical scrolling. A normal row is approximately 38 pixels high, within four pixels of the Indexers example. Adding 100 findings or selecting 20 apps changes its height by zero pixels.
- **SC-002** — At the same viewport, both editor modes fit within 820 × 420 pixels with the picker closed and no errors. All four fields and footer actions are visible without scrolling. Changing from two to 20 available apps leaves the closed dialog the same size.
- **SC-003** — From a job, an operator can reach a visible app’s report in two actions, opening filtered History and selecting Details. Closing Details returns to the same page. At 375 pixels wide, the same actions and job editing remain accessible.
- **SC-004** — Seventeen single-app runs and two two-app runs yield 19 groups and exactly 21 app rows over two pages. Reversing Date keeps each group’s rows consecutive and in the same internal order. A rejected start adds zero rows.
- **SC-005** — After a partial two-app run followed by a successful two-app run, an operator can distinguish the two groups and identify the failed app, its reason and the other app’s findings without logs. The four rows retain their original names and evidence after job deletion.
- **SC-006** — Upgrading three saved jobs with one recent single-app attempt, one recent two-app attempt and one expired attempt yields three definitions, their original schedules and exactly three app rows. Reopening either page creates no entries and triggers no scans.
- **SC-007** — Delete a job 29 days after its two-app run ended. Both rows and details remain available immediately before the 30-day boundary. At the boundary, both disappear together, the total drops by two and a newer run remains available.

## Assumptions

- The supplied pages define presentation and interaction patterns. Use Runarr terminology and the existing theme. The Indexers example supplies the 38-pixel row height. The History example supplies the default 20-row page. The compact dialog dimensions are proposed acceptance targets because the supplied pages contain no editor.
- This feature supersedes the [job runner MVP](../002-job-runner-mvp/spec.md) rules for inline reports, replacing the last result and deleting a job’s evidence. Earlier attempts already overwritten before upgrade cannot be recovered.
- The 30-day window is 720 hours from completion, or from recognition of an interruption when no finish time exists. Active runs do not expire. For older records without an end time, use the recorded start time or, if undated, the first upgrade time for retention only. Keep unknown historical times visibly unknown.
- The existing supported job types, saved connections, authenticated access, manual starts, interval scheduling and scan rules remain in effect. This History covers Runarr job runs only. Prowlarr indexer activity, system maintenance, new job types, event triggers, reruns from History, bulk changes and manual cleanup controls are outside scope.
