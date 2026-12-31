# Research — Manage media root folders

This design uses the [feature assumptions](spec.md#assumptions). Operators register directories in Runarr’s own filesystem. A read-only mount is sufficient. The local Radarr reference is commit `720d80b20953406f8c71c3b62564606d6f52092c`. Paths in the next table are relative to that checkout.

## What to take from Radarr

| Behavior | Radarr source at the pinned revision | Runarr adaptation |
| --- | --- | --- |
| Navigation | `frontend/src/App/AppRoutes.tsx:102`, `frontend/src/Components/Page/Sidebar/PageSidebar.tsx:122`, `frontend/src/Settings/Settings.tsx:15–20` | Keep the route and both entry points. Describe root folders in the overview. |
| Independent fieldset | `frontend/src/Settings/MediaManagement/MediaManagement.tsx:139–147,521–524` and `frontend/src/Store/Actions/Settings/mediaManagement.js:53–54` | Keep the Root Folders fieldset. The naming and configuration saves elsewhere on the page are unrelated. |
| List and row | `frontend/src/RootFolder/RootFolders.tsx:14–76` and `frontend/src/RootFolder/RootFolderRow.tsx:23–93` | Keep the table, unavailable label, free space and confirmation. Drop the movie import link and unmapped count. |
| Picker and requests | `frontend/src/Settings/MediaManagement/RootFolder/AddRootFolder.tsx:13–74`, `frontend/src/Store/Actions/rootFolderActions.js:43–90` and `frontend/src/Store/Selectors/createRootFoldersSelector.ts:7–14` | Preserve selection, immediate add/remove and path ordering. |
| Resource boundary | `src/Radarr.Api.V3/RootFolders/RootFolderController.cs:34–75` and `RootFolderResource.cs:9–54` in the same directory | Use Runarr v1 and a path-only create request. Keep availability and space server-owned. |
| Persistence | `src/NzbDrone.Core/RootFolders/RootFolder.cs:6–14`, `RootFolderRepository.cs:10–18` in the same directory, `src/NzbDrone.Core/Datastore/Migration/001_initial_setup.cs:15–16` and `TableMapping.cs:67–70` under `Datastore` | Keep one record per path. Derive a comparison key for concurrent submissions. |
| Validation and status | `src/NzbDrone.Core/Validation/Paths/RootFolderValidator.cs:19–29` and `src/NzbDrone.Core/RootFolders/RootFolderService.cs:76–141,215–227` | Keep per-folder failure isolation and record-only deletion. Omit writable checks, library queries, naming logic and folder scans. |
| Tests | `src/NzbDrone.Core.Test/RootFolderTests/RootFolderServiceFixture.cs:56–110` and `src/NzbDrone.Integration.Test/ApiTests/RootFolderFixture.cs:12–52` | Invert the writable requirement. Exercise add/delete without Radarr’s ignored SignalR dependency. |

## What qualifies as readable?

**Decision** — Validate a fully qualified path in the current OS syntax. Use `IDiskProvider.FolderEmpty` solely to attempt one directory enumeration. Either boolean result means access succeeded. Reject a failed check on creation. An existing entry survives failure.

**Rationale** — [DiskProviderBase](../../src/NzbDrone.Common/Disk/DiskProviderBase.cs#L145) delegates to [Empty](../../src/NzbDrone.Common/Extensions/IEnumerableExtensions.cs#L91), which stops at the first entry. This handles empty directories without opening files or traversing their contents.

**Alternatives considered** — `FolderExists` only checks existence. `GetDirectories` ignores access failures. [FolderWritable](../../src/NzbDrone.Common/Disk/DiskProviderBase.cs#L126) writes and removes a test file. Radarr needs write access for imports. Tracking a directory does not.

## How can a stalled mount affect the list?

**Decision** — Start checks concurrently with one five-second deadline per request. Bound outstanding synchronous disk operations across requests and share work already running for the same path. Keep the read result separate from the space result. Return an immutable snapshot at the deadline. Recheck on page load.

**Rationale** — [Unix free space lookup](../../src/NzbDrone.Mono/Disk/DiskProvider.cs#L37) can [inspect other mounts](../../src/NzbDrone.Mono/Disk/DiskProvider.cs#L165). A failed or delayed space lookup says nothing about successful directory access. The five-second budget leaves room for transport and rendering inside SC-002. [Runarr service registration](../../src/NzbDrone.Common/Composition/Extensions.cs#L24) gives interface registrations singleton lifetime. Resolve the service through its interface so the limit spans requests.

**Alternatives considered** — Radarr waits up to five seconds separately for each directory. Sequential waits accumulate. Timing out a caller alone leaves synchronous filesystem work running. A permanent status cache would conceal recovery. No background scanner is needed.

## How do concurrent additions stay unique?

**Decision** — Preserve the normalized display path and enforce a unique comparison key on both databases. Follow [Runarr path comparison](../../src/NzbDrone.Common/Disk/DiskProviderBase.cs#L17). Use a parameterized insert with a targeted conflict clause and returned ID. See [conflict handling](../../src/NzbDrone.Core/Jobs/PendingCleanupRepository.cs#L67) and [ID retrieval](../../src/NzbDrone.Core/Jobs/JobRepository.cs#L77).

**Rationale** — A duplicate returns the same path validation error regardless of database or request ordering. Only the winning submission creates a row. [Current OS validation](../../src/NzbDrone.Common/Extensions/PathExtensions.cs#L139) also needs a fully qualified check because Windows syntax permits a single leading backslash in the existing helper.

**Alternatives considered** — A lookup before insertion races. A unique display path alone misses Windows case variants. Lowercasing every path would merge distinct Unix paths. Resolving symlink targets would couple identity to mount availability.

## Where do UI state and errors belong?

**Decision** — Use the [Settings page shell](../../frontend/src/Settings/Tags/TagSettings.js#L8) and [Jobs request pattern](../../frontend/src/Jobs/Jobs.tsx#L55) with component state, request ordering and the existing [folder picker](../../frontend/src/Components/FileBrowser/FileBrowserModalContent.js#L73). Follow [JobHistoryController](../../src/Runarr.Api.V1/Jobs/JobHistoryController.cs#L9) for a plain versioned controller with async actions, no-store responses and explicit response types.

**Rationale** — One page consumes the list. The picker already uses [pathActions](../../frontend/src/Store/Actions/pathActions.js#L44). [RunarrErrorPipeline](../../src/Runarr.Http/ErrorManagement/RunarrErrorPipeline.cs#L46) provides standard validation errors. [JSON defaults](../../src/NzbDrone.Common/Serializer/System.Text.Json/STJson.cs#L27) omit missing values. Pass only known byte counts to [formatBytes](../../frontend/src/Utilities/Number/formatBytes.ts#L3).

**Alternatives considered** — Radarr shares Redux root folders with movie screens. Runarr has no other consumer. The generic [Created helper](../../src/Runarr.Http/REST/RestController.cs#L146) reloads by ID and would repeat disk work. Return the insert result with its original observation.

## Which paths protect cleanup?

**Decision** — Keep [SonarrCleanupClient.Library](../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs#L51) and [Isolated](../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs#L170) unchanged. No job reads the new table.

**Rationale** — A path in Sonarr may have a different meaning inside Runarr. Removing a local entry must never weaken a remote safeguard.

**Alternatives considered** — Automatic discovery and fallback to local paths introduce ambiguous mappings. Keep existing failures on missing Sonarr evidence. Storage mounts remain operator-managed.
