using System.Collections.Generic;
using System.Text.Json;
using static NzbDrone.Core.Jobs.ArrSearchClient;

namespace NzbDrone.Core.Jobs
{
    internal static class MissingSeasonReader
    {
        public static void Collect(SearchLibrary library, IEnumerable<JsonElement> series)
        {
            foreach (var show in series)
            {
                if (Flag(show, "monitored") == false)
                {
                    continue;
                }

                if (Flag(show, "monitored") != true || Number(show, "id") is not int id || id <= 0 ||
                    Number(show, "tvdbId") is not int tvdb || tvdb <= 0 ||
                    !show.TryGetProperty("seasons", out var seasons) || seasons.ValueKind != JsonValueKind.Array)
                {
                    library.Incomplete = true;
                    continue;
                }

                var title = Title(show, $"TVDB {tvdb}");
                foreach (var season in seasons.EnumerateArray())
                {
                    if (Flag(season, "monitored") == false)
                    {
                        continue;
                    }

                    if (Flag(season, "monitored") != true || Number(season, "seasonNumber") is not int number || number < 0 ||
                        !season.TryGetProperty("statistics", out var stats) ||
                        Number(stats, "episodeFileCount") is not int files || files < 0 ||
                        Number(stats, "episodeCount") is not int episodes || episodes < 0)
                    {
                        library.Incomplete = true;
                        continue;
                    }

                    if (files < episodes)
                    {
                        var target = new SearchTarget("season", title, TvdbId: tvdb, SeasonNumber: number);
                        library.Add(new Candidate(new ContentKey(tvdb, number), new LocalKey(id, number), target));
                    }
                }
            }
        }

        public static void Block(SearchLibrary library, JsonElement row)
        {
            row.TryGetProperty("episode", out var episode);
            var series = Number(row, "seriesId");
            var season = Number(row, "seasonNumber");
            var episodeSeries = Number(episode, "seriesId");
            var episodeSeason = Number(episode, "seasonNumber");

            // Complete partial identities, preserving both original pairs when the sources disagree.
            var primary = new LocalKey(series ?? episodeSeries ?? 0, season ?? episodeSeason);
            var embedded = new LocalKey(episodeSeries ?? series ?? 0, episodeSeason ?? season);
            BlockKey(library, primary);
            if (primary != embedded)
            {
                library.Incomplete = true;
                BlockKey(library, embedded);
            }
        }

        private static void BlockKey(SearchLibrary library, LocalKey key)
        {
            if (key.Id <= 0)
            {
                library.Incomplete = true;
            }
            else if (key.SeasonNumber is null or < 0)
            {
                library.Incomplete = true;
                library.UnresolvedSeries.Add(key.Id);
            }
            else
            {
                library.Queue.Add(key);
            }
        }
    }
}
