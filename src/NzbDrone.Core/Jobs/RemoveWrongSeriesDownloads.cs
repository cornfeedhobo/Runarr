using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using static NzbDrone.Core.Jobs.WrongSeriesMatcher;

namespace NzbDrone.Core.Jobs
{
    public sealed class RemoveWrongSeriesDownloads(IHttpClient client) : IAppJobHandler
    {
        public const string TypeId = "removeWrongSeriesDownloads";
        public JobType Type { get; } = new(TypeId, "JobRemoveWrongSeriesDownloads", "JobRemoveWrongSeriesDownloadsHelp", ["Sonarr"]);

        // Distinct job definitions can select the same application.
        private static readonly SemaphoreSlim Dispatch = new(1);

        public Task Execute(IApplicationSettings app, AppEvidence result, AppJobContext context, CancellationToken token) =>
            new Run(client, (SonarrSettings)app, context, token).Execute(result);

        private sealed class Run(IHttpClient http, SonarrSettings app, AppJobContext context, CancellationToken token)
        {
            private readonly CleanupOptions _options = context.CleanupOptions ?? new CleanupOptions();
            private readonly SonarrCleanupClient _sonarr = new(http, app);
            private readonly TvmazeLookup _catalog = new(http);
            private readonly NzbDavVerifier _verifier = new(http, app);
            private Task<(CleanupSeries[] Shows, string[] Paths)> _library;
            private bool _queueFailed;
            private bool _sent;

            private async Task<List<BlockedRow>> Queue()
            {
                try
                {
                    return await _sonarr.Queue(token);
                }
                catch
                {
                    _queueFailed = true;
                    throw;
                }
            }

            public async Task Execute(AppEvidence result)
            {
                if (!_options.IsValid())
                {
                    throw new ScanException("invalidCleanupOptions");
                }

                var rows = await Queue();
                var report = new CleanupEvidence([], _options);
                foreach (var members in SonarrCleanupClient.Transfers(rows))
                {
                    token.ThrowIfCancellationRequested();
                    var row = members[0];
                    var reference = row.Id.ToString();
                    var item = new CleanupItem(Safe(row.DownloadId, reference), Safe(row.Title, reference), Safe(row.DownloadClient, reference), "kept", "mixedTransfer");
                    if (_queueFailed)
                    {
                        report.Items.Add(item with { Outcome = "failed", Reason = "incompleteQueue" });
                        continue;
                    }

                    try
                    {
                        report.Items.Add(await Process(item, members, rows));
                    }
                    catch (Exception) when (!token.IsCancellationRequested)
                    {
                        report.Items.Add(item with { Outcome = "failed", Reason = _queueFailed ? "incompleteQueue" : "lookupFailed" });
                    }

                    if (_queueFailed)
                    {
                        result.Reason = "incompleteQueue";
                        if (!_sent)
                        {
                            return;
                        }
                    }
                }

                result.Cleanup = report;
            }

            private string Safe(string value, string fallback = null)
            {
                if (string.IsNullOrWhiteSpace(value) || value is "." or ".." || value.Length > 512 || value.Any(char.IsControl) ||
                    value.IndexOfAny(['/', '\\', '@', '=']) >= 0 || value == app.AuthUsername)
                {
                    return fallback;
                }

                foreach (var secret in new[] { app.ApiKey, app.AuthPassword, app.NzbDavApiKey })
                {
                    if (!string.IsNullOrEmpty(secret) && value.Contains(secret, StringComparison.Ordinal))
                    {
                        return fallback;
                    }
                }

                return value;
            }

