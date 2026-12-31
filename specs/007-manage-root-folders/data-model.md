# Root folder data model

## Saved root

Migration `052_add_root_folders` adds `RootFolders` to the main database through [TableForModel](../../src/NzbDrone.Core/Datastore/Migration/Framework/MigrationExtension.cs#L20). Recheck the number against the working tree before implementation. Start empty on new and upgraded installations. Leave the log database, jobs, applications and existing migrations untouched.

| Field | Rule | Purpose |
| --- | --- | --- |
| `Id` | Generated positive integer primary key | Stable handle for the row and removal confirmation |
| `Path` | Required text, normalized full path in its original case | What operators see and Runarr reads |
| `PathKey` | Required unique text, derived only by Runarr | Enforce host comparison rules atomically on SQLite and PostgreSQL |

The only operator input is the path. There are no foreign keys, media objects or status columns. A volume can contain several roots. Distinct nested paths are valid. There is no relationship to a remote application’s root ID.

### Validation and identity

1. Reject blank, invalid or partially qualified input before resolving paths. Use `Path.IsPathFullyQualified`, current OS validation and `Path.GetFullPath`. Translate malformed path exceptions into a field error. Never resolve a relative value against the process directory.
2. Remove redundant trailing separators without stripping a filesystem root. Preserve `/`, Windows drive roots and UNC share roots. Do not trim legal Unix spaces or rewrite literal Unix backslashes. Treat symlink names as distinct paths.
3. Derive `PathKey` from the normalized path using invariant uppercase on Windows and the unchanged path elsewhere. Match [Runarr’s comparison](../../src/NzbDrone.Common/Disk/DiskProviderBase.cs#L17). For example, `/media/tv/` and `/media/tv` collide. On Linux `/media/TV` remains distinct.
4. Require a successful read check before insertion. Keep the database connection closed during filesystem calls. Perform a single parameterized insert using `ON CONFLICT ("PathKey") DO NOTHING RETURNING "Id"`. No returned ID means duplicate. Propagate unrelated failures. Never accept a client-provided key or ID.

### Lifecycle

| Event | Saved state | Observable result |
| --- | --- | --- |
| Valid selection and successful insert | One new row | Assigned ID, saved path and observation |
| Cancel, rejection or losing concurrent insert | Unchanged | Cancellation is silent. Rejections explain the reason. |
| Reload, restart, loss or recovery of access | Same ID and path | Fresh status |
| Confirm removal | Delete only the requested ID | Affected row count distinguishes removal from a missing record |
| Failed removal | No local success assumed | Offer retry or refresh to reconcile uncertain outcomes |

## Folder status

Each observation belongs to one path for the duration of a request. Pair it with the saved row for the [API response](contracts/rootfolder.md). Never persist it or reuse completed results on refresh.

| Directory read by deadline | Space check | `accessible` | `freeSpace` |
| --- | --- | --- | --- |
| Successful, empty or populated | Known nonnegative byte count | true | 64-bit count, including zero |
| Successful | Unknown, failed or timed out | true | Omitted |
| Missing, denied, invalid, failed or timed out | Skipped | false | Omitted |

The read and space checks share a deadline. Track unfinished checks by path and stage until actual completion. A timeout releases the waiter only. Publish a fixed response so late results cannot change a row or recreate a deleted record. A subsequent request starts fresh checks after earlier work ends. Removal uses the saved ID alone.
