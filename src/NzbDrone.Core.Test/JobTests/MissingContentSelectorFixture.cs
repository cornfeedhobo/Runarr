using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    public class MissingContentSelectorFixture
    {
        private static Candidate Item(int id, int? season = null) => new(new ContentKey(id, season), new LocalKey(id, season), null);

        [TestCase(false)]
        [TestCase(true)]
        public void scopes_weight_distinct_items_or_nonempty_providers(bool reversed)
        {
            var movies = new SearchLibrary(new RunTarget(0, 11, null));
            var seasons = new SearchLibrary(new RunTarget(1, 12, null));
            var apps = reversed ? new[] { seasons, movies } : new[] { movies, seasons };
            foreach (var id in Enumerable.Range(1, 90))
            {
                movies.Add(Item(id));
            }

            foreach (var id in Enumerable.Range(1, 10))
            {
                seasons.Add(Item(id, 0));
            }

            var both = MissingContentSelector.Select(apps, true, _ => 0);
            both.Count.Should().Be(2);
            both.Count(w => w.Key.SeasonNumber != null).Should().Be(1);
            var combined = Enumerable.Range(0, 100).Select(i =>
                MissingContentSelector.Select(apps, true, _ => i, "combined").Single().Key).ToList();
            combined.Distinct().Should().HaveCount(100);
            combined.Count(k => k.SeasonNumber != null).Should().Be(10);
            var providers = Enumerable.Range(0, 2).Select(i =>
                MissingContentSelector.Select(apps, true, n => n == 2 ? i : 0, "randomProvider").Single().Key);
            providers.Count(k => k.SeasonNumber != null).Should().Be(1);

            movies.Queue.UnionWith(movies.Items.Values.Select(c => c.Local));
            foreach (var scope in new[] { "onePerProvider", "combined", "randomProvider" })
            {
                MissingContentSelector.Select(apps, true, _ => 0, scope).Single().Key.SeasonNumber.Should().Be(0);
            }
        }

        [Test]
        public void duplicate_memberships_do_not_bias_either_draw()
        {
            var a = new SearchLibrary(new RunTarget(0, 5, null));
            var b = new SearchLibrary(new RunTarget(1, 6, null));
            a.Add(Item(1));
            a.Add(Item(1));
            a.Add(Item(2));
            b.Add(Item(1));
            foreach (var key in new[] { 0, 1 })
            {
                foreach (var recipient in new[] { 0, 1 })
                {
                    var draws = 0;
                    var winner = MissingContentSelector.Select([a, b], false, count =>
                    {
                        var first = draws++ == 0;
                        count.Should().Be(first || key == 0 ? 2 : 1);
                        return first ? key : recipient % count;
                    }).Single();
                    winner.Key.SharedId.Should().Be(key + 1);
                    winner.Recipients.Single().App.Ordinal.Should().Be(key == 0 ? recipient : 0);
                }
            }

            MissingContentSelector.Select([a, b], true, _ => 0).Single().Recipients.Should().Equal(a, b);
            b.Queue.Add(Item(1).Local);
            MissingContentSelector.Select([a, b], true, _ => 0).Single().Recipients.Should().Equal(a);
            a.Queue.Add(Item(1).Local);
            MissingContentSelector.Select([a, b], true, _ => 0).Single().Key.SharedId.Should().Be(2);
        }

        [Test]
        public void removes_blocked_groups_before_drawing_and_never_retries()
        {
            var app = new SearchLibrary(new RunTarget(0, 1, null));
            foreach (var id in Enumerable.Range(1, 101))
            {
                app.Add(Item(id));
                if (id <= 100)
                {
                    app.Queue.Add(Item(id).Local);
                }
            }

            var draws = 0;
            for (var run = 0; run < 2; run++)
            {
                var selected = MissingContentSelector.Select([app], true, n =>
                {
                    draws++;
                    n.Should().Be(1);
                    return 0;
                });
                selected.Single().Key.SharedId.Should().Be(101);
            }

            draws.Should().Be(2);
            app.Queue.Add(Item(101).Local);
            MissingContentSelector.Select([app], false, _ => throw new AssertionException("Empty pool")).Should().BeEmpty();
        }
    }
}
