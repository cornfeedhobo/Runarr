# Navigation and service boundaries

## Browser

Paths are relative to the configured URL base. Preserve sign-in and the root redirect. Use the existing missing-page view for retired bookmarks, including query strings and refreshes.

| Menu | Destinations |
|---|---|
| Jobs | `/` opens Jobs with a visible heading and empty state. The logo returns here. |
| Settings | `/settings` lists Apps, Connect (Notifications), Tags, General and UI. Keep `/settings/applications`, `/settings/connect`, `/settings/tags`, `/settings/general` and `/settings/ui`. Preserve the existing unlisted development page without indexer logging. |
| System | Keep `/system/status`, `/system/tasks`, `/system/backup`, `/system/updates`, `/system/events` and `/system/logs/files`. |

Retire `/indexers/stats`, `/search`, `/history`, `/settings/indexers` and `/settings/downloadclients`. Remove indexer search, its shortcut and help entry. Keep the general proxy, Settings save shortcut and unrelated filters. Reconnect and reload must make no retired requests.

## External clients

Use the existing authentication rules. For authorized clients the following changes intentionally break compatibility with indexer workflows.

- Remove the `/api/v1/` families `indexer`, `indexerproxy`, `indexerstats`, `indexerstatus`, `appprofile`, `customfilter`, `search`, `history`, `downloadclient` and `config/downloadclient`, including all descendants and provider operations. Remove indexer feeds and download links under both `/api/v1/indexer/{id}` and legacy numeric aliases `/{id}/api` and `/{id}/download`. Authorized reads return 404 with no feature data. Other retired operations must return a client error and perform no work. Exclude numeric aliases from the HTML fallback.
- Keep `POST /api/v1/command`. Reject unknown names, including `ApplicationIndexerSync`, `IndexerDefinitionUpdate`, `CleanUpHistory` and `ClearHistory`, with HTTP 400 before enqueue. Preserve general commands such as `CheckHealth`.
- Keep [Apps](connections.md), tag, notification, configuration and System interfaces. Remove retired references from tag details, notification events, health and task lists, config fields and realtime messages. Preserve application and notification status tracking. Keep system logs and update history.
- Remove retired paths, schemas and flags from generated OpenAPI and retired routes from runtime discovery. No new Jobs endpoints or compatibility handlers. An authenticated user can still navigate directly to a remaining page under a URL base.
