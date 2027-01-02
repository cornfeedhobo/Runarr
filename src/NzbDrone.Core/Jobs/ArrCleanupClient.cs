using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using static NzbDrone.Core.RootFolders.RemotePathMapping;

namespace NzbDrone.Core.Jobs
{
    internal record BlockedRow(int Id, string DownloadClient, string DownloadId, string Title, string OutputPath, decimal Size,
                               int SeriesId, int EpisodeId, int? SeasonNumber, string Status, string TrackedDownloadState,
                               SonarrEpisode Episode, string Category, bool DownloadClientHasPostImportCategory = false, int? MovieId = null)
    {
        public bool Blocked => TrackedDownloadState == "importBlocked";
        public bool Eligible => Blocked && Status == "completed" && SeriesId > 0 && EpisodeId > 0 && Size > 0 &&
            Episode?.Id == EpisodeId && Episode.SeriesId == SeriesId && Episode.SeasonNumber == SeasonNumber &&
            !string.IsNullOrWhiteSpace(DownloadClient) && !DownloadClient.Any(char.IsControl) &&
            !string.IsNullOrEmpty(DownloadId) && DownloadId.Length <= 128 &&
            DownloadId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }

    internal record SonarrEpisode(int Id, int SeriesId, int? SeasonNumber, int? EpisodeNumber, string Title);
    internal record SeriesAlias(string Title);
    internal record SeriesLanguage(int Id);
    internal record SeriesTranslation(string Title, SeriesLanguage Language);
    internal record CleanupSeries(int Id, int TvdbId, string Title, string Path, SeriesAlias[] AlternateTitles,
                                  string OriginalTitle = null, SeriesLanguage OriginalLanguage = null,
                                  SeriesTranslation[] Translations = null, int QualityProfileId = 0);
    internal record PreviewFile(string DownloadId, string Path, long Size, int? SeriesId = null, int? EpisodeId = null,
                                int? SeasonNumber = null, int? EpisodeNumber = null);

    internal sealed class ArrCleanupClient(IHttpClient client, IApplicationSettings app) : ArrReader(client)
    {
        public record Download(string DownloadId, string Reference, string Title, BlockedRow[] Members)
        {
            public string Output { get; } = Canonical(Members[0].OutputPath);

            public string Parent()
            {
                if (DownloadId == null || Output == null || Members.Any(r => Canonical(r.OutputPath) != Output))
                {
                    return null;
                }

                var path = Members[0].OutputPath.TrimEnd('/', '\\');
                var parent = path[..Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'))];
                return Canonical(parent) == null ? null : parent;
            }
        }

        public static List<Download> Downloads(List<BlockedRow> rows)
        {
            var downloads = new List<Download>();
            foreach (var group in rows.GroupBy(r => (r.DownloadId, Missing: SafeId(r.DownloadId) ? (int?)null : r.Id)))
            {
                var first = group.First();
                var eligible = Eligible(first);
                if (group.Any(r => Eligible(r) != eligible))
                {
                    throw new ScanException("incompleteQueue");
                }

                if (eligible)
                {
                    var id = group.Key.Missing == null ? first.DownloadId : null;
                    var reference = id ?? first.Id.ToString();
                    var title = group.Select(r => QueueRemoveDownloadsWithHashFilenames.Leaf(r.Title)).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && !t.Any(char.IsControl));
                    downloads.Add(new Download(id, reference, title ?? reference, group.OrderBy(r => r.Id).ToArray()));
                }
            }

            return downloads;
        }

        private static bool SafeId(string id) => !string.IsNullOrWhiteSpace(id) && !id.Any(c => c is '/' or '\\' || char.IsControl(c));

