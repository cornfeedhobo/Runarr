# Feature Specification: Manage media root folders

**Feature Branch** — `main` (current branch)

**Created** — 2026-12-27

**Status** — Draft

**Input** — Bring Radarr’s Settings → Media Management page to Runarr so operators can track media root directories in a familiar place.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Register media roots (Priority: P1)

As an operator, I want to select the folders that hold my media and see the same list whenever I return to Runarr.

**Why this priority** — A saved list of paths is the main reason to add the page.

**Independent Test** — Start with no connected applications and no saved folders. Add two readable folders, one mounted read-only. Restart Runarr and reopen the page.

**Acceptance Scenarios**

1. **Given** an empty list, **when** I open Media Management from the Settings overview or sidebar, **then** I see Root Folders and an Add Root Folder action.
2. **Given** Runarr can read `/media/movies` and `/media/tv`, **when** I select each in the folder browser, **then** each appears immediately, without a separate Save action, and both appear exactly once after restart.
3. **Given** `/media/tv` is already listed, **when** I submit `/media/tv/`, **then** Runarr explains that the folder is already configured and keeps the original entry.
4. **Given** I cancel the picker or submit a missing or unreadable folder, **when** I return to the list, **then** it is unchanged. An invalid submission explains why the path was rejected.

---

### User Story 2 - Check availability and free space (Priority: P2)

As an operator, I want to spot an unavailable library and see how much space remains on each accessible volume.

**Why this priority** — An outage can make a saved path unusable. I need to see which path needs attention while the others remain usable.

**Independent Test** — With two saved roots, make one inaccessible, refresh, restore access and refresh again.

**Acceptance Scenarios**

1. **Given** both folders are readable, **when** I open the page, **then** each row shows its full path and current free space in readable units.
2. **Given** one folder is missing, unreadable or unresponsive, **when** I refresh, **then** its row shows Unavailable and no space estimate. I can still manage both rows.
3. **Given** access has returned, **when** I refresh, **then** the same row clears the warning and shows the latest available space without requiring me to add it again.

---

### User Story 3 - Stop tracking a folder safely (Priority: P3)

As an operator, I want to remove a saved path without changing my files or any connected application.

**Why this priority** — Operators need to retire old paths safely, even after disconnecting storage.

**Independent Test** — Start with two saved roots and a known set of files. Cancel removal once, then confirm it. Compare the saved roots, files and connected application settings before and after.

**Acceptance Scenarios**

1. **Given** I select Remove, **when** the confirmation opens, **then** it names the full path and explains that files will be kept. Cancel leaves the list unchanged.
2. **Given** either an accessible or unavailable root, **when** I confirm removal, **then** only that entry disappears immediately and stays absent after restart. All folders and files remain intact.
3. **Given** Sonarr protects a library path during cleanup, **when** I add or remove that path in Runarr, **then** Sonarr’s settings and the cleanup decision for the same transfer remain unchanged.

### Edge Cases

- Reject blank paths, relative paths and files. Explain the problem and leave the list intact.
- Two simultaneous submissions of the same path leave one entry. The second operator sees a duplicate warning.
- If a readable folder has unknown free space, show a dash. A full volume shows zero. Two roots on one volume may report the same space.
- If the list fails to load, show a load error distinct from an empty list. If a change fails, explain the failure and allow a retry without reporting success.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001** — Runarr MUST expose Settings → Media Management through the Settings overview and sidebar under the existing settings access rules.
- **FR-002** — Operators MUST be able to browse folders visible to Runarr and add multiple existing, readable directories, including read-only directories, without a connected application.
- **FR-003** — Runarr MUST reject invalid, inaccessible and duplicate paths with a reason. It MUST compare absolute paths using the host’s path conventions, ignoring redundant trailing separators.
- **FR-004** — Runarr MUST save each successful addition or confirmed removal immediately and retain the resulting list across restarts. Cancellation MUST leave the list unchanged.
- **FR-005** — On each page load, Runarr MUST show one row per saved path and refresh its availability and free space. It MUST distinguish unknown space from zero free space.
- **FR-006** — Runarr MUST retain unavailable paths, label them Unavailable and keep removal available. A stalled folder check MUST leave other rows usable.
- **FR-007** — Removal MUST require confirmation naming the path and explaining that files are kept. Managing roots MUST never create, modify or delete files or directories in the media library.
- **FR-008** — Runarr MUST keep its list independent of connected applications. Changes MUST leave their settings and existing cleanup safeguards unchanged.
- **FR-009** — Runarr MUST distinguish a failed load from an empty list and report failed changes with an opportunity to retry.

### Key Entities

- **Root folder** — A directory the operator has chosen to track in this Runarr instance, identified by its full path.
- **Folder status** — The most recent observation of a root’s availability and free space. The saved path survives a change in status.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001** — Starting from Settings, an operator can add two known, readable roots within one minute without instructions. Both appear exactly once after restart.
- **SC-002** — With two responsive roots and one unresponsive root, an operator can identify the affected path and manage the other two within ten seconds of opening the page. The first refresh after recovery clears the warning.
- **SC-003** — Across blank, relative, missing, unreadable, file and duplicate path attempts, every rejection gives a reason and adds zero entries.
- **SC-004** — In both accessible and unavailable removal tests, cancellation preserves every entry and confirmation removes exactly one. File contents, connected application settings and cleanup decisions remain identical before and after.

## Assumptions

- Operators configure roots manually. The relevant paths are those visible to Runarr, which may differ from paths in Sonarr or Radarr. Operators provide the necessary mounts and read access.
- Tracking requires read access only. The page does not discover or synchronize roots from other applications.
- Scope covers Radarr’s Root Folders section. Media naming, imports, file management, permission changes, unmapped folder counts and new job behavior are outside this feature.
