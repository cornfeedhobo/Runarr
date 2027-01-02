using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using static NzbDrone.Core.RootFolders.RemotePathMapping;

namespace NzbDrone.Core.Jobs
{
    public class QueueRemoveDownloadsWithHashFilenames(IHttpClient http, PendingCleanupRepository pending) : IAppJobHandler
    {
        // Saved jobs, history and API clients use this ID independently of the display name.
        public const string TypeId = "hashedFilenames";
        public JobType Type { get; } = new(
            TypeId,
            "JobQueueRemoveDownloadsWithHashFilenames",
            "JobQueueRemoveDownloadsWithHashFilenamesHelp",
            ["Sonarr", "Radarr"]);

        public static string Leaf(string path) => path?.Replace('\\', '/').Split('/')[^1];

        public static bool IsHashName(string name)
        {
            var stem = name.Split('.', 2)[0];
            return stem.Length is 32 or 40 or 64 && Regex.IsMatch(stem, @"\A[0-9a-fA-F]+\z");
        }

        private static string[] Candidates(IEnumerable<string> paths) =>
            paths.Select(Leaf).Where(f => Path.GetExtension(f)?.ToLowerInvariant() is not
                (".srt" or ".ass" or ".ssa" or ".sub" or ".idx" or ".vtt" or ".jpg" or ".jpeg" or ".png" or ".webp")).ToArray();

        public Task Execute(IApplicationSettings app, AppEvidence result, AppJobContext context, CancellationToken token) =>
            new Run(http, pending, app, context, token).Execute(result);

        private sealed class Run(IHttpClient http, PendingCleanupRepository pending, IApplicationSettings app, AppJobContext context, CancellationToken token)
            : QueueCleanup(http, pending, app, context, token)
        {
            protected override bool HashFilenames => true;

            public async Task Execute(AppEvidence result)
            {
                if (!Options.IsValid() || Options.HasLanguageOptions())
                {
                    throw new ScanException("invalidCleanupOptions");
                }

                var rows = Options.ConfirmEnabled ? await ReadAndReconcile() : await _client.Queue(Token, false);
                var downloads = ArrCleanupClient.Downloads(rows);
                var matches = new List<(Finding Finding, BlockedRow[] Members, string[] Paths)>();
                var skipped = new List<UncheckedDownload>();
                var listings = new Dictionary<string, (ILookup<string, string> Files, string Error)>();
                var completed = 0;
                Context.Progress("files", total: downloads.Count);
                foreach (var download in downloads)
                {
                    Token.ThrowIfCancellationRequested();
                    var parent = download.Parent();
                    if (parent == null)
                    {
                        var reason = download.DownloadId == null ? "missingDownloadId" : "invalidOutputPath";
                        skipped.Add(new UncheckedDownload(download.Reference, download.Title, reason));
                    }
                    else
                    {
                        var key = Canonical(parent);
                        if (!listings.TryGetValue(key, out var listing))
                        {
                            try
                            {
                                listing = (await _client.MediaFiles(parent, Token), null);
                            }
                            catch (ScanException ex)
                            {
                                listing = (null, ex.Message);
                            }

                            listings.Add(key, listing);
                        }

                        var paths = listing.Files?[download.Output].ToArray() ?? [];
                        var files = Candidates(paths);
                        if (files.Length == 0)
                        {
                            skipped.Add(new UncheckedDownload(download.Reference, download.Title, listing.Error ?? "noCandidates"));
                        }
                        else if (files.All(IsHashName))
                        {
                            matches.Add((new Finding(download.Reference, download.Title, files), download.Members, paths));
                        }
                    }

                    Context.Progress("files", ++completed, downloads.Count, matches.Count, skipped.Count);
                }

                result.Counts = new Counts(downloads.Count, downloads.Count - skipped.Count, matches.Count, skipped.Count);
                result.Findings = matches.Select(m => m.Finding).ToList();
                result.Unchecked = skipped;
                result.Cleanup = _report;
                foreach (var match in matches)
                {
                    Token.ThrowIfCancellationRequested();
                    if (Options.ConfirmEnabled)
                    {
                        Context.Progress("cleanup", _report.Items.Count, matches.Count);
                    }

                    _report.Items.Add(await Process(match.Finding, match.Members, match.Paths));
                }
            }

            private async Task<CleanupItem> Process(Finding finding, BlockedRow[] members, string[] paths)
            {
                var row = members[0];
                var item = new CleanupItem(finding.Reference, finding.Title, Safe(row.DownloadClient), "kept", "changed");
                if (_report.Failure != null)
                {
                    return item with { Outcome = "unevaluated", Reason = "evaluationStopped" };
                }

                if (_unresolved.Contains(row.DownloadId))
                {
                    return item with { Outcome = "unconfirmed", Reason = "pending" };
                }

                if (members.Any(r => !r.Blocked))
                {
                    return item with { Reason = "importPending" };
                }

                if (Safe(row.DownloadClient) == null || Safe(row.Title) == null || Safe(row.DownloadId) == null ||
                    row.Size <= 0 || string.IsNullOrWhiteSpace(row.OutputPath) ||
                    (App is SonarrSettings ? row.SeriesId <= 0 : row.MovieId is not > 0) ||
                    members.Any(r => r.DownloadClient != row.DownloadClient || r.Title != row.Title || r.Size != row.Size ||
                        r.SeriesId != row.SeriesId || r.MovieId != row.MovieId || r.OutputPath != row.OutputPath || r.Category != row.Category))
                {
                    return item with { Reason = "mixedTransfer" };
                }

                return await Apply(item, members, async () =>
                {
                    // The bulk listing has neither download IDs nor sizes.
                    var files = await _client.Preview(row.DownloadId, Token, filterExisting: true);
                    if (files.Any(f => f.DownloadId != row.DownloadId) ||
                        !files.Select(f => f.Path).SequenceEqual(paths.Order(StringComparer.Ordinal)))
                    {
                        return (item, null, null);
                    }

                    var preview = await _client.Preview(row.DownloadId, Token);
                    if (!preview.SequenceEqual(files))
                    {
                        return (item, null, null);
                    }

                    return (null, preview, await _client.RootPaths(Token));
                });
            }
        }
    }
}
