using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications.Sonarr;

namespace NzbDrone.Core.Jobs
{
    internal record BlockedRow(int Id, string DownloadClient, string DownloadId, string Title, string OutputPath, long Size,
                               int SeriesId, int EpisodeId, int? SeasonNumber, string Status, string TrackedDownloadState,
                               SonarrEpisode Episode, string Category, bool DownloadClientHasPostImportCategory = false)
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
    internal record CleanupSeries(int Id, int TvdbId, string Title, string Path, SeriesAlias[] AlternateTitles);
    internal record PreviewFile(string DownloadId, string Path, long Size);

    internal sealed class SonarrCleanupClient(IHttpClient client, SonarrSettings app) : ArrReader(client)
    {
        private record Root(string Path);
        private const string Series = "Sonarr GET /api/v3/series";
        private const string Roots = "Sonarr GET /api/v3/rootfolder";
        private const string EpisodeList = "Sonarr GET /api/v3/episode";
        private const string Candidates = "Sonarr GET /api/v3/manualimport";
        private const string Removal = "Sonarr DELETE /api/v3/queue/{id}";

        public static IEnumerable<BlockedRow[]> Transfers(List<BlockedRow> rows) => rows
            .GroupBy(r => (r.DownloadClient, r.DownloadId, Missing: string.IsNullOrWhiteSpace(r.DownloadId) || string.IsNullOrWhiteSpace(r.DownloadClient) ? r.Id : 0))
            .Where(g => g.Any(r => r.Blocked))
            .Select(g => g.OrderBy(r => r.Id).ToArray());

        public Task<List<BlockedRow>> Queue(CancellationToken token) =>
            Pages<BlockedRow>(app, false, true, r => r?.Id > 0 && !string.IsNullOrWhiteSpace(r.Status) ? r.Id : null, token);

        public async Task<(CleanupSeries[] Shows, string[] Paths)> Library(CancellationToken token)
        {
            var series = await Read<CleanupSeries[]>(Request(app, "series"), token, Series);
            if (series.Any(s => s == null || s.Id <= 0 || string.IsNullOrWhiteSpace(s.Path)) ||
                series.DistinctBy(s => s.Id).Count() != series.Length)
            {
                throw new ScanException("incompleteLibrary", Series);
            }

            var roots = await Read<Root[]>(Request(app, "rootfolder"), token, Roots);
            if (roots.Length == 0 || roots.Any(r => string.IsNullOrWhiteSpace(r?.Path)))
            {
                throw new ScanException("incompleteLibrary", Roots);
            }

            return (series, roots.Select(r => r.Path).Concat(series.Select(s => s.Path)).ToArray());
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

        public async Task<PreviewFile[]> Preview(string id, CancellationToken token)
        {
            var request = Request(app, "manualimport").AddQueryParam("downloadId", id).AddQueryParam("filterExistingFiles", "false");
            var files = await Read<PreviewFile[]>(request, token, Candidates);
            if (files.Any(f => f == null || string.IsNullOrWhiteSpace(f.Path) || f.Size <= 0 || (f.DownloadId != null && f.DownloadId != id)))
            {
                throw new ScanException("incompleteCandidates", Candidates);
            }

            return files.OrderBy(f => f.Path, StringComparer.Ordinal).ToArray();
        }

        private static string Canonical(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl))
            {
                return null;
            }

            var windows = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
            if (!windows && (path[0] != '/' || path.Contains('\\')))
            {
                return null;
            }

            var normalized = windows ? path.Replace('\\', '/').ToUpperInvariant() : path;
            var parts = normalized[(windows ? 3 : 1)..].TrimEnd('/').Split('/');
            return parts.Any(p => p is "" or "." or ".." || (windows && (p.EndsWith('.') || p.EndsWith(' ') || p.Contains(':'))))
                ? null : normalized.TrimEnd('/') + "/";
        }

        public static bool Isolated(string title, string output, IEnumerable<string> files, IEnumerable<string> protectedPaths)
        {
            var folder = Canonical(output);
            if (folder == null || string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            var leaf = HashedFilenameScan.Leaf(output.TrimEnd('/', '\\'));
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
                // Sonarr may have deleted data before the response was lost.
                return ("unknown", CleanupFailure.From(ex, Removal));
            }
        }
    }
}
