# Language preferences for Sonarr cleanup

**Status** — Proposed follow-up to [language cleanup](../006-remove-localized-releases/spec.md) and [root folders](../007-manage-root-folders/spec.md). The current job is **Remove releases in non-preferred languages**.

## Operator outcomes

1. **P1 · Stay in control.** I can turn off confirmation on a saved job even after removing the last root. Changing the match method or either language selection returns the job to preview. An enabled schedule must never bypass this change.
2. **P1 · Respect preferred audio.** In either mode that reads audio, any wanted track on any candidate file protects the entire download. This includes non-default tracks and languages explicitly favored by the assigned Sonarr quality profile. Missing, contradictory or unreadable evidence prevents cleanup.
3. **P2 · Match by audio alone.** I can choose **Audio only** and select English without specifying title languages. A completed, import-blocked download with an English series title and only Spanish audio can qualify. Adding a secondary English track keeps it. Both existing modes remain available.
4. **P2 · Understand decisions.** The editor, Jobs and History agree on the method. History shows what protected a transfer or made it eligible, independent of later edits.

## Boundaries

Keep the existing Sonarr job, queue scope, actions and confirmation model. Check files reported by Sonarr under configured Runarr roots. For a local `.strm` pointer, pass its trusted HTTP or HTTPS URL to ffprobe. Exclude library walks, direct filesystem changes, imports, track switching, speech recognition and additional search requests. A kept download remains in the queue. A protected or uncertain member protects the whole transfer.

## Acceptance

The [validation matrix](quickstart.md) must pass on manual and scheduled paths. Existing title-only decisions and old reports must still work. No destructive request may occur during preview, on incomplete evidence, or after a relevant change during a run.
