using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    public class LatestAttempt : ApplicationResult
    {
        public string JobType { get; set; } = QueueRemoveDownloadsWithHashFilenames.TypeId;
        public List<ApplicationResult> Results { get; set; }
        public string Trigger { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
    }

    public class ApplicationResult : AppEvidence
    {
        public int? ApplicationId { get; set; }
        public string ApplicationName { get; set; }
    }

    public class AppEvidence : IEmbeddedDocument
    {
        public CleanupEvidence Cleanup { get; set; }
        public SearchEvidence Search { get; set; }
        public string Reason { get; set; }
        public Counts Counts { get; set; }
        public List<Finding> Findings { get; set; }
        public List<UncheckedDownload> Unchecked { get; set; }
    }

    public record CleanupFailure(string Endpoint, string Reason, int? StatusCode = null)
    {
        // Persist only fixed route names and bounded reasons. Remote errors can contain credentials.
        internal static CleanupFailure From(Exception error, string endpoint = null)
        {
            var scan = error as ScanException;
            var status = scan?.StatusCode ?? (int?)(error as HttpRequestException)?.StatusCode;
            var reason = error switch
            {
                _ when status != null => "httpError",
                TimeoutException or OperationCanceledException or WebException { Status: WebExceptionStatus.Timeout } => "timeout",
                WebException or HttpRequestException => "unreachable",
                JsonException => "invalidResponse",
                ScanException { Message: "timeout" or "unreachable" or "rateLimited" } => scan.Message,
                ScanException => "invalidResponse",
                _ => "lookupFailed"
            };
            return new CleanupFailure(scan?.Endpoint ?? endpoint, reason, status);
        }
    }

    public record CleanupShow(string Title, int TvdbId, int? TvmazeId = null);
    public record CleanupEpisode(int Season, int Number, string Title, string IntendedTitle);
    public record AffectedEpisode(int Id, int Season, int Number);
    public record LocalizedDecision(string Match, string Translation = null, int? LanguageId = null, string LanguageName = null,
                                    CleanupShow[] Conflicts = null, string Profile = null, string ProtectingFormat = null,
                                    AffectedEpisode[] Episodes = null, bool Eligible = false, string Replacement = "notRequested", string[] AudioLanguages = null,
                                    string ProtectingLanguage = null);

    public record CleanupItem(string Reference, string Title, string Client, string Outcome, string Reason,
                              string Sonarr = "notAttempted", string Downloader = "notAttempted",
                              CleanupShow Intended = null, CleanupShow Alternative = null, CleanupEpisode[] Episodes = null,
                              CleanupFailure Failure = null, CleanupFailure VerificationFailure = null, LocalizedDecision Localized = null)
    {
        internal string Snapshot { get; init; }
    }

    public record CleanupEvidence(List<CleanupItem> Items, CleanupOptions Options = null)
    {
        public CleanupFailure Failure { get; set; }
        public List<string> PendingReferences { get; set; }
        private static string[] Names(int[] ids) => ids?.Where(SonarrTitleLanguages.Known).Select(id => SonarrTitleLanguages.All[id - 1].Name).ToArray();
        public string[] TitleLanguageNames => Names(Options?.TitleLanguages);
        public string[] KeepTitleLanguageNames => Names(Options?.KeepTitleLanguages);
        public string[] KeepAudioLanguageNames => Names(Options?.KeepAudioLanguages);
        private static bool EvaluatedLanguage(CleanupItem item) => item.Localized is { Match: not "audioCandidate" };
        private bool HasLocalizedResults => Options?.HasLanguageOptions() == true && (Failure == null || Items.Any(EvaluatedLanguage));
        public int? Matched => !HasLocalizedResults || Options.EffectiveMethod == "audioOnly" ? null : Items.Count(i => i.Localized?.Match == "matched");
        public int? Eligible => !HasLocalizedResults ? null : Items.Count(i => i.Localized?.Eligible == true);
        public int Evaluated => Items.Count(i => EvaluatedLanguage(i) || i.Alternative != null || i.Reason is "intendedMatch" or "ambiguous");
        public int Attempted => Items.Count(i => i.Sonarr != "notAttempted");
        public int Unevaluated => Items.Count(i => i.Outcome == "unevaluated");
        public int Cleared => Items.Count(i => i.Outcome == "cleared");
        public int Removed => Items.Count(i => i.Outcome == "removed");
        public int Kept => Items.Count(i => i.Outcome == "kept");
        public int Failed => Items.Count(i => i.Outcome == "failed");
        public int Unconfirmed => Items.Count(i => i.Outcome == "unconfirmed");
    }

    public record SearchTarget(string Kind, string Title, int? TmdbId = null, int? TvdbId = null, int? SeasonNumber = null);
    public record SearchEvidence(string Outcome, SearchTarget Target = null);
    public record Counts(int Eligible, int Checked, int Flagged, int Unchecked);
    public record Finding(string Reference, string Title, string[] Filenames, string Reason = "allHashNames");
    public record UncheckedDownload(string Reference, string Title, string Reason);
}
