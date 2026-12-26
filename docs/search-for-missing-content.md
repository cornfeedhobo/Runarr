[All jobs](index.html)

# Search for Missing content

**Sonarr and Radarr · Can start downloads**

Use this job to search a little of your missing library each time it runs.
Runarr chooses from the eligible movies and seasons across the apps you
select. Sonarr and Radarr handle the actual searches and release selection.

> **Run Now starts a real search.** This job has no preview mode. Searches
> can bypass delay profiles. Sonarr searches a whole season, even if just
> one episode is missing, and may replace episodes you already have.

[Setup](#set-up-the-job) · [Search scope](#search-scope) ·
[Concurrent Searches](#concurrent-searches) · [Eligibility](#what-qualifies) ·
[History](#interpret-history) · [API](#api-example)

## Set up the job

1. [Connect your apps](index.html#connect-an-app). Open **Jobs → Add Job**
   and choose **Search for Missing content**.
2. Enter a **Name** and select the **Applications** to include. You can mix
   multiple Sonarr and Radarr instances.
3. Choose a **Search scope**. Select **One combined draw** and leave
   **Concurrent Searches** unchecked to send at most one command per run.
4. Leave **Interval (minutes)** blank until you've reviewed a manual run.
   Save, select **Run Now**, then open **History** on the job row.
5. Review **History Details** for each app and check the receiving app's
   activity. Set a positive interval when you're ready to repeat the search.

## Search scope

A **provider** here means either Sonarr or Radarr. Two Sonarr instances
share one pool of seasons. Runarr counts each distinct movie or season
once, even if several apps are missing it.

| Search scope | What Runarr picks per run |
| --- | --- |
| **One per provider** (default) | Up to one movie and one season. An empty pool contributes nothing. |
| **One combined draw** | One item from all eligible movies and seasons. Every distinct item has the same chance. |
| **One random provider** | One nonempty provider pool with equal odds, then one item at random from that pool. |

Suppose Radarr has 90 eligible movies and Sonarr has 10 eligible seasons.
**One per provider** picks one of each. **One combined draw** has a 90%
chance of picking a movie. **One random provider** gives movies and seasons
a 50% chance each. With only one nonempty pool, all three scopes pick one
item from it.

Each run draws again from the current data. A previously searched item can
win again if it is still missing and has no matching queue entry.

## Concurrent Searches

This checkbox controls which apps receive a pick. It does not increase the
number of distinct titles or seasons picked.

- **Unchecked** (default) — Runarr chooses one eligible app at random for
  each pick.
- **Checked** — Runarr submits the same pick to every eligible app that
  needs it, in parallel. Multiple apps may download the same release.

For example, if two Sonarr instances need season 2 of the same show, the
season gets one chance in the draw. If it wins, both instances receive the
search only when **Concurrent Searches** is checked and neither has the
season queued. If one already has an episode from that season queued, only
the other instance can receive the search.

## What qualifies

| App | Library check | Queue check on that app |
| --- | --- | --- |
| Radarr | A monitored, available movie in Wanted → Missing, with a TMDB ID and no movie file. | A queue entry for the movie excludes it. |
| Sonarr | A monitored series and monitored season with fewer episode files than expected episodes. Season 0 can qualify. | A queue entry for any episode in the season excludes that season. If the series is known but the season is unclear, Runarr skips that series on that app. |

Runarr groups movies by TMDB ID and seasons by TVDB series ID plus season
number. It uses each receiving app's local IDs to submit the command.
Unreadable apps do not contribute candidates. Other apps can still receive
searches.

## Interpret History

Open **History Details** for each selected app. A row may show a title
and season even when that app did not receive a command.

| Result or message | What happened |
| --- | --- |
| Search submitted | The app returned a command ID. Check that app for search results, grabs and imports. |
| No qualifying missing content | No item passed the library checks. Check monitoring, movie availability or season statistics. |
| All qualifying content is queued | Every candidate on this app already had a queue entry. |
| This item is already queued | The selected item was blocked on this app. Another instance may have received the search. |
| This app was not selected | Another item or another eligible instance won the draw. |
| Some records could not be identified or checked | Coverage was incomplete. A search may still have been submitted using the usable records. The app result is Partial. |
| Search failed | Check the accompanying reason. The library or queue read may have failed, the app may have changed, or the app may have rejected the command. |
| Submission unconfirmed or Interrupted | The app might have received the command. Check its activity before starting another run. |

Runarr does not resubmit an uncertain command during that run. A deliberate
skip can count as **Succeeded**.

## API example

Create a manual job that sends at most one command across two apps with
`POST /api/v1/jobs`.

```json
{
  "name": "Search for one missing item",
  "jobType": "searchMissing",
  "applicationIds": [12, 19],
  "intervalMinutes": null,
  "searchScope": "combined",
  "concurrentSearches": false
}
```

The `searchScope` values are `onePerProvider` (default), `combined` and
`randomProvider`. In the [History detail response](index.html#api),
check `search.outcome`, `search.target` when available, and any top-level
`reason` explaining incomplete coverage or a failure.
