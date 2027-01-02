using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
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

    public record CleanupOptions(string RemovalMethod = "removeFromClient", string BlocklistMethod = "doNotBlocklist", bool ConfirmEnabled = false,
                                 [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[] TitleLanguages = null,
                                 [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[] KeepAudioLanguages = null,
                                 [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string MatchMethod = null,
                                 [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[] KeepTitleLanguages = null) : IEmbeddedDocument
    {
        private static bool Valid(int[] ids) => ids is { Length: > 0 } && ids.All(SonarrTitleLanguages.Known) && ids.Distinct().Count() == ids.Length;

        [JsonIgnore]
        public string EffectiveMethod => MatchMethod ?? "titleOnly";

        public bool HasLanguageOptions() => MatchMethod != null || TitleLanguages != null || KeepTitleLanguages != null || KeepAudioLanguages != null;

        public bool ValidLanguages() => TitleLanguages == null && EffectiveMethod switch
        {
            "titleOnly" => Valid(KeepTitleLanguages) && KeepAudioLanguages == null,
            "audioOnly" => KeepTitleLanguages == null && Valid(KeepAudioLanguages),
            _ => false
        };

        public CleanupOptions Normalized()
        {
            // Legacy titleLanguages listed removals. Preserve that meaning for old clients and saved jobs.
            var convert = KeepTitleLanguages == null && Valid(TitleLanguages);
            return this with
            {
                TitleLanguages = convert ? null : TitleLanguages,
                KeepTitleLanguages = convert
                    ? SonarrTitleLanguages.All.Select(l => l.Id).Except(TitleLanguages).ToArray()
                    : KeepTitleLanguages?.Order().ToArray(),
                KeepAudioLanguages = KeepAudioLanguages?.Order().ToArray()
            };
        }

        private static bool Same(int[] a, int[] b) => a == null ? b == null : b != null && a.Order().SequenceEqual(b.Order());

        public bool SameSettings(CleanupOptions other) => SameSelection(other) && ConfirmEnabled == other.ConfirmEnabled &&
            RemovalMethod == other.RemovalMethod && BlocklistMethod == other.BlocklistMethod;

        public bool SameSelection(CleanupOptions other) =>
            other != null && EffectiveMethod == other.EffectiveMethod &&
            Same(TitleLanguages, other.TitleLanguages) && Same(KeepTitleLanguages, other.KeepTitleLanguages) &&
            Same(KeepAudioLanguages, other.KeepAudioLanguages);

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
        public string JobType { get; set; } = QueueRemoveDownloadsWithHashFilenames.TypeId;
        public List<int> ApplicationIds { get; set; } = new();
        public int? IntervalMinutes { get; set; }
        public DateTime? NextDueUtc { get; set; }
        public JobState State { get; set; }
        public long Revision { get; set; }

        public static bool IsSearchScope(string scope) => scope is DefaultScope or "combined" or "randomProvider";

        public bool IsBusy() => State is JobState.Waiting or JobState.Running;
    }
}
