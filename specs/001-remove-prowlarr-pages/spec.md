# Feature Specification: Strip Prowlarr features and make Jobs home

**Feature Branch**: `main` (current branch)

**Created**: 2026-12-24

**Status**: Draft

**Input**: Reduce Runarr to a reusable starting point. Remove Indexers, Search, History, Settings → Indexers and Settings → Download Clients, including all functionality dedicated to them. Keep app connections for future use. Make Jobs the main entry point.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Start on Jobs (Priority: P1)

As a Runarr user, I want to open Jobs directly and reach Settings and System without configuring an indexer.

**Why this priority**: Jobs replaces Indexers at the home address and must work on a fresh installation.

**Independent Test**: Open a fresh installation on desktop and mobile. Visit System, select the logo and reload the page.

**Acceptance Scenarios**

1. **Given** a user who has completed any required sign-in, **When** they open Runarr, select Jobs or select the logo, **Then** they see a page titled Jobs with Jobs active in the menu.
2. **Given** a fresh installation, **When** Jobs loads, **Then** it shows an empty state without setup prompts, sample jobs or job controls.
3. **Given** either screen size, **When** the user opens the main menu, **Then** Jobs, Settings and System are the only top-level entries. System → Tasks still shows system maintenance tasks.

---

### User Story 2 - Run without Prowlarr services (Priority: P1)

As an operator, I want Runarr to work without indexers or download clients, even when I have saved app connections.

**Why this priority**: Removing menu entries alone would leave background activity, external access and startup dependencies in place.

**Independent Test**: Start Runarr with previously configured integrations. Check available operations, run maintenance and health checks, and try old client requests while observing outbound connections.

**Acceptance Scenarios**

1. **Given** an existing installation, **When** Runarr starts and scheduled work runs, **Then** it makes no attempts to contact former indexers, definition sources, download clients or media applications for the removed features. It leaves remote configuration untouched.
2. **Given** a previously authorized client, **When** it requests an indexer feed, search, release download, activity history, indexer statistics, indexer or download client configuration, or indexer synchronization, **Then** the retired operation is unavailable, returns no feature data and triggers no work.
3. **Given** an administrator inspecting System → Tasks and Status, **When** they run health checks, **Then** no retired task, warning or setup recommendation appears. General health checks still run.

---

### User Story 3 - Keep app connections (Priority: P1)

As an administrator, I want to keep managing and testing my app connections so I can reuse them in Runarr.

**Why this priority**: Existing connections must survive the removal of indexer synchronization.

**Independent Test**: Open Settings → Apps on an upgraded installation. Verify a saved connection, then add, edit, test and remove a separate connection while observing requests to the remote app.

**Acceptance Scenarios**

1. **Given** saved connections, **When** the administrator upgrades and opens `/settings/applications`, **Then** the same apps, names, addresses and tags appear. Existing credentials still work without re-entry.
2. **Given** a supported app, **When** the administrator adds or edits a connection and reloads, **Then** the changes persist without any indexer settings. Removing the connection deletes only the local connection.
3. **Given** valid and invalid credentials, **When** the administrator tests one connection or all connections, **Then** each result reports success or failure without exposing secrets, accessing indexers or changing remote configuration.

---

### User Story 4 - Use the remaining administration tools (Priority: P2)

As an administrator, I want to configure Runarr and inspect its health without stale links or settings for removed features.

**Why this priority**: Shared tools must remain usable after their indexer dependencies are gone.

**Independent Test**: Visit every remaining Settings and System destination, save a preference, check tag usage and open a retired bookmark.

**Acceptance Scenarios**

1. **Given** the Settings menu and overview, **When** an administrator opens each listed category, **Then** Apps, Connect (Notifications), Tags, General and UI work. Indexers, Download Clients and Sync Profiles are absent.
2. **Given** a notification configured for health issues and release grabs, **When** the administrator upgrades, **Then** health notifications remain configured and grab options disappear. Tags used by retained notifications remain protected from deletion.
3. **Given** an upgraded installation, **When** an administrator saves a UI preference and reloads, **Then** the change persists and unrelated settings remain intact.
4. **Given** a retired page bookmark, **When** the user opens or refreshes it, **Then** Runarr shows its standard page-not-found view with working navigation. The old home bookmark opens Jobs.
5. **Given** a remaining page, **When** a user checks the header and shortcut help or presses `s` outside a text field, **Then** no indexer search control, shortcut or search action remains.

