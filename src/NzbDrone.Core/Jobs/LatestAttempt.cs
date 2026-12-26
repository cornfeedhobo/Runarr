using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    public class LatestAttempt : ApplicationResult
    {
        public string JobType { get; set; } = HashedFilenameScan.TypeId;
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

    public record CleanupShow(string Title, int TvdbId, int? TvmazeId = null);
    public record CleanupEpisode(int Season, int Number, string Title, string IntendedTitle);
    public record CleanupItem(string Reference, string Title, string Client, string Outcome, string Reason,
                              string Sonarr = "notAttempted", string Downloader = "notAttempted",
                              CleanupShow Intended = null, CleanupShow Alternative = null, CleanupEpisode[] Episodes = null);

    public record CleanupEvidence(List<CleanupItem> Items, CleanupOptions Options = null)
    {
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
