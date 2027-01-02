using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace NzbDrone.Core.Jobs
{
    public class SearchMissingContent : IRunJobHandler
    {
        private readonly ArrSearchClient _client;

        public JobType Type { get; } = new(Job.SearchType, "JobSearchMissingContent", "JobSearchMissingContentHelp", ["Radarr", "Sonarr"]);

        public SearchMissingContent(ArrSearchClient client)
        {
            _client = client;
        }

        public async IAsyncEnumerable<AppOutcome> Execute(Job job, IReadOnlyList<RunTarget> targets, Func<RunTarget, bool> current, [EnumeratorCancellation] CancellationToken token)
        {
            var libraries = new List<SearchLibrary>();
            foreach (var app in targets)
            {
                token.ThrowIfCancellationRequested();
                string error = null;
                try
                {
                    libraries.Add(await _client.Collect(app, token));
                }
                catch (ScanException ex)
                {
                    error = ex.Message;
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    error = "runnerFailure";
                }

                if (error != null)
                {
                    yield return AppOutcome.Search(app.Ordinal, "failed", reason: error);
                }
            }

            var winners = MissingContentSelector.Select(libraries, job.ConcurrentSearches == true, Random.Shared.Next, job.SearchScope);
            var selected = winners.SelectMany(w => w.Recipients).ToHashSet();
            foreach (var library in libraries.Where(l => !selected.Contains(l)))
            {
                yield return Skip(library, winners);
            }

            foreach (var winner in winners)
            {
                var sends = new List<Task<AppOutcome>>();
                foreach (var library in winner.Recipients)
                {
                    token.ThrowIfCancellationRequested();
                    library.App.Submission = Send(library, library.Items[winner.Key], current, token);
                    sends.Add(library.App.Submission);
                }

                await foreach (var completed in Task.WhenEach(sends).WithCancellation(token))
                {
                    yield return await completed;
                }
            }
        }

        private static AppOutcome Skip(SearchLibrary library, List<Winner> winners)
        {
            var ordinal = library.App.Ordinal;
            var warning = library.Incomplete ? "incompleteCoverage" : null;
            foreach (var winner in winners)
            {
                if (library.Items.TryGetValue(winner.Key, out var item))
                {
                    return AppOutcome.Search(ordinal, library.Blocked(item) ? "queued" : "notSelected", item.Target, warning);
                }
            }

            var outcome = library.Items.Count == 0 ? (library.Incomplete ? "skipped" : "noMissing") :
                library.Items.Values.All(library.Blocked) ? "allQueued" : "notSelected";
            return AppOutcome.Search(ordinal, outcome, reason: warning);
        }

        private async Task<AppOutcome> Send(SearchLibrary library, Candidate item, Func<RunTarget, bool> current, CancellationToken token)
        {
            var app = library.App;
            try
            {
                if (!current(app))
                {
                    return AppOutcome.Search(app.Ordinal, "failed", item.Target, "targetChanged");
                }

                var outcome = await _client.Search(app, item.Local, token);
                var reason = outcome == "failed" ? "searchRejected" : library.Incomplete ? "incompleteCoverage" : null;
                return AppOutcome.Search(app.Ordinal, outcome, item.Target, reason);
            }
            catch (Exception) when (!token.IsCancellationRequested)
            {
                return AppOutcome.Search(app.Ordinal, "failed", item.Target, "runnerFailure");
            }
        }
    }
}
