# Data model and upgrade behavior

Jobs is a view with an empty state. There is no job table, command, queue, or job lifecycle in this feature. System maintenance tasks keep their existing lifecycle.

## Retained data

| Record | Fields and relationships | Rules and transitions |
|---|---|---|
| App connection | Stable integer ID, unique name, implementation, config contract, settings and a set of tag IDs | Create, read, edit, test and remove locally. Keep all seven provider and settings class names stable. No dependency on indexers or a sync profile. |
| Connection settings | Base URL including any path prefix, API key, optional basic auth username and password | Use existing provider validators. Require a valid server URL and key. Preserve masked secrets on edit and test. Ignore obsolete callback and sync fields on read. |
| Application status | Existing per-provider status keyed by connection ID | Record test success or failure for saved rows. A failure leaves the connection editable and cannot block startup or explicit retesting. Remove orphan status through existing housekeeping. |
| Tag | ID and unique label, referenced by applications and notifications | Compute usage from those two sources in details, deletion checks and housekeeping. Reject deletion while referenced. A tag used solely by retired records becomes unused and follows normal unused-tag cleanup. |
| Notification | Existing provider settings, tags, health issue, warning inclusion, health recovery and application update flags | Preserve each retained flag and destination. Ignore grab and manual-grab flags. A grab-only definition becomes inactive. Mixed subscriptions keep precisely their retained triggers. |
| Scheduled task and command | Existing task type, schedule, command ID, serialized body and status | Reconcile schedules at startup. Unknown queued commands finish as skipped. Never execute retired commands. Keep unrelated pending work and task history under existing rules. |

## Migration and compatibility

1. Keep migrations 000–044 and their persisted formats. Use the next main database migration (045 in this checkout) to set the default of `Applications.SyncLevel` to the former disabled value `0`. Preserve all existing values without consulting them. The application model, user interface and external resources no longer expose the property.
2. Exercise fresh creation and the 044 upgrade on SQLite and PostgreSQL. The SQLite processor rebuilds the table when changing defaults. Compare row counts, IDs, unique name enforcement, tags, settings and credential usability. Insert a new connection and verify a distinct ID after restart. Use synthetic credentials and compare in memory.
3. Keep the provider settings deserializer and contract names. A legacy row at any sync level remains a connection. Give apps a computed, non-stored eligibility value independent of sync for existing provider validation. Explicit Test All includes invalid rows and reports their errors. No implicit sync or startup probe follows from eligibility.
4. Retire runtime mappings, seeding, converters and housekeeping for indexers, definitions, proxies, sync profiles, indexer mappings, download clients and activity history. Leave legacy rows and unused columns inert. No sweep of credentials, tags or remote records. Migration 029 already supplies defaults for obsolete notification fields.
5. On the client, discard obsolete persisted page slices through the existing state migration path. Preserve unrelated preferences. Connection test results are transient, keyed by connection ID and cleared on change or removal. Never persist credentials or test responses in browser preferences.

## Upgrade fixture

Start at 044 with each supported provider, all three former sync levels represented, a stale schedule and queued sync, an app-only tag, a notification-only tag, a retired-only tag and a shared tag. Include grab-only, mixed and health-only subscriptions plus sample UI settings, system events and update history. Verify the rules above after migration, maintenance and a second start. A new installation must reach the same active model with zero configured apps.
