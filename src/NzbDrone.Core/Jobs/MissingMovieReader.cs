using System.Collections.Generic;
using System.Text.Json;
using static NzbDrone.Core.Jobs.ArrSearchClient;

namespace NzbDrone.Core.Jobs
{
    internal static class MissingMovieReader
    {
        public static void Collect(SearchLibrary library, IEnumerable<JsonElement> rows)
        {
            foreach (var row in rows)
            {
                if (Number(row, "id") is not int id || id <= 0 ||
                    Number(row, "tmdbId") is not int tmdb || tmdb <= 0 ||
                    Flag(row, "monitored") is not bool monitored || Flag(row, "isAvailable") is not bool available ||
                    (row.TryGetProperty("hasFile", out _) && Flag(row, "hasFile") == null) ||
                    (row.TryGetProperty("movieFileId", out _) && Number(row, "movieFileId") is null or < 0))
                {
                    library.Incomplete = true;
                    continue;
                }

                if (monitored && available && Flag(row, "hasFile") != true && !(Number(row, "movieFileId") > 0))
                {
                    var target = new SearchTarget("movie", Title(row, $"TMDB {tmdb}"), TmdbId: tmdb);
                    library.Add(new Candidate(new ContentKey(tmdb, null), new LocalKey(id, null), target));
                }
            }
        }
    }
}
