using System;
using System.Collections.Generic;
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
        public SearchEvidence Search { get; set; }
        public string Reason { get; set; }
        public Counts Counts { get; set; }
        public List<Finding> Findings { get; set; }
        public List<UncheckedDownload> Unchecked { get; set; }
    }

    public record SearchTarget(string Kind, string Title, int? TmdbId = null, int? TvdbId = null, int? SeasonNumber = null);
    public record SearchEvidence(string Outcome, SearchTarget Target = null);
    public record Counts(int Eligible, int Checked, int Flagged, int Unchecked);
    public record Finding(string Reference, string Title, string[] Filenames, string Reason = "allHashNames");
    public record UncheckedDownload(string Reference, string Title, string Reason);
}
