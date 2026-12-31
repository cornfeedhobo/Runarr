# Sonarr and NZBdav contract

## Read boundary

Use the saved Sonarr base and `/api/v3`. Reuse [ArrReader](../../../src/NzbDrone.Core/Jobs/ArrQueueReader.cs) with its key header, optional basic credentials, 30-second timeout, cancellation checks, disabled redirects and sanitized errors. Read through the last page. Reject duplicate IDs, unexpected page numbers, unstable totals and incomplete pages. Preserve fixed endpoint labels and HTTP status codes. No external metadata lookup, file read, import or direct downloader write.

| Sonarr GET | Evidence and scope |
| --- | --- |
| `queue` | Every page, unknown series included, episode details included, all states. Use the existing queue reader. Group only after the complete read. |
| `series` and `rootfolder` | All library entries and protected paths. Require positive unique local IDs, names, valid paths, `alternateTitles` and `translations` arrays. Empty arrays are valid. Missing collection data can hide collisions and prevents cleanup on that instance. |
| `qualityprofile` and `customformat` | Read the two lists when a title qualifies. Join the target's `qualityProfileId` to a profile, then `formatItems[].format` to a format ID. Use that profile's `score`. Never read credentials from download client configuration. |
| `episode?seriesId={id}` | Verify the queued episode IDs belong to the intended series and agree on season and episode numbers. Do not compare translated segment titles to English titles. |
| `manualimport?downloadId={id}&filterExistingFiles=false` | All candidates, including any existing matches. Require safe IDs, positive sizes, nonempty file set and isolated paths. |
| `history?downloadId={id}&page=1&pageSize=100` | Only for blocklisting. Page by transfer, verify every record's download ID and retain `grabbed` events. Require a nonempty set of distinct `(seriesId, episodeId)` pairs equal to the queue's. Conflicting grabs, missing history or unrelated episodes protect the transfer. |
| `config/downloadclient` | Only for Blocklist and Search. Check `autoRedownloadFailed`. For an interactive grab also require `autoRedownloadFailedFromInteractiveSearch`. Read only these booleans. |

Use encoded query values. Reuse page integrity checks for history through a request-builder overload, keeping all existing queue and wanted calls unchanged. Read only the grab metadata needed for identity, source title and `data.releaseSource` (case-insensitive key). If interactive redownload is disabled, require a clearly noninteractive source. Missing or contradictory settings prevent the action. A disabled search is a visible skip, never an automatic downgrade to blocklist only. Restrict these additional preflight reads to localized cleanup. The existing wrong-series job retains its current remote contract. A failed lookup is a failure, distinct from a valid empty result.

For restrictive deployments, check effective access before enabling. The new Sonarr reads beyond existing cleanup are `qualityprofile`, `customformat`, filtered `history` and `config/downloadclient`. The latter is the redownload settings resource, distinct from `downloadclient` containing client definitions. Keep these permissions scoped to Sonarr. A successful connection test does not establish these rights. No deployment change is part of this plan.

## Title decision

1. Parse one unambiguous series prefix before a bounded season/episode marker such as `S01E01`. Allow a season-only marker for an identified pack with fully enumerated members. Require a boundary on each side, reject unsafe or ambiguous names, and strip recognized media and stream-pointer suffixes from candidate leaves. A language tag, pack label, episode title or bare number cannot supply a series identity.
2. Normalize Unicode compatibility forms, compare case-insensitively with invariant rules, collapse punctuation and separators to word boundaries and trim. Preserve letters, combining marks, accents and digits. Do not transliterate, use substrings or discard a year to create a match.
3. Index `title`, `originalTitle`, `alternateTitles[].title` and `translations[].title` for every series. Use a second comparison key without a trailing standalone 19xx or 20xx year **only to veto** collisions and usual names. Count owners by local series ID. Duplicate rows for the same owner and language do not create another match.
4. Require the full key in the intended series' translations with one known `language.id` across all matching translations, selected or otherwise. Only the exact selected ID can qualify. Protect an original or usual name, the original language family, competing owners and unresolved languages. Show both names for a conflict. An alias can veto but cannot authorize removal. Check for a translation of the intended series first, so a usual release of the 2023 remake stays outside scope even when another series owns a matching translation.
5. Each queue member must agree on client, transfer, intended series, release, category, size and output. Each candidate must support that same translated prefix and be consistent with the release season and associated episodes. All members must be accounted for. An extra unrecognized file or conflicting number protects the transfer. Two stories in one filename do not establish a second episode. Use only Sonarr's verified episode associations.

