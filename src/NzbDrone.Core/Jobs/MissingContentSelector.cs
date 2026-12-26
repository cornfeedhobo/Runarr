using System;
using System.Collections.Generic;
using System.Linq;

namespace NzbDrone.Core.Jobs
{
    // A null season denotes a movie. Season zero is a valid Sonarr key.
    public readonly record struct ContentKey(int SharedId, int? SeasonNumber);
    public readonly record struct LocalKey(int Id, int? SeasonNumber);
    public record Candidate(ContentKey Key, LocalKey Local, SearchTarget Target);

    public class SearchLibrary
    {
        private readonly HashSet<ContentKey> _conflicts = new();

        public RunTarget App { get; }
        public Dictionary<ContentKey, Candidate> Items { get; } = new();
        public HashSet<LocalKey> Queue { get; } = new();
        public HashSet<int> UnresolvedSeries { get; } = new();
        public bool Incomplete { get; set; }

        public SearchLibrary(RunTarget app)
        {
            App = app;
        }

        public void Add(Candidate item)
        {
            if (_conflicts.Contains(item.Key))
            {
                return;
            }

            if (!Items.TryAdd(item.Key, item) && Items[item.Key].Local != item.Local)
            {
                Items.Remove(item.Key);
                _conflicts.Add(item.Key);
                Incomplete = true;
            }
        }

        public bool Blocked(Candidate item) => Queue.Contains(item.Local) || UnresolvedSeries.Contains(item.Local.Id);
    }

    public record Winner(ContentKey Key, List<SearchLibrary> Recipients);

    public static class MissingContentSelector
    {
        public static List<Winner> Select(IEnumerable<SearchLibrary> libraries, bool concurrent, Func<int, int> pick, string scope = Job.DefaultScope)
        {
            var groups = new Dictionary<ContentKey, List<SearchLibrary>>();
            foreach (var library in libraries)
            {
                foreach (var item in library.Items.Values)
                {
                    if (library.Blocked(item))
                    {
                        continue;
                    }

                    if (!groups.TryGetValue(item.Key, out var members))
                    {
                        members = new List<SearchLibrary>();
                        groups.Add(item.Key, members);
                    }

                    members.Add(library);
                }
            }

            if (groups.Count == 0)
            {
                return [];
            }

            var keys = groups.Keys.ToList();
            var pools = keys.GroupBy(key => key.SeasonNumber.HasValue).Select(group => group.ToList()).ToList();
            if (scope == "combined")
            {
                pools = [keys];
            }
            else if (scope == "randomProvider" && pools.Count > 1)
            {
                pools = [pools[pick(pools.Count)]];
            }

            var winners = new List<Winner>();
            foreach (var pool in pools)
            {
                var key = pool[pick(pool.Count)];
                var matches = groups[key];
                winners.Add(new Winner(key, concurrent ? matches : [matches[pick(matches.Count)]]));
            }

            return winners;
        }
    }
}