            private static bool Unchanged(BlockedRow[] members, List<BlockedRow> fresh) =>
                fresh.Where(r => string.Equals(r.DownloadId, members[0].DownloadId, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(r => r.Id).SequenceEqual(members);

            private static bool Isolated(BlockedRow row, List<BlockedRow> rows, PreviewFile[] files, string[] paths)
            {
                var others = rows.Where(r => r.DownloadId != row.DownloadId && !string.IsNullOrEmpty(r.OutputPath)).Select(r => r.OutputPath);
                return SonarrCleanupClient.Isolated(row.Title, row.OutputPath, files.Select(f => f.Path), paths.Concat(others));
            }

            private async Task<CleanupItem> Evaluate(CleanupItem item, BlockedRow[] members, PreviewFile[] files, CleanupSeries[] shows)
            {
                var row = members[0];
                var intended = shows.SingleOrDefault(s => s.Id == row.SeriesId);
                if (intended == null || intended.TvdbId <= 0 || Safe(intended.Title) == null)
                {
                    return item;
                }

                item = item with { Intended = new CleanupShow(intended.Title, intended.TvdbId) };
                var parts = Members(members, files);
                if (parts == null || parts.Any(p => Safe(p.Show) == null || Safe(p.Title) == null))
                {
                    return item;
                }

                var episodes = await _sonarr.Episodes(row.SeriesId, token);
                if (members.Any(r => UnknownTitle(r.Episode.Title) || !episodes.Any(e =>
                    e.Id == r.EpisodeId && e.SeasonNumber == r.SeasonNumber && e.EpisodeNumber == r.Episode.EpisodeNumber &&
                    Key(e.Title) == Key(r.Episode.Title))))
                {
                    return item;
                }

                var proof = parts.Select(p => new CleanupEpisode(
                    p.Season,
                    p.Number,
                    p.Title,
                    Safe(members.Single(r => r.SeasonNumber == p.Season && r.Episode.EpisodeNumber == p.Number).Episode.Title))).ToArray();
                item = item with { Episodes = proof };
                if (parts.Any(p => FitsIntended(p.Title, episodes)))
                {
                    return item with { Reason = "intendedMatch" };
                }

                var name = parts[0].Show;
                var candidates = await _catalog.Candidates(name, token);
                var other = Alternative(candidates, intended.TvdbId, parts);
                if (other == null || Safe(other.Title) == null)
                {
                    return item with { Reason = "ambiguous" };
                }

                foreach (var local in shows.Where(s => s.Id != row.SeriesId && (Named(s, name) || s.TvdbId == other.TvdbId)))
                {
                    var localEpisodes = await _sonarr.Episodes(local.Id, token);
                    var agrees = parts.All(p => localEpisodes.Any(e => e.SeasonNumber == p.Season && e.EpisodeNumber == p.Number && Key(e.Title) == Key(p.Title)));
                    if (local.TvdbId <= 0 || (local.TvdbId == other.TvdbId ? !agrees : parts.Any(p => FitsIntended(p.Title, localEpisodes))))
                    {
                        return item with { Reason = "ambiguous" };
                    }
                }

                return item with { Alternative = other, Reason = "changed" };
            }

            private async Task<CleanupItem> Process(CleanupItem item, BlockedRow[] members, List<BlockedRow> rows)
            {
                var row = members[0];
                if (members.Any(r => !r.Eligible || r.SeriesId != row.SeriesId || r.Title != row.Title || r.Size != row.Size ||
                    r.OutputPath != row.OutputPath || r.Category != row.Category) ||
                    !Unchanged(members, rows) || Safe(row.Title) == null || Safe(row.DownloadClient) == null)
                {
                    return item;
                }

                var (shows, paths) = await (_library ??= _sonarr.Library(token));
                var intended = shows.SingleOrDefault(s => s.Id == row.SeriesId);
                if (intended?.TvdbId > 0 && Safe(intended.Title) != null)
                {
                    item = item with { Intended = new CleanupShow(intended.Title, intended.TvdbId) };
                }

                var files = await _sonarr.Preview(row.DownloadId, token);
                if (!Isolated(row, rows, files, paths))
                {
                    return item with { Reason = "unsafeOutput" };
                }

                var initial = item with { Reason = "incompleteEvidence" };
                try
                {
                    item = await Evaluate(initial, members, files, shows);
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    return item with { Outcome = "failed", Reason = "lookupFailed" };
                }

                if (item.Alternative == null)
                {
                    return item;
                }

                if (_options.RemovalMethod == "changeCategory" && members.Any(r => !r.DownloadClientHasPostImportCategory))
                {
                    return item with { Reason = "noCategory" };
                }

                var bound = row.DownloadClient == app.NzbDavClientName;
                var key = (bound ? new Uri(app.NzbDavBaseUrl).AbsoluteUri.TrimEnd('/') : row.DownloadClient, row.DownloadId);
                await Dispatch.WaitAsync(token);
                try
                {
                    if (context.Attempted.Contains(key) || !context.Current() || !Unchanged(members, await Queue()))
                    {
                        return item;
                    }

                    var library = await _sonarr.Library(token);
                    var preview = await _sonarr.Preview(row.DownloadId, token);
                    if (!files.SequenceEqual(preview))
                    {
                        return item;
                    }

                    var current = await Evaluate(initial, members, preview, library.Shows);
                    if (current.Intended != item.Intended || current.Alternative != item.Alternative || !current.Episodes.SequenceEqual(item.Episodes))
                    {
                        return item;
                    }

                    if (bound)
                    {
                        try
                        {
                            if (await _verifier.Inspect(row, token) != "completed")
                            {
                                return item with { Reason = "verificationFailed" };
                            }
                        }
                        catch (Exception) when (!token.IsCancellationRequested)
                        {
                            return item with { Outcome = "failed", Reason = "verificationFailed" };
                        }
                    }

                    var latest = await Queue();
                    if (!Unchanged(members, latest) || !Isolated(row, latest, preview, library.Paths) || !context.Current())
                    {
                        return item;
                    }

                    if (!_options.ConfirmEnabled)
                    {
                        return item with { Reason = "preview" };
                    }

                    token.ThrowIfCancellationRequested();
                    context.Attempted.Add(key);
                    _sent = true;
                    var reply = await _sonarr.Remove(row.Id, _options, token);
                    return await Confirm(item, row, bound, reply);
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    return item with { Outcome = "failed", Reason = _queueFailed ? "incompleteQueue" : "lookupFailed" };
                }
                finally
                {
                    Dispatch.Release();
                }
            }

            private async Task<CleanupItem> Confirm(CleanupItem item, BlockedRow row, bool bound, string reply)
            {
                var sonarr = "unknown";
                var remove = _options.RemovalMethod == "removeFromClient";
                var downloader = _options.RemovalMethod == "ignore" ? "notAttempted" : "unknown";
                for (var check = 0; check < 2; check++)
                {
                    try
                    {
                        var fresh = await Queue();
                        sonarr = fresh.Any(r => string.Equals(row.DownloadId, r.DownloadId, StringComparison.OrdinalIgnoreCase)) ? "present" : "removed";
                    }
                    catch (Exception) when (!token.IsCancellationRequested)
                    {
                        sonarr = "unknown";
                    }

                    if (remove && bound)
                    {
                        try
                        {
                            downloader = await _verifier.Inspect(row, token) == "absent" ? "removed" : "present";
                        }
                        catch (Exception) when (!token.IsCancellationRequested)
                        {
                            downloader = "unknown";
                        }
                    }

                    if (check != 0 || reply != "accepted" || _queueFailed || (sonarr != "present" && downloader != "present"))
                    {
                        break;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(2), token);
                }

                item = item with { Sonarr = sonarr, Downloader = downloader };
                if (reply == "rejected")
                {
                    return item with { Outcome = "failed", Sonarr = "rejected", Reason = "rejected" };
                }

                if (!remove && reply == "accepted" && sonarr == "removed")
                {
                    return item with
                    {
                        Outcome = "cleared",
                        Reason = "wrongSeries",
                        Downloader = _options.RemovalMethod == "changeCategory" ? "categoryRequested" : "notAttempted"
                    };
                }

                if (reply != "conflict" && sonarr == "removed" && downloader == "removed")
                {
                    return item with { Outcome = "removed", Reason = "wrongSeries" };
                }

                return reply == "accepted" && (sonarr == "present" || downloader == "present")
                    ? item with { Outcome = "failed", Reason = "stillPresent" }
                    : item with { Outcome = "unconfirmed", Reason = "unconfirmed" };
            }
        }
    }
}