Apply the [existing path and identity safeguards](../../005-remove-wrong-series-downloads/contracts/remotes.md#sonarr-reads). Compare complete membership, candidate path and size sets, normalized title evidence, relevant owners, profile rules and applicable grab and redownload evidence again at dispatch. Check a final complete queue for new collisions. Reject unsupported category changes. The file set and the evidence must be unchanged even if a different file would also qualify.

## Profile decision

Evaluate all nonzero scored structured `LanguageSpecification` conditions on the assigned profile. Read `specifications[].implementation`, `negate`, `required` and `fields[]` by name (`value` and `exceptLanguage`). Parse the numeric language ID and explicit boolean flags strictly. Resolve Original (−2) against the series' original language. Protect regional relatives in either direction for IDs 3/34 and 18/33. Do not widen the operator's selection. Ignore unrelated conditions and zero scores. Never infer protection from a format's display name.

For a condition naming the selected family, the following signs indicate protection. The opposite sign alone does not establish a preference.

| exceptLanguage | negate | Condition | Protective score |
| --- | --- | --- | --- |
| false | false | Contains the language | Positive |
| false | true | Lacks the language | Negative |
| true | false | Includes another language | Negative |
| true | true | Includes no other language | Positive |

Any protective condition vetoes cleanup, including in a mixed format. This is deliberately conservative. A required flag operates inside a format. It cannot establish a profile preference on its own. Keep on contradictory or indeterminate relevant conditions. Treat a missing profile, broken reference, malformed rule or unsupported language encoding as a failed check. A readable profile with no protecting rule permits the remaining checks. No audio or scoring simulation.

## Action and verification

For each eligible transfer use **one** `DELETE /api/v3/queue/{positiveRowId}` with these four explicit query flags. Use the lowest revalidated row ID from the group. The opaque download ID is never the route parameter.

| Configured choice | removeFromClient | changeCategory | blocklist | skipRedownload |
| --- | --- | --- | --- | --- |
| `removeFromClient` | true | false | from blocklist choice | from blocklist choice |
| `changeCategory` | false | true | from blocklist choice | from blocklist choice |
| `ignore` | false | false | from blocklist choice | from blocklist choice |
| `blocklistAndSearch` | from method | from method | true | false |
| `blocklistOnly` | from method | from method | true | true |
| `doNotBlocklist` | from method | from method | false | true |

Use [SonarrCleanupClient.Remove](../../../src/NzbDrone.Core/Jobs/SonarrCleanupClient.cs). An accepted request asks Sonarr to handle affected grabs. Sonarr may combine a full season. Runarr sends no bulk operation, command or extra search. Ignore plus blocklist relies on Sonarr's failure handling. Always verify actual queue clearance.

Reuse [NZBdav verification](../../../src/NzbDrone.Core/Jobs/NzbDavVerifier.cs) only on an exact client binding. Use only its own key and GET queue and filtered history. Before dispatch require exactly one completed history item matching identity, name, category where present and size, with no active entry. A configured mismatch or read failure vetoes the action. After removal require absence from both lists. Unbound removals are allowed with explicit unknown downloader status. No direct file deletion or physical deletion claim.

Verify by download identity across the full Sonarr queue. Preserve the existing two bounded observation attempts after acceptance. Never retry the write after a redirect, stale identity, rejection, timeout or server failure. Preserve the separate failure details for action and verification. Follow the [claim lifecycle](../data-model.md#dispatch-claims) even if the caller is interrupted.
