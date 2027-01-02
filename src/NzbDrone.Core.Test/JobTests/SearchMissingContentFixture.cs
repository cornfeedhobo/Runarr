using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications.Radarr;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    public class SearchMissingContentFixture
    {
        private const string Empty = """{"page":1,"pageSize":100,"totalRecords":0,"records":[]}""";
        private const string Film = """{"id":17,"tmdbId":20,"title":"  Léon!  ","monitored":true,"isAvailable":true}""";
        private const string Accepted = """{"id":123}""";
        private readonly List<HttpRequest> _requests = new();
        private readonly Queue<(string Body, HttpStatusCode Status)> _answers = new();

        private static string Page(string rows, int total = 1, int page = 1, int size = 100) =>
            $$"""{"page":{{page}},"pageSize":{{size}},"totalRecords":{{total}},"records":[{{rows}}]}""";

        [SetUp]
        public void SetUp()
        {
            _requests.Clear();
            _answers.Clear();
        }

        private void Respond(string body, HttpStatusCode status = HttpStatusCode.OK) => _answers.Enqueue((body, status));

        private async Task<AppOutcome[]> Run(bool sonarr = false, int count = 1, bool changed = false)
        {
            var http = new Mock<IHttpClient>();
            http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest request) =>
            {
                _requests.Add(request);
                var (body, status) = _answers.Dequeue();
                return new HttpResponse(request, new HttpHeader(), new CookieCollection(), body, statusCode: status);
            });
            var job = new Job { SearchScope = Job.DefaultScope, ConcurrentSearches = true };
            var apps = Enumerable.Range(0, count).Select(i => new RunTarget(i, i + 1, sonarr ?
                new SonarrSettings { ApiKey = "key", BaseUrl = $"http://localhost/{i}" } :
                new RadarrSettings { ApiKey = "key", BaseUrl = $"http://localhost/{i}" })).ToList();
            var handler = new SearchMissingContent(new ArrSearchClient(http.Object));
            var results = new List<AppOutcome>();
            await foreach (var result in handler.Execute(job, apps, _ => !changed, CancellationToken.None))
            {
                results.Add(result);
            }

            _answers.Should().BeEmpty();
            return results.OrderBy(r => r.Ordinal).ToArray();
        }

        [Test]
        public async Task season_submissions_overlap_and_use_each_local_id()
        {
            var http = new Mock<IHttpClient>();
            var posts = new List<string>();
            var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).Returns(async (HttpRequest request) =>
            {
                var body = request.Url.FullUri.EndsWith("/series") ? Series(9, id: request.Url.FullUri.Contains("/1/") ? 41 : 42) : Empty;
                if (request.Method == HttpMethod.Post)
                {
                    posts.Add(request.GetContent());
                    if (posts.Count == 1)
                    {
                        await second.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    }
                    else
                    {
                        second.SetResult();
                    }

                    body = Accepted;
                }

                return new HttpResponse(request, new HttpHeader(), new CookieCollection(), body);
            });
            var apps = new[] { 1, 2 }.Select(i => new RunTarget(i - 1, i, new SonarrSettings { ApiKey = "key", BaseUrl = $"http://localhost/{i}" })).ToList();
            var handler = new SearchMissingContent(new ArrSearchClient(http.Object));
            var job = new Job { SearchScope = Job.DefaultScope, ConcurrentSearches = true };
            await foreach (var result in handler.Execute(job, apps, _ => true, CancellationToken.None))
            {
                result.Evidence.Search.Outcome.Should().Be("submitted");
            }

            posts.Should().Equal("""{"name":"SeasonSearch","seriesId":41,"seasonNumber":2}""", """{"name":"SeasonSearch","seriesId":42,"seasonNumber":2}""");
        }

        private static string Series(int files = 0, int episodes = 10, int number = 2, bool monitored = true, bool season = true, int id = 31) =>
            JsonSerializer.Serialize(new[]
            {
                new
                {
                    id, tvdbId = 81, monitored, title = "/unsafe",
                    seasons = new[]
                    {
                        new { seasonNumber = number, monitored = season, statistics = new { episodeCount = episodes, episodeFileCount = files, totalEpisodeCount = 10 } }
                    }
                }
            });

        [TestCase(0, 0, true, true)]
        [TestCase(4, 4, true, true)]
        [TestCase(10, 10, true, true)]
        [TestCase(0, 10, false, true)]
        [TestCase(9, 10, true, false)]
        public async Task excludes_complete_and_unmonitored_seasons(int files, int episodes, bool series, bool season)
        {
            Respond(Series(files, episodes, monitored: series, season: season));
            Respond(Empty);
            (await Run(sonarr: true)).Single().Evidence.Search.Outcome.Should().Be("noMissing");
            _requests.Should().HaveCount(2);
        }

        [TestCase("""{"id":1,"seriesId":31,"seasonNumber":0}""", false)]
        [TestCase("""{"id":1,"episode":{"seriesId":31,"seasonNumber":0}}""", false)]
        [TestCase("""{"id":1,"seriesId":31,"seasonNumber":0,"episode":{"seriesId":31,"seasonNumber":0}}""", false)]
        [TestCase("""{"id":1,"seriesId":31}""", true)]
        [TestCase("""{"id":1,"seriesId":31,"seasonNumber":1,"episode":{"seriesId":31,"seasonNumber":0}}""", true)]
        [TestCase("""{"id":1,"seriesId":31,"seasonNumber":0,"episode":{"seriesId":32,"seasonNumber":1}}""", true)]
        public async Task episode_or_pack_blocks_local_season_only(string queue, bool partial)
        {
            Respond(Series(9, number: 0));
            Respond(Page(queue));
            Respond(Series(number: 0, id: 42));
            Respond(Empty);
            Respond(Accepted);
            var results = await Run(true, 2);
            results[0].Evidence.Search.Outcome.Should().Be("queued");
            results[0].State.Should().Be(partial ? JobState.Partial : JobState.Succeeded);
            results[1].Evidence.Search.Target.Title.Should().Be("TVDB 81");
            _requests[1].Url.FullUri.Should().Contain("includeEpisode=true");
            _requests.Single(r => r.Method == HttpMethod.Post).GetContent().Should().Be("""{"name":"SeasonSearch","seriesId":42,"seasonNumber":0}""");
        }

        [Test]
        public async Task conflict_blocks_both_seasons_and_keeps_unrelated_work()
        {
            var show = System.Text.Json.Nodes.JsonNode.Parse(Series(9))[0];
            var seasons = show["seasons"].AsArray();
            foreach (var number in new[] { 3, 4 })
            {
                var copy = seasons[0].DeepClone();
                copy["seasonNumber"] = number;
                seasons.Add(copy);
            }

            Respond("[" + show.ToJsonString() + "]");
            Respond(Page("""{"id":1,"seriesId":31,"seasonNumber":2,"episode":{"seriesId":31,"seasonNumber":3}},{"id":2}""", 2));
            Respond(Accepted);
            var result = (await Run(true)).Single();
            result.State.Should().Be(JobState.Partial);
            result.Evidence.Search.Target.SeasonNumber.Should().Be(4);
            result.Evidence.Reason.Should().Be("incompleteCoverage");
        }

        [TestCase("paused")]
        [TestCase("failed")]
        [TestCase("downloading")]
        [TestCase("completed")]
        [TestCase("stalled")]
        public async Task later_queue_page_excludes_only_the_local_copy(string status)
        {
            Respond(Page(Film));
            Respond(Page("""{"id":1,"movieId":8}""", 2, 1, 1));
            Respond(Page($$"""{"id":2,"movieId":17,"status":"{{status}}"}""", 2, 2, 1));
            Respond(Page(Film.Replace("17", "27")));
            Respond(Empty);
            Respond(Accepted, HttpStatusCode.Created);
            var results = await Run(count: 2);
            results[0].Evidence.Search.Outcome.Should().Be("queued");
            results[1].Evidence.Search.Outcome.Should().Be("submitted");
            results[1].Evidence.Search.Target.Title.Should().Be("Léon!");
            var post = _requests.Single(r => r.Method == HttpMethod.Post);
            post.Url.FullUri.Should().Be("http://localhost/1/api/v3/command");
            post.GetContent().Should().Be("""{"name":"MoviesSearch","movieIds":[27]}""");
            _requests.Should().OnlyContain(r => !r.AllowAutoRedirect && r.SuppressTrace && !r.LogHttpError);
        }

        [Test]
        public async Task respects_provider_eligibility_and_current_files()
        {
            Respond(Page(Film.Replace("true", "false") + "," + Film.Replace("Available\":true", "Available\":false"), 3, 1, 2));
            Respond(Page(Film.Replace("\"id\"", "\"movieFileId\":4,\"id\""), 3, 2, 2));
            Respond(Empty);
            (await Run()).Single().Evidence.Search.Outcome.Should().Be("noMissing");
            _requests[1].Url.FullUri.Should().Contain("page=2&pageSize=2");
            _requests.Should().OnlyContain(r => r.Method == HttpMethod.Get);
        }

        [TestCase(200, "{}", "unconfirmed")]
        [TestCase(201, Accepted, "submitted")]
        [TestCase(200, Accepted, "submitted")]
        [TestCase(403, "denied", "failed")]
        [TestCase(429, "later", "failed")]
        [TestCase(500, "private", "unconfirmed")]
        [TestCase(408, "timeout", "unconfirmed")]
        [TestCase(302, "redirect", "unconfirmed")]
        public async Task never_retries_a_submission(int status, string body, string outcome)
        {
            Respond(Page(Film));
            Respond(Empty);
            Respond(body, (HttpStatusCode)status);
            (await Run()).Single().Evidence.Search.Outcome.Should().Be(outcome);
            _requests.Should().HaveCount(3);
        }

        [TestCase("  ")]
        [TestCase("/private/path")]
        [TestCase("C:\\media\\file")]
        [TestCase("text\nsecret")]
        public async Task sanitizes_title_and_keeps_coverage_warning(string title)
        {
            Respond(Page(Film.Replace("\"  Léon!  \"", JsonSerializer.Serialize(title)) + ",{}", 2));
            Respond(Empty);
            Respond(Accepted);
            var result = (await Run()).Single();
            result.State.Should().Be(JobState.Partial);
            result.Evidence.Search.Target.Title.Should().Be("TMDB 20");
            result.Evidence.Reason.Should().Be("incompleteCoverage");
        }

        [Test]
        public async Task queue_failure_is_local_and_an_unchanged_item_can_win_again()
        {
            Respond(Page(Film));
            Respond("secret", HttpStatusCode.Unauthorized);
            Respond(Page(Film));
            Respond(Empty);
            Respond(Accepted);
            var results = await Run(count: 2);
            results[0].Evidence.Reason.Should().Be("credentialsRejected");
            results[1].Evidence.Search.Outcome.Should().Be("submitted");
            Respond(Page(Film));
            Respond(Empty);
            Respond(Accepted);
            (await Run()).Single().Evidence.Search.Outcome.Should().Be("submitted");
            _requests.Count(r => r.Method == HttpMethod.Post).Should().Be(2);
        }

        [Test]
        public async Task incomplete_library_and_queue_fail_closed()
        {
            Respond(Page(Film, 2, 1, 1));
            Respond(Page(Film, 3, 2, 1));
            Respond(Page(Film));
            Respond(Page("", 1));
            var results = await Run(count: 2);
            results.Select(r => r.Evidence.Reason).Should().Equal("incompleteLibrary", "incompleteQueue");
            results.Should().OnlyContain(r => r.State == JobState.Failed);
            _requests.Should().OnlyContain(r => r.Method == HttpMethod.Get);
        }

        [Test]
        public async Task changed_destination_and_conflicting_local_ids_prevent_delivery()
        {
            Respond(Page(Film));
            Respond(Empty);
            (await Run(changed: true)).Single().Evidence.Reason.Should().Be("targetChanged");
            Respond(Page(Film + "," + Film.Replace("17", "18"), 2));
            Respond(Empty);
            (await Run()).Single().Evidence.Reason.Should().Be("incompleteCoverage");
            _requests.Should().OnlyContain(r => r.Method == HttpMethod.Get);
        }
    }
}
