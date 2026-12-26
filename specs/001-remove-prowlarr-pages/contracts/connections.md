# App connections

Keep the existing authenticated `/api/v1/applications` resource under the configured URL base. Preserve the existing provider resource format, validation and access controls. The name, implementation, config contract, tags and provider fields identify a connection. See the [data model](../data-model.md).

| Operation relative to applications | Expected behavior |
|---|---|
| GET collection or GET `/{id}` | Return saved connections, including those previously excluded from sync. Mask API keys and passwords. |
| GET `/schema` | Offer the same seven implementations. Keep connection fields. Omit sync levels, categories, Runarr callback address, remote indexer options and profiles. |
| POST collection and PUT `/{id}` | Create or edit a local connection. Retain existing validation and save behavior. Resolve masked values against the matching saved definition. Any remote validation uses the same read-only checks as Test. |
| PUT `/bulk` | Keep tag add, remove and replace for selected IDs. Remove bulk sync edits. |
| DELETE `/{id}` or DELETE `/bulk` | Delete local connections only. Never remove remote indexers or other remote configuration. |
| POST `/test` | Validate the submitted definition without saving. Return existing success response or field validation failures. Support existing masked credentials. |
| POST `/testall` | Return one result per saved ID, including locally invalid, unreachable and formerly disabled connections. Return HTTP 200 for all valid or empty, HTTP 400 with the complete result array for any failures. |

A batch result contains `id`, `isValid` and `validationFailures`. Show per-app outcomes for both response codes. Distinguish a transport failure from a completed batch. Preserve notification test behavior. Remove sync-only resource fields and actions. Obsolete input can never initiate synchronization.

## Outbound requests

Reuse the existing provider request builders and their base path, authentication and TLS behavior. Only read app status for connection validation.

| Provider | Authenticated request relative to app base | Evidence of access |
|---|---|---|
| Sonarr, Radarr, Whisparr | GET `/api/v3/system/status` | Parsed version and existing applicable version checks |
| Lidarr, Readarr | GET `/api/v1/system/status` | Parsed version and existing applicable version checks |
| Mylar, LazyLibrarian | GET `/api?cmd=getVersion` | Provider reports success |

Use the existing API key header for the first two groups and existing API key query parameter for the last group. Preserve optional basic authentication. Never log credentials, raw query strings, attempted secret values or remote responses containing secrets. Do not forward credentials on redirects to other origins. Treat failed authentication, malformed responses, unsupported versions and timeouts as failures for that connection. No indexer schema lookup, provider list, sample indexer, callback or remote write is permitted.
