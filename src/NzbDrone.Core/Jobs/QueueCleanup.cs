using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;

namespace NzbDrone.Core.Jobs
{
    internal abstract class QueueCleanup(IHttpClient http, PendingCleanupRepository pending, IApplicationSettings app, AppJobContext context, CancellationToken token)
    {
        // Distinct job definitions can select the same application.
        private static readonly SemaphoreSlim Dispatch = new(1);
        protected AppJobContext Context => context;
        protected IApplicationSettings App => app;
        protected CancellationToken Token => token;
        protected CleanupOptions Options => _report.Options;
        protected virtual bool Localized => false;
        protected virtual bool HashFilenames => false;
        private string RemovalReason => HashFilenames ? "hashedRemoved" : Localized ? "localizedRemoved" : "wrongSeries";
        protected readonly ArrCleanupClient _client = new(http, app);
        private readonly NzbDavVerifier _verifier = app is SonarrSettings sonarr ? new(http, sonarr) : null;
        protected readonly CleanupEvidence _report = new([], context.CleanupOptions ?? new CleanupOptions());
        protected readonly HashSet<string> _unresolved = new(StringComparer.OrdinalIgnoreCase);

        private async Task<List<BlockedRow>> Queue()
        {
            try
            {
                return await _client.Queue(token, !HashFilenames);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                _report.Failure = CleanupFailure.From(ex, _client.QueueEndpoint);
                throw;
            }
        }

        protected async Task<List<BlockedRow>> ReadAndReconcile()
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
                    if (HashFilenames || !present.Any(r => r.Blocked))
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

        protected string Safe(string value, string fallback = null)
        {
            if (string.IsNullOrWhiteSpace(value) || value is "." or ".." || value.Length > 512 || value.Any(char.IsControl) ||
                value.IndexOfAny(['/', '\\', '@', '=']) >= 0 || value == app.AuthUsername)
            {
                return fallback;
            }

            foreach (var secret in new[] { app.ApiKey, app.AuthPassword, (app as SonarrSettings)?.NzbDavApiKey })
            {
                if (!string.IsNullOrEmpty(secret) && value.Contains(secret, StringComparison.Ordinal))
                {
                    return fallback;
                }
            }

            return value;
        }

        protected static bool Unchanged(BlockedRow[] members, List<BlockedRow> fresh) =>
            fresh.Where(r => string.Equals(r.DownloadId, members[0].DownloadId, StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.Id).SequenceEqual(members);

        protected static bool Isolated(BlockedRow row, List<BlockedRow> rows, PreviewFile[] files, string[] paths)
        {
            var others = rows.Where(r => r.DownloadId != row.DownloadId && !string.IsNullOrEmpty(r.OutputPath)).Select(r => r.OutputPath);
            return ArrCleanupClient.Isolated(row.Title, row.OutputPath, files.Select(f => f.Path), paths.Concat(others));
        }

        protected async Task<CleanupItem> Apply(
            CleanupItem item,
            BlockedRow[] members,
            Func<Task<(CleanupItem Stop, PreviewFile[] Files, string[] Paths)>> revalidate)
        {
            var row = members[0];
            if (_report.Options.RemovalMethod == "changeCategory" && members.Any(r => !r.DownloadClientHasPostImportCategory))
            {
                return item with { Reason = "noCategory" };
            }

            if (HashFilenames && !Options.ConfirmEnabled)
            {
                return item with { Reason = "hashPreview" };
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

                var (stop, preview, paths) = await revalidate();
                if (stop != null)
                {
                    return stop;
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
                if (!Unchanged(members, latest) || !context.Current())
                {
                    return item;
                }

                if (!Isolated(row, latest, preview, paths))
                {
                    return item with { Reason = "unsafeOutput" };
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
                    var (reply, failure) = await _client.Remove(row.Id, Options, token);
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
                    Reason = RemovalReason,
                    Downloader = _report.Options.RemovalMethod == "changeCategory" ? "categoryRequested" : "notAttempted"
                };
            }

            if (reply != "conflict" && sonarr == "removed" && downloader == "removed")
            {
                return item with { Outcome = "removed", Reason = RemovalReason };
            }

            return reply == "accepted" && (sonarr == "present" || downloader == "present")
                ? item with { Outcome = "failed", Reason = "stillPresent" }
                : item with { Outcome = "unconfirmed", Reason = "unconfirmed" };
        }
    }
}
