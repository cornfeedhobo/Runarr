using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Core.Applications;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Jobs
{
    public record TitleLanguage(int Id, string Name);
    public record JobType(string Id, string NameKey, string DescriptionKey, string[] Implementations,
                          [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TitleLanguage[] TitleLanguages = null,
                          [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? HasRootFolders = null);

    public interface IJobHandler
    {
        JobType Type { get; }
    }

    public record JobProgress(int RunId, int ApplicationId, string Stage, int Completed, int Total, int Flagged, int Unchecked);

    public record AppJobContext(HashSet<(string Client, string Id)> Attempted, Func<bool> Current, CleanupOptions CleanupOptions = null, int ApplicationId = 0, int RunId = 0, string[] AudioRoots = null, RemotePathMapping[] Mappings = null, Action<JobProgress> Report = null)
    {
        public void Progress(string stage, int completed = 0, int total = 0, int flagged = 0, int uncheckedCount = 0) =>
            Report?.Invoke(new JobProgress(RunId, ApplicationId, stage, completed, total, flagged, uncheckedCount));
    }

    public interface IAppJobHandler : IJobHandler
    {
        Task Execute(IApplicationSettings app, AppEvidence result, AppJobContext context, CancellationToken token);
    }

    public interface IRunJobHandler : IJobHandler
    {
        IAsyncEnumerable<AppOutcome> Execute(Job job, IReadOnlyList<RunTarget> targets, Func<RunTarget, bool> current, CancellationToken token);
    }

    public record RunTarget(int Ordinal, int ApplicationId, IApplicationSettings Settings)
    {
        // The runner must be able to drain sends even if the coordinator stops yielding.
        public Task<AppOutcome> Submission { get; set; }
    }

    public record AppOutcome(int Ordinal, JobState State, AppEvidence Evidence)
    {
        public static AppOutcome Search(int ordinal, string outcome, SearchTarget target = null, string reason = null)
        {
            var state = outcome == "failed" ? JobState.Failed :
                outcome == "unconfirmed" || reason == "incompleteCoverage" ? JobState.Partial : JobState.Succeeded;
            return new AppOutcome(ordinal, state, new AppEvidence { Search = new SearchEvidence(outcome, target), Reason = reason });
        }
    }
}