        private static bool Eligible(BlockedRow row)
        {
            if (!row.Status.Equals("completed", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(row.TrackedDownloadState))
            {
                throw new ScanException("invalidResponse");
            }

            return row.TrackedDownloadState.ToLowerInvariant() is "importpending" or "importblocked";
        }

        private string Provider => app is SonarrSettings ? "Sonarr" : "Radarr";
        public string QueueEndpoint => Provider + " GET /api/v3/queue";

        private record Root(string Path);
        private record ImportSeries(int Id);
        private record ImportCandidate(string DownloadId, string Path, long Size, ImportSeries Series, SonarrEpisode[] Episodes)
        {
            public PreviewFile Project()
            {
                if (Series?.Id > 0 && Episodes is [{ } episode] && episode.SeriesId == Series.Id)
                {
                    return new(DownloadId, Path, Size, Series.Id, episode.Id, episode.SeasonNumber, episode.EpisodeNumber);
                }

                return new(DownloadId, Path, Size);
            }
        }

        private const string Series = "Sonarr GET /api/v3/series";
        private const string EpisodeList = "Sonarr GET /api/v3/episode";
        private string Candidates => Provider + " GET /api/v3/manualimport";
        private string Removal => Provider + " DELETE /api/v3/queue/{id}";

        public static IEnumerable<BlockedRow[]> Transfers(List<BlockedRow> rows) => rows
            .GroupBy(r => (r.DownloadClient, r.DownloadId, Missing: string.IsNullOrWhiteSpace(r.DownloadId) || string.IsNullOrWhiteSpace(r.DownloadClient) ? r.Id : 0))
            .Where(g => g.Any(r => r.Blocked))
            .Select(g => g.OrderBy(r => r.Id).ToArray());

        private record QueueRow(int Id, string DownloadClient, string DownloadId, string Title, string OutputPath, decimal Size,
                                int? SeriesId, int? EpisodeId, int? SeasonNumber, string Status, string TrackedDownloadState,
                                SonarrEpisode Episode, string Category, bool DownloadClientHasPostImportCategory, int? MovieId);

        public async Task<List<BlockedRow>> Queue(CancellationToken token, bool includeEpisode = true)
        {
            var rows = await Pages<QueueRow>(app, false, includeEpisode, r => r?.Id > 0 && !string.IsNullOrWhiteSpace(r.Status) ? r.Id : null, token);
            return rows.Select(r => new BlockedRow(
                r.Id,
                r.DownloadClient,
                r.DownloadId,
                r.Title,
                r.OutputPath,
                r.Size,
                r.SeriesId ?? 0,
                r.EpisodeId ?? 0,
                r.SeasonNumber,
                r.Status,
                r.TrackedDownloadState,
                r.Episode,
                r.Category,
                r.DownloadClientHasPostImportCategory,
                r.MovieId)).ToList();
        }

        public async Task<(CleanupSeries[] Shows, string[] Paths)> Library(CancellationToken token, bool localized = false, bool audioOnly = false)
        {
            var series = await Read<CleanupSeries[]>(Request(app, "series"), token, Series);
            if (series.Any(s => s == null || s.Id <= 0 || string.IsNullOrWhiteSpace(s.Path)) ||
                series.DistinctBy(s => s.Id).Count() != series.Length)
            {
                throw new ScanException("incompleteLibrary", Series);
            }

            if (localized && (series.Length == 0 || series.Any(s => Canonical(s.Path) == null || s.TvdbId <= 0 || string.IsNullOrWhiteSpace(s.Title) ||
                (!audioOnly && (s.AlternateTitles == null || s.AlternateTitles.Any(a => string.IsNullOrWhiteSpace(a?.Title)) ||
                s.Translations == null || s.Translations.Any(t => string.IsNullOrWhiteSpace(t?.Title)))))))
            {
                throw new ScanException("incompleteLibrary", Series);
            }

            return (series, (await RootPaths(token, localized)).Concat(series.Select(s => s.Path)).ToArray());
        }

        public async Task<string[]> RootPaths(CancellationToken token, bool strict = true)
        {
            var endpoint = Provider + " GET /api/v3/rootfolder";
            var roots = await Read<Root[]>(Request(app, "rootfolder"), token, endpoint);
            if (roots.Length == 0 || roots.Any(r => string.IsNullOrWhiteSpace(r?.Path) || (strict && Canonical(r.Path) == null)))
            {
                throw new ScanException("incompleteLibrary", endpoint);
            }

            return roots.Select(r => r.Path).ToArray();
        }

        public async Task<SonarrEpisode[]> Episodes(int seriesId, CancellationToken token)
        {
            var episodes = await Read<SonarrEpisode[]>(Request(app, "episode").AddQueryParam("seriesId", seriesId), token, EpisodeList);
            if (episodes.Length == 0 || episodes.Any(e => e == null || e.Id <= 0 || e.SeriesId != seriesId ||
                e.SeasonNumber == null || e.EpisodeNumber == null || string.IsNullOrWhiteSpace(e.Title)) ||
                episodes.DistinctBy(e => e.Id).Count() != episodes.Length)
            {
                throw new ScanException("incompleteLibrary", EpisodeList);
            }

            return episodes;
        }

        private record MediaFile(string Path);

        public async Task<ILookup<string, string>> MediaFiles(string parent, CancellationToken token)
        {
            var root = Canonical(parent);
            var request = Request(app, "filesystem/mediafiles").AddQueryParam("path", parent);
            var files = await Read<MediaFile[]>(request, token, Provider + " GET /api/v3/filesystem/mediafiles");

            string Output(MediaFile file)
            {
                var path = Canonical(file?.Path);
                if (path == null || path == root || !path.StartsWith(root, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(QueueRemoveDownloadsWithHashFilenames.Leaf(file.Path)))
                {
                    throw new ScanException("incompleteCandidates");
                }

                // The first child is the queue output, either a single file or a release folder.
                return path[..(path.IndexOf('/', root.Length) + 1)];
            }

            return files.ToLookup(Output, f => f.Path);
        }

        public async Task<PreviewFile[]> Preview(string id, CancellationToken token, bool filterExisting = false)
        {
            var request = Request(app, "manualimport").AddQueryParam("downloadId", id).AddQueryParam("filterExistingFiles", filterExisting ? "true" : "false");
            var files = await Read<ImportCandidate[]>(request, token, Candidates);
            if (files.Any(f => f == null || string.IsNullOrWhiteSpace(f.Path) || f.Size <= 0 || (f.DownloadId != null && f.DownloadId != id)))
            {
                throw new ScanException("incompleteCandidates", Candidates);
            }

            return files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => f.Project()).ToArray();
        }

        internal static bool CoversEpisodes(BlockedRow[] rows, PreviewFile[] files)
        {
            if (files.Length == 0 || files.Length != rows.Length || files.DistinctBy(f => Canonical(f.Path)).Count() != files.Length ||
                rows.DistinctBy(r => r.EpisodeId).Count() != rows.Length)
            {
                return false;
            }

            var remaining = rows.ToDictionary(r => r.EpisodeId);
            foreach (var file in files)
            {
                if (file.EpisodeId is not int id || !remaining.Remove(id, out var row) || file.DownloadId != row.DownloadId ||
                    file.SeriesId != row.SeriesId || file.SeasonNumber != row.SeasonNumber || file.EpisodeNumber != row.Episode.EpisodeNumber ||
                    file.SeasonNumber is not >= 0 || file.EpisodeNumber is not > 0)
                {
                    return false;
                }
            }

            return true;
        }

        public async Task<SonarrLanguagePreference> Preference(CleanupSeries show, int[] languages, CancellationToken token)
        {
            var profiles = await Read<QualityProfile[]>(Request(app, "qualityprofile"), token, SonarrLanguagePreference.Profiles);
            var formats = await Read<ScoredFormat[]>(Request(app, "customformat"), token, SonarrLanguagePreference.Formats);
            return SonarrLanguagePreference.Check(show, languages, profiles, formats);
        }

        private record GrabData(string ReleaseSource);
        private record HistoryRow(int Id, string DownloadId, string EventType, int SeriesId, int EpisodeId, string SourceTitle, GrabData Data);
        private record Redownload(bool? AutoRedownloadFailed, bool? AutoRedownloadFailedFromInteractiveSearch);

        public async Task<(string Reason, string Snapshot)> CheckBlocklist(BlockedRow[] rows, string method, CancellationToken token)
        {
            if (method == "doNotBlocklist")
            {
                return (null, null);
            }

            const string history = "Sonarr GET /api/v3/history";
            const string config = "Sonarr GET /api/v3/config/downloadclient";
            var row = rows[0];
            HttpRequestBuilder Page(int page, int size) => Request(app, "history")
                .AddQueryParam("downloadId", row.DownloadId).AddQueryParam("page", page).AddQueryParam("pageSize", size);
            var events = await Pages<HistoryRow>(Page, e => e?.Id > 0 && e.DownloadId == row.DownloadId && !string.IsNullOrWhiteSpace(e.EventType) ? e.Id : null, "invalidResponse", history, token);
            var grabs = events.Where(e => e.EventType.Equals("grabbed", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Id).ToArray();
            if (grabs.Length != rows.Length || grabs.Any(e => e.SeriesId != row.SeriesId || e.SourceTitle != row.Title) ||
                !grabs.Select(e => e.EpisodeId).ToHashSet().SetEquals(rows.Select(r => r.EpisodeId)))
            {
                return ("missingGrab", null);
            }

            Redownload settings = null;
            if (method == "blocklistAndSearch")
            {
                settings = await Read<Redownload>(Request(app, "config/downloadclient"), token, config);
                if (settings.AutoRedownloadFailed == null || settings.AutoRedownloadFailedFromInteractiveSearch == null)
                {
                    throw new ScanException("invalidResponse", config);
                }

                if (!settings.AutoRedownloadFailed.Value || (!settings.AutoRedownloadFailedFromInteractiveSearch.Value &&
                    grabs.Any(e => e.Data?.ReleaseSource is not ("Rss" or "AutomaticSearch"))))
                {
                    return ("disabledSearch", null);
                }
            }

            return (null, System.Text.Json.JsonSerializer.Serialize(new { grabs, settings }));
        }

        public static bool Isolated(string title, string output, IEnumerable<string> files, IEnumerable<string> protectedPaths)
        {
            var folder = Canonical(output);
            if (folder == null || string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            var leaf = QueueRemoveDownloadsWithHashFilenames.Leaf(output.TrimEnd('/', '\\'));
            var suffix = leaf.Length >= title.Length ? leaf[title.Length..] : "";
            if (!leaf.StartsWith(title, StringComparison.Ordinal) ||
                !Regex.IsMatch(suffix, @"^(?: \([0-9]+\))?(?:\.(?:mkv|avi|m4v|mp4|ts))?(?:\.strm)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return false;
            }

            return files.All(f => Canonical(f)?.StartsWith(folder, StringComparison.Ordinal) == true) &&
                protectedPaths.All(p => Canonical(p) is string other && !other.StartsWith(folder, StringComparison.Ordinal) &&
                    !folder.StartsWith(other, StringComparison.Ordinal));
        }

        public async Task<(string Outcome, CleanupFailure Failure)> Remove(int rowId, CleanupOptions options, CancellationToken token)
        {
            if (!options.ConfirmEnabled || !options.IsValid())
            {
                throw new InvalidOperationException();
            }

            var request = Build(Request(app, $"queue/{rowId}")
                .AddQueryParam("removeFromClient", options.RemovalMethod == "removeFromClient" ? "true" : "false")
                .AddQueryParam("blocklist", options.BlocklistMethod == "doNotBlocklist" ? "false" : "true")
                .AddQueryParam("skipRedownload", options.BlocklistMethod == "blocklistAndSearch" ? "false" : "true")
                .AddQueryParam("changeCategory", options.RemovalMethod == "changeCategory" ? "true" : "false"));
            request.Method = HttpMethod.Delete;
            token.ThrowIfCancellationRequested();
            try
            {
                var reply = await Client.ExecuteAsync(request);
                var status = (int)reply.StatusCode;
                var outcome = status switch
                {
                    _ when reply.HasHttpRedirect => "conflict",
                    >= 200 and < 300 => "accepted",
                    (>= 300 and < 400) or 404 => "conflict",
                    400 or 401 or 403 or 405 or 422 => "rejected",
                    _ => "unknown"
                };
                return (outcome, outcome == "accepted" ? null : new CleanupFailure(Removal, "httpError", status));
            }
            catch (Exception ex)
            {
                // The app may have deleted data before the response was lost.
                return ("unknown", CleanupFailure.From(ex, Removal));
            }
        }
    }
}
