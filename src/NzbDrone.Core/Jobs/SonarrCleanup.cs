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
    {
        // Distinct job definitions can select the same application.
        private static readonly SemaphoreSlim Dispatch = new(1);
        protected CancellationToken Token => token;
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
            var path = RemotePathMapping.Resolve(remotePath, context.Mappings);
            return path != null && AudioTrackProbe.UnderRoot(path, context.AudioRoots) ? path : null;
        }

        protected CleanupOptions Options => _report.Options;
        protected virtual bool Localized => false;
        protected bool AudioOnly => Options.EffectiveMethod == "audioOnly";
        protected virtual CleanupItem Classify(CleanupItem item, BlockedRow row, CleanupSeries[] shows) => item;
        protected abstract Task<CleanupItem> Evaluate(CleanupItem item, BlockedRow[] members, PreviewFile[] files, CleanupSeries[] shows);

        protected readonly SonarrCleanupClient _sonarr = new(http, app);
        private readonly NzbDavVerifier _verifier = new(http, app);
        private readonly CleanupEvidence _report = new([], context.CleanupOptions ?? new CleanupOptions());
        private readonly HashSet<string> _unresolved = new(StringComparer.OrdinalIgnoreCase);
        private (CleanupSeries[] Shows, string[] Paths)? _library;

        private async Task<List<BlockedRow>> Queue()
        {
            try
            {
                return await _sonarr.Queue(token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                _report.Failure = CleanupFailure.From(ex, "Sonarr GET /api/v3/queue");
                throw;
            }
        }

        private async Task<List<BlockedRow>> ReadAndReconcile()
        {
            var claims = pending.ForApp(context.ApplicationId);
            if (claims.Count == 0)
            {
                return await Queue();
            }

            await Dispatch.WaitAsync(token);
            try
            {
                var rows = await Queue();
                foreach (var claim in pending.ForApp(context.ApplicationId))
                {
                    var present = rows.Where(r => string.Equals(r.DownloadId, claim.DownloadId, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (present.Length == 0 && Options.ConfirmEnabled && context.Current() && claim.CanVerify(app))
                    {
                        var absent = !claim.NeedsVerifier;
                        if (!absent)
                        {
                            try
                            {
                                absent = await _verifier.Absent(claim.DownloadId, token);
                            }
                            catch (Exception) when (!token.IsCancellationRequested)
                            {
                                // An unreadable verifier cannot prove the earlier removal completed.
                            }
                        }

                        if (absent && context.Current())
                        {
                            pending.Release(claim);
                            continue;
                        }
                    }

                    _unresolved.Add(claim.DownloadId);
                    if (!present.Any(r => r.Blocked))
                    {
                        (_report.PendingReferences ??= []).Add(Safe(claim.DownloadId, claim.RunId.ToString()));
                    }
                }

                return rows;
            }
            finally
            {
                Dispatch.Release();
            }
        }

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
                    _library = await _sonarr.Library(token, true, AudioOnly);
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    _report.Failure = CleanupFailure.From(ex);
                }
            }

            foreach (var members in SonarrCleanupClient.Transfers(rows))
            {
                token.ThrowIfCancellationRequested();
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
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    _report.Items.Add(item with { Outcome = "failed", Reason = "lookupFailed", Failure = CleanupFailure.From(ex) });
                }
            }

            if (_report.Failure != null)
            {
                result.Reason = _report.Failure.Endpoint == "Sonarr GET /api/v3/queue" ? "incompleteQueue" : "incompleteLibrary";
            }
        }

        protected string Safe(string value, string fallback = null)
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
                _library ??= await _sonarr.Library(token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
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
                files = await _sonarr.Preview(row.DownloadId, token);
                if (!Isolated(row, rows, files, paths))
                {
                    return item with { Reason = "unsafeOutput" };
                }

                item = await Evaluate(initial, members, files, shows);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                return item with { Outcome = "failed", Reason = "lookupFailed", Failure = CleanupFailure.From(ex) };
            }

            if (Localized ? item.Snapshot == null : item.Alternative == null)
            {
                return item;
            }

            if (_report.Options.RemovalMethod == "changeCategory" && members.Any(r => !r.DownloadClientHasPostImportCategory))
            {
                return item with { Reason = "noCategory" };
            }

            var claim = PendingCleanup.Create(app, row.DownloadClient, row.DownloadId, context.ApplicationId, context.RunId, Options.RemovalMethod);
            var bound = claim.VerifierBound;
            var key = (claim.TransferKey, claim.DownloadId);
            await Dispatch.WaitAsync(token);
            try
            {
                if (pending.Exists(claim))
                {
                    return item with { Outcome = "unconfirmed", Reason = "pending" };
                }

                if (context.Attempted.Contains(key) || !context.Current() || !Unchanged(members, await Queue()))
                {
                    return item;
                }

                (CleanupSeries[] Shows, string[] Paths) library;
                try
                {
                    library = await _sonarr.Library(token, Localized, AudioOnly);
                }
                catch (Exception ex) when (Localized && !token.IsCancellationRequested)
                {
                    _report.Failure = CleanupFailure.From(ex);
                    return item with { Outcome = "unevaluated", Reason = "evaluationStopped" };
                }

                var preview = await _sonarr.Preview(row.DownloadId, token);
                if (!files.SequenceEqual(preview))
                {
                    return item;
                }

                var fresh = Localized ? Classify(initial, row, library.Shows) : initial;
                var current = await Evaluate(fresh, members, preview, library.Shows);
                if (current.Intended != item.Intended || current.Alternative != item.Alternative ||
                    (Localized ? current.Snapshot != item.Snapshot : !current.Episodes.SequenceEqual(item.Episodes)))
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
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        return item with { Outcome = "failed", Reason = "verificationFailed", Failure = CleanupFailure.From(ex) };
                    }
                }

                var latest = await Queue();
                if (!Unchanged(members, latest) || !Isolated(row, latest, preview, library.Paths) || !context.Current())
                {
                    return item;
                }

                var eligible = Localized ? item with { Localized = item.Localized with { Eligible = true } } : item;
                if (!Options.ConfirmEnabled)
                {
                    return eligible with { Reason = "preview" };
                }

                if (!pending.Acquire(claim))
                {
                    return item with { Outcome = "unconfirmed", Reason = "pending" };
                }

                var started = false;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (!context.Current())
                    {
                        return item;
                    }

                    token.ThrowIfCancellationRequested();
                    context.Attempted.Add(key);
                    started = true;
                    var (reply, failure) = await _sonarr.Remove(row.Id, Options, token);
                    if (Localized && Options.BlocklistMethod == "blocklistAndSearch")
                    {
                        var replacement = reply switch { "accepted" => "requested", "rejected" => "rejected", _ => "unknown" };
                        eligible = eligible with { Localized = eligible.Localized with { Replacement = replacement } };
                    }

                    item = await Confirm(eligible with { Failure = failure }, row, bound, reply);
                    if (item.Sonarr == "removed" && (!claim.NeedsVerifier || item.Downloader == "removed"))
                    {
                        pending.Release(claim);
                    }

                    return item;
                }
                finally
                {
                    if (!started)
                    {
                        pending.Release(claim);
                    }
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                return _report.Failure != null
                    ? item with { Outcome = "failed", Reason = "incompleteQueue" }
                    : item with { Outcome = "failed", Reason = "lookupFailed", Failure = CleanupFailure.From(ex) };
            }
            finally
            {
                Dispatch.Release();
            }
        }

        private async Task<CleanupItem> Confirm(CleanupItem item, BlockedRow row, bool bound, string reply)
        {
            var sonarr = "unknown";
            var remove = _report.Options.RemovalMethod == "removeFromClient";
            var downloader = _report.Options.RemovalMethod == "ignore" ? "notAttempted" : "unknown";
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
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        item = item with { VerificationFailure = CleanupFailure.From(ex) };
                        downloader = "unknown";
                    }
                }

                if (check != 0 || reply != "accepted" || _report.Failure != null || (sonarr != "present" && downloader != "present"))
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
                    Reason = Localized ? "localizedRemoved" : "wrongSeries",
                    Downloader = _report.Options.RemovalMethod == "changeCategory" ? "categoryRequested" : "notAttempted"
                };
            }

            if (reply != "conflict" && sonarr == "removed" && downloader == "removed")
            {
                return item with { Outcome = "removed", Reason = Localized ? "localizedRemoved" : "wrongSeries" };
            }

            return reply == "accepted" && (sonarr == "present" || downloader == "present")
                ? item with { Outcome = "failed", Reason = "stillPresent" }
                : item with { Outcome = "unconfirmed", Reason = "unconfirmed" };
        }
    }
}
