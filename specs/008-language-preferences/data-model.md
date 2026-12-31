# Settings, evidence and state transitions

## Stored settings

Keep job type `removeLocalizedReleases` and embedded [CleanupOptions](../../src/NzbDrone.Core/Jobs/Job.cs#L20). Introduce optional `matchMethod`. Resolve a single effective method for validation, execution, equality and history.

| Method | Title languages to remove | Audio languages to keep | Runarr roots |
| --- | --- | --- | --- |
| `titleOnly` | Required | Absent | Independent |
| `titleAndAudio` | Required | Required | Required |
| `audioOnly` | Absent | Required | Required |

Only infer the first two shapes for legacy records without a method. Treat null inactive fields as absent. A required list contains unique, known positive Sonarr language IDs. Sort lists before comparing or saving. Reject empty lists, unsupported methods and conflicting fields. Preserve exact regional IDs in settings. Group related variants only for audio and profile protection. Wrong-series cleanup rejects these language-specific options.

## Confirmation

| Event | Stored outcome |
| --- | --- |
| Create a new job in the editor | Preview, with current defaults. Audio only requires explicit selection. |
| Change effective method or either language set | Save in preview. A separate save with unchanged selections can enable cleanup. Reordering IDs alone has no effect. |
| Remove last configured root | Proposed automatic change to preview for confirmed audio jobs. Keep their methods, languages, targets, actions and schedules. |
| Existing audio job lacks roots | Permit turning confirmation off with the saved settings intact. Block enabling, running and creating audio jobs. Advance due time without claiming a run. |
| Restore a root | A job saved in preview remains in preview. Require explicit confirmation before sending requests. |
| Lose access to an individual path | Keep affected transfers. Never fall back to a different method. |

## Evidence per transfer

Keep the existing [history snapshot](../../src/NzbDrone.Core/Jobs/LatestAttempt.cs#L60). Record the effective method, wanted and observed languages, affected episodes, protecting language and format where applicable, and the reason for keeping or acting. Distinguish unavailable files, unknown audio, incomplete ownership, wanted audio, profile protection, changed evidence and failed lookups. Preserve old reports through their saved options.

For rechecks retain ordered file-to-episode associations and per-file track IDs in memory. Compare by value, including file boundaries, path, size and download ID. Flattening all tracks can hide a changed association. Keep paths, raw metadata, probe output, credentials and remote bodies out of reports. Audio-only runs omit title counts and translation fields. Eligible and attempted counts remain meaningful for all methods.
