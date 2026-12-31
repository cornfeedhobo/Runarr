using System;
using System.Collections.Specialized;
using System.Linq;

namespace NzbDrone.Core.Test.JobTests
{
    public partial class LocalizedRunnerFixture : CleanupFixture
    {
        private sealed class LocalizedScenario : Scenario
        {
            public object[] Rules = [LocalizedPreferenceFixture.Rule(1, true), LocalizedPreferenceFixture.Rule(-2, true)];
            public int Score = -999999;
            public bool Redownload = true;
            public bool Interactive { get; set; }
            public string Source = "Rss";
            public object[] Candidates;

            public object Candidate(string path, int index = 0)
            {
                var row = Rows[index];
                return new { path, size = 100, row.DownloadId, series = new { id = row.SeriesId }, episodes = new[] { row.Episode } };
            }

            public LocalizedScenario(bool full = false)
            {
                Options = new(BlocklistMethod: "blocklistAndSearch", KeepTitleLanguages: [1]);
                if (!full)
                {
                    Rows.Clear();
                    History.Clear();
                    Episodes.Clear();
                }

                Add(75729, 2, 1, "I Have No Son", "La.Vida.Moderna.de.Rocko.S02E01.I.Have.No.Son.480p");
                if (full)
                {
                    for (var i = 1; i <= 28; i++)
                    {
                        Add(75729, 1, i, "Rocko", $"La.Vida.Moderna.de.Rocko.S01E{i:00}.Historia.-.Otra.480p");
                    }

                    for (var i = 1; i <= 13; i++)
                    {
                        Add(433558, 1, i, "Island", $"Total.Drama.Island.S01E{i:00}.Island.1080p");
                    }

                    for (var i = 13; i <= 16; i++)
                    {
                        Add(76885, 1, i, "Bebop", $"Kauboi.bibappu.S01E{i}.Bebop.1080p");
                    }

                    Names[77398] = "The X-Files";
                    Add(77398, 10, 3, "Mulder", "The.X-Files.2016.S10E03.Mulder.1080p");
                    while (Names.Count < 129)
                    {
                        Names[500000 + Names.Count] = "Filler " + Names.Count;
                    }
                }
            }

            protected override object Extra(Uri uri, NameValueCollection query)
            {
                if (uri.AbsolutePath == "/dl/api" && uri.GetLeftPart(UriPartial.Path) == Settings.NzbDavBaseUrl + "/api")
                {
                    return null;
                }

                if (uri.Host != "sonarr")
                {
                    throw new InvalidOperationException("Unexpected service");
                }

                switch (uri.AbsolutePath)
                {
                    case "/base/api/v3/manualimport" when Candidates != null:
                        return Candidates;
                    case "/base/api/v3/series":
                        return Names.Select(n => new
                        {
                            id = n.Key, tvdbId = n.Key, title = n.Value, originalTitle = n.Value, originalLanguage = new { id = 1 },
                            alternateTitles = Array.Empty<object>(), qualityProfileId = 7, path = "/tv/" + n.Key,
                            translations = Fault == "missingCatalog" ? null : n.Key is 75729 or 83294
                                ? new[] { new { language = new { id = 3 }, title = n.Key == 75729 ? "La Vida Moderna de Rocko" : "Total Drama Island" } }
                                : Array.Empty<object>()
                        });
                    case "/base/api/v3/qualityprofile":
                        return new[] { new { id = 7, name = "Balanced", formatItems = new[] { new { format = 75, score = Score } } } };
                    case "/base/api/v3/customformat":
                        return new[] { new { id = 75, name = "Preference", specifications = Rules } };
                    case "/base/api/v3/config/downloadclient":
                        return new { autoRedownloadFailed = Redownload, autoRedownloadFailedFromInteractiveSearch = Interactive };
                    case "/base/api/v3/history":
                        var grabs = Rows.Where(r => r.DownloadId == query["downloadId"] && Fault != "noGrab").Select(r =>
                            new { r.Id, r.SeriesId, episodeId = Fault == "extra" ? 12345 : r.EpisodeId, r.DownloadId, eventType = "grabbed", sourceTitle = r.Title, data = new { releaseSource = Source } }).ToArray();
                        var page = int.Parse(query["page"]);
                        return new { page, pageSize = 1, totalRecords = grabs.Length, records = grabs.Skip(page - 1).Take(1) };
                    default:
                        return null;
                }
            }
        }
    }
}