### Edge Cases

- At a configured base path such as `/runarr`, the home address, logo and old links stay within that installation.
- Old search parameters, scheduled work and saved credentials must never reactivate retired features, even after a restart.
- A connection with synchronization previously disabled remains saved. An unreachable app cannot block Jobs or other settings. A tag used by an app connection remains protected from deletion.
- A tag associated only with retired features has no active uses. A notification configured only for grabs becomes inactive without enabling any other event.
- Removing activity History must leave system events, logs and software update history available.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Runarr MUST make Jobs the first main menu entry and home page on desktop and mobile. Opening home, selecting Jobs or selecting the logo MUST respect existing sign-in rules and the configured base path.
- **FR-002**: Jobs MUST display its title and an empty state independently of any Prowlarr configuration. System → Tasks MUST remain separate.
- **FR-003**: Runarr MUST remove Indexers (including Stats), Search, History, Settings → Indexers (indexer proxies) and Settings → Download Clients, including their dialogs, shortcuts, header controls, links and help entries.
- **FR-004**: Runarr MUST remove all services dedicated to those features. This includes indexer definitions, queries and feeds, proxies, release downloads and dispatch, download client management, activity recording and retrieval, and indexer statistics. No hidden or disabled version of these services may remain available for reactivation.
- **FR-005**: Runarr MUST remove indexer synchronization, its mappings, sync levels, category filters, sync profiles and sync-only fields from Apps. Removing synchronization MUST NOT edit or delete configuration on remote systems.
- **FR-006**: Runarr MUST remove related external operations, commands, scheduled work, health checks, warnings and notifications, including definition updates, app sync, history cleanup and release grab events. Startup and retained workflows MUST operate without requesting retired data.
- **FR-007**: Runarr MUST retain authentication, general and UI settings, tags, health and update notifications, and all six System destinations. Tag usage MUST reflect only retained features. Upgrades MUST preserve unrelated configuration and MUST NOT broaden notification delivery.
- **FR-008**: Runarr MUST show its standard page-not-found view for `/indexers/stats`, `/search`, `/history`, `/settings/indexers` and `/settings/downloadclients`, including links with saved parameters.
- **FR-009**: Runarr MUST retain Settings → Apps and the underlying connection services for all currently supported app types. Administrators MUST be able to list, add, edit, tag and remove connections. Upgrades MUST preserve connection identities, names, addresses, credentials and tags.
- **FR-010**: Test and Test All MUST verify app access through read-only checks, report results per connection and keep credentials private. Managing or testing connections MUST NOT use indexers or modify remote configuration.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On fresh and upgraded installations, desktop and mobile users reach Jobs with zero additional clicks after opening the home address or selecting the logo.
- **SC-002**: All five retired page addresses show the standard missing-page view. A review of navigation, settings, shortcut help and health messages finds zero entry points to retired features.
- **SC-003**: Across startup, restart and a full maintenance cycle, Runarr performs zero retired tasks and makes zero outbound requests on their behalf. No retired operations appear in the published list of supported operations or succeed for a previously authorized client.
- **SC-004**: Users can open all five remaining listed Settings categories and all six System destinations, save a preference and verify it after reloading without configuring any retired service.
- **SC-005**: An upgrade preserves all sampled unrelated settings and retained notification subscriptions, enables zero new notification events and makes zero changes to remote systems.
- **SC-006**: All saved app connections survive upgrade and restart. For each supported app type, administrators can manage a connection and distinguish valid from invalid credentials with zero indexer requests or remote changes.

## Assumptions

- This phase establishes Jobs as an empty landing page. Creating, scheduling, running and recording jobs are outside this feature.
- Apps retains connection management and testing. Future uses of these connections are outside this feature. Shared capabilities such as the general network proxy and system maintenance scheduler stay in place.
- Existing records for retired features may remain inert on upgrade. A destructive purge of stored data is outside this scope. Fresh installations require no retired configuration.
