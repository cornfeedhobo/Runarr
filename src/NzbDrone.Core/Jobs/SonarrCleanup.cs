using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Jobs
{
    internal abstract class SonarrCleanup(IHttpClient http, PendingCleanupRepository pending, SonarrSettings app, AppJobContext context, CancellationToken token)
        : QueueCleanup(http, pending, app, context, token)
    {
        protected string StreamBaseUrl(string client)
        {
            if (!string.IsNullOrEmpty(app.StrmBaseUrl))
            {
                return app.StrmBaseUrl;
            }

            return client == app.NzbDavClientName && !string.IsNullOrEmpty(app.NzbDavBaseUrl)
                ? app.NzbDavBaseUrl.TrimEnd('/') + "/view/" : null;
        }

        protected string LocalAudioPath(string remotePath)
        {
            var path = RemotePathMapping.Resolve(remotePath, Context.Mappings);
            return path != null && AudioTrackProbe.UnderRoot(path, Context.AudioRoots) ? path : null;
        }

        protected bool AudioOnly => Options.EffectiveMethod == "audioOnly";
        protected virtual CleanupItem Classify(CleanupItem item, BlockedRow row, CleanupSeries[] shows) => item;
        protected abstract Task<CleanupItem> Evaluate(CleanupItem item, BlockedRow[] members, PreviewFile[] files, CleanupSeries[] shows);

        private (CleanupSeries[] Shows, string[] Paths)? _library;

        public async Task Execute(AppEvidence result)
        {
            if (!Options.IsValid() || (Localized ? !Options.ValidLanguages() : Options.HasLanguageOptions()))
            {
                throw new ScanException("invalidCleanupOptions");
            }

            result.Cleanup = _report;
            var rows = await ReadAndReconcile();
            if (Localized)
            {
                try
                {
                    _library = await _client.Library(Token, true, AudioOnly);
                }
                catch (Exception ex) when (!Token.IsCancellationRequested)
                {
                    _report.Failure = CleanupFailure.From(ex);
                }
            }

            var transfers = ArrCleanupClient.Transfers(rows).ToArray();
            foreach (var members in transfers)
            {
                Token.ThrowIfCancellationRequested();
                Context.Progress("cleanup", _report.Items.Count, transfers.Length);
                var row = members[0];
                var reference = row.Id.ToString();
                var item = new CleanupItem(Safe(row.DownloadId, reference), Safe(row.Title, reference), Safe(row.DownloadClient, reference), "kept", "mixedTransfer");
                if (_report.Failure != null)
                {
                    _report.Items.Add(item with { Outcome = "unevaluated", Reason = "evaluationStopped" });
                    continue;
                }

                try
                {
                    _report.Items.Add(await Process(item, members, rows));
                }
                catch (Exception ex) when (!Token.IsCancellationRequested)
                {
                    _report.Items.Add(item with { Outcome = "failed", Reason = "lookupFailed", Failure = CleanupFailure.From(ex) });
                }
            }

            if (_report.Failure != null)
            {
                result.Reason = _report.Failure.Endpoint == "Sonarr GET /api/v3/queue" ? "incompleteQueue" : "incompleteLibrary";
            }
        }

        private async Task<CleanupItem> Process(CleanupItem item, BlockedRow[] members, List<BlockedRow> rows)
        {
            var row = members[0];
            if (Localized)
            {
                item = Classify(item, row, _library.Value.Shows);
            }

            if (_unresolved.Contains(row.DownloadId))
            {
                return item with { Outcome = "unconfirmed", Reason = "pending" };
            }

            if (Localized && item.Localized?.Match != (AudioOnly ? "audioCandidate" : "matched"))
            {
                return item;
            }

            if (members.Any(r => !r.Eligible || r.SeriesId != row.SeriesId || r.Title != row.Title || r.Size != row.Size ||
                r.OutputPath != row.OutputPath || r.Category != row.Category) ||
                !Unchanged(members, rows) || Safe(row.Title) == null || Safe(row.DownloadClient) == null || Safe(row.DownloadId) == null)
            {
                return item;
            }

            try
            {
                _library ??= await _client.Library(Token);
            }
            catch (Exception ex) when (!Token.IsCancellationRequested)
            {
                _report.Failure = CleanupFailure.From(ex);
                return item with { Outcome = "unevaluated", Reason = "evaluationStopped" };
            }

            var (shows, paths) = _library.Value;
            var intended = shows.SingleOrDefault(s => s.Id == row.SeriesId);
            if (intended?.TvdbId > 0 && Safe(intended.Title) != null)
            {
                item = item with { Intended = new CleanupShow(intended.Title, intended.TvdbId) };
            }

            var initial = item with { Reason = "incompleteEvidence" };
            PreviewFile[] files;
            try
            {
                files = await _client.Preview(row.DownloadId, Token);
                if (!Isolated(row, rows, files, paths))
                {
                    return item with { Reason = "unsafeOutput" };
                }

                item = await Evaluate(initial, members, files, shows);
            }
            catch (Exception ex) when (!Token.IsCancellationRequested)
            {
                return item with { Outcome = "failed", Reason = "lookupFailed", Failure = CleanupFailure.From(ex) };
            }

            if (Localized ? item.Snapshot == null : item.Alternative == null)
            {
                return item;
            }

            return await Apply(item, members, async () =>
            {
                (CleanupSeries[] Shows, string[] Paths) library;
                try
                {
                    library = await _client.Library(Token, Localized, AudioOnly);
                }
                catch (Exception ex) when (Localized && !Token.IsCancellationRequested)
                {
                    _report.Failure = CleanupFailure.From(ex);
                    return (item with { Outcome = "unevaluated", Reason = "evaluationStopped" }, null, null);
                }

                var preview = await _client.Preview(row.DownloadId, Token);
                if (!files.SequenceEqual(preview))
                {
                    return (item, null, null);
                }

                var fresh = Localized ? Classify(initial, row, library.Shows) : initial;
                var current = await Evaluate(fresh, members, preview, library.Shows);
                if (current.Intended != item.Intended || current.Alternative != item.Alternative ||
                    (Localized ? current.Snapshot != item.Snapshot : !current.Episodes.SequenceEqual(item.Episodes)))
                {
                    return (item, null, null);
                }

                return (null, preview, library.Paths);
            });
        }
    }
}
