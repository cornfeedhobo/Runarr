# Jobs and History contract

## Editor and API

Keep existing authenticated routes under `/api/v1`. Add one Sonarr-only `IAppJobHandler`. Extend `GET /jobs/types` with the following descriptor. The language list here is an excerpt. The server publishes all [supported choices](../research.md#which-languages-can-an-operator-select) on this descriptor only.

```json
{
  "id": "removeLocalizedReleases",
  "nameKey": "JobRemoveLocalizedReleases",
  "descriptionKey": "JobRemoveLocalizedReleasesHelp",
  "implementations": ["Sonarr"],
  "titleLanguages": [{"id": 3, "name": "Spanish"}, {"id": 34, "name": "Spanish (Latino)"}]
}
```

Example `POST /jobs` (201) or `PUT /jobs/{id}` (202) body after explicitly selecting Spanish

```json
{
  "name": "Replace blocked Spanish titles",
  "jobType": "removeLocalizedReleases",
  "applicationIds": [12],
  "intervalMinutes": null,
  "cleanupOptions": {
    "titleLanguages": [3],
    "confirmEnabled": false,
    "removalMethod": "removeFromClient",
    "blocklistMethod": "blocklistAndSearch"
  }
}
```

- Preserve existing job name, interval, application compatibility and duplicate target checks. Return 400 on missing, empty, duplicate, non-integer or unsupported language IDs for this job. Preserve existing enum validation for the [cleanup choices](remotes.md#action-and-verification). Reject language selections on wrong-series cleanup. Clear unrelated search or cleanup options on type changes.
- The new editor starts with no language selected, both action choices as shown and confirmation unchecked. Require an explicit selection before Save. Always submit the displayed action choices. For backwards compatibility an API request supplying only `titleLanguages` uses the existing `CleanupOptions` defaults (preview, remove from client, do not blocklist). API clients must supply `blocklistAndSearch` to request replacements. Do not reinterpret saved `doNotBlocklist` or change old job defaults.
- Use a labeled keyboard-accessible multi-select next to the existing cleanup controls. Show that the selection applies to series titles, even with wanted or unknown audio. Warn about deletion, possible replacement downloads and unverified downloader outcomes before confirmation. Keep search job settings hidden. On type changes clear draft confirmation and language selections. Show preview state on Jobs rows.
- `POST /jobs/{id}/run` returns 202 on acceptance. The same saved selection applies to scheduled starts. Existing busy and missing target errors stand. Saving, connection tests, job reads and History navigation never trigger cleanup. No new event delivery or remote permission is needed by the editor.

## History Details

Keep the paged `GET /jobs/history` summary lightweight. Extend existing `cleanup` evidence in `GET /jobs/history/{id}` and Jobs' latest-attempt projections, including multi-app results. Preserve old JSON, failure shapes and the [existing state totals](../data-model.md#history-and-state-transitions). Example detail excerpt for a fully qualified preview

```json
{
  "jobType": "removeLocalizedReleases",
  "state": "succeeded",
  "cleanup": {
    "options": {
      "titleLanguages": [3],
      "confirmEnabled": false,
      "removalMethod": "removeFromClient",
      "blocklistMethod": "blocklistAndSearch"
    },
    "evaluated": 1,
    "matched": 1,
    "eligible": 1,
    "attempted": 0,
    "removed": 0,
    "cleared": 0,
    "kept": 1,
    "failed": 0,
    "unconfirmed": 0,
    "unevaluated": 0,
    "items": [{
      "reference": "example-1",
      "client": "nzbdav",
      "title": "La.Vida.Moderna.de.Rocko.S02E01.I.Have.No.Son.480p",
      "intended": {"title": "Rocko's Modern Life", "tvdbId": 75729},
      "outcome": "kept",
      "reason": "preview",
      "sonarr": "notAttempted",
      "downloader": "notAttempted",
      "localized": {
        "match": "matched",
        "translation": "La Vida Moderna de Rocko",
        "languageId": 3,
        "languageName": "Spanish",
        "profile": "1080p Balanced",
        "episodes": [{"id": 41, "season": 2, "number": 1}],
        "eligible": true,
        "replacement": "notRequested"
      }
    }]
  }
}
```

- Add optional `localized` per item. Use `match` values `matched`, `sharedTitle`, `ambiguousLanguage` and `outsideScope` for a completed title classification. Omit the classification when unavailable. Optional `conflicts` lists other safe show identities. Optional `protectingFormat` records a safe label for the deciding preference. Capture affected episodes without inventing translated episode titles.
- Derive `matched` and `eligible` only for localized cleanup. Show checked versus total, matched, eligible and attempted above the items. A preview can show 29 eligible and 49 kept. Show “No cleanup actions were attempted” when appropriate. Unknown totals or a failed evaluation must not imply a successful zero-match scan.
- Item `reason` distinguishes a nonmatch, collision, ambiguous language, protected preference, unsafe transfer, missing or conflicting grabs, disabled redownload, changed evidence, pending prior send, preview, rejection, lookup failure and verification outcomes. Use a dedicated localized success reason. Show only fixed route labels, bounded failure reasons and status codes, including a separate downloader verification failure when present.
- `replacement` is `notRequested` for preview, skips and non-search modes, `requested` for an accepted search-bearing action, `rejected` for definitive rejection and `unknown` when submission is uncertain. This job does not track future grabs. “Replacement requested” never means found, downloaded or imported. A previously pending item has no new send. Its explanation must identify the unresolved previous action. Report unresolved claims for vanished rows separately as an optional `cleanup.pendingReferences` list of safe references. Mark the app partial until reconciled, without inflating current transfer counts.
- Preserve the recorded job type, options and evidence when the definition changes or disappears. Render historical details from their snapshot. Keep SignalR notifications free of evidence. Regenerate `src/Runarr.Api.V1/openapi.json`, update the docs index and add a dedicated operator page with the Rocko example, risks, permission requirements, skip reasons and recovery instructions.
