using System;
using System.Collections.Generic;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    public enum JobState
    {
        NeverRun,
        Waiting,
        Running,
        Succeeded,
        Partial,
        Failed,
        Interrupted
    }

    public record CleanupOptions(string RemovalMethod = "removeFromClient", string BlocklistMethod = "doNotBlocklist", bool ConfirmEnabled = false) : IEmbeddedDocument
    {
        public bool IsValid() => RemovalMethod is "removeFromClient" or "changeCategory" or "ignore" &&
            BlocklistMethod is "doNotBlocklist" or "blocklistAndSearch" or "blocklistOnly";
    }

    public class Job : ModelBase
    {
        public const string SearchType = "searchMissing";
        public const string DefaultScope = "onePerProvider";

        public string SearchScope { get; set; }
        public bool? ConcurrentSearches { get; set; }
        public CleanupOptions CleanupOptions { get; set; }

        public string Name { get; set; }
        public string JobType { get; set; } = HashedFilenameScan.TypeId;
        public List<int> ApplicationIds { get; set; } = new();
        public int? IntervalMinutes { get; set; }
        public DateTime? NextDueUtc { get; set; }
        public JobState State { get; set; }
        public long Revision { get; set; }

        public static bool IsSearchScope(string scope) => scope is DefaultScope or "combined" or "randomProvider";

        public bool IsBusy() => State is JobState.Waiting or JobState.Running;
    }
}
