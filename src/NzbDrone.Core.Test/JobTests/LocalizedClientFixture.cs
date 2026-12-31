using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    public partial class LocalizedRunnerFixture
    {
        [Test]
        public async Task audio_ownership_requires_a_bijection_with_the_queue()
        {
            var s = new LocalizedScenario();
            var row = s.Rows.Single();
            var second = row.Episode with { Id = 2, EpisodeNumber = 2 };
            s.Rows.Add(row with { Id = 2, EpisodeId = 2, Episode = second });
            var http = new Mock<IHttpClient>(MockBehavior.Strict);
            http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest r) => s.Respond(r));
            var client = new SonarrCleanupClient(http.Object, s.Settings);
            Task<PreviewFile[]> Read() => client.Preview(row.DownloadId, CancellationToken.None);
            var a = s.Candidate("/a.mkv");
            var b = s.Candidate("/b.mkv", 1);
            s.Candidates = [b, a];
            var files = await Read();
            files.Should().Equal(await Read());
            var rows = s.Rows.ToArray();
            SonarrCleanupClient.CoversEpisodes(rows, files).Should().BeTrue();
            foreach (var candidates in new object[][]
            {
                [], [a], [a, b, a], [a, s.Candidate("/a.mkv", 1)], [a, s.Candidate("/b.mkv")],
                [a, new { path = "/b.mkv", size = 1 }],
                [a, new { path = "/b.mkv", size = 1, row.DownloadId, episodes = new[] { second } }],
                [a, new { path = "/b.mkv", size = 1, row.DownloadId, series = new { id = row.SeriesId }, episodes = new[] { row.Episode, second } }],
                [a, new { path = "/b.mkv", size = 1, row.DownloadId, series = new { id = row.SeriesId }, episodes = new[] { second with { SeriesId = 1 } } }]
            })
            {
                s.Candidates = candidates;
                SonarrCleanupClient.CoversEpisodes(rows, await Read()).Should().BeFalse();
            }

            foreach (var changed in new[]
            {
                files[1] with { DownloadId = null }, files[1] with { EpisodeNumber = 1 },
                files[1] with { SeriesId = 3 }, files[1] with { SeasonNumber = 3 }, files[1] with { EpisodeId = 4 }
            })
            {
                SonarrCleanupClient.CoversEpisodes(rows, [files[0], changed]).Should().BeFalse();
            }

            s.Candidates = [new { path = "/b.mkv", size = 1, downloadId = "other" }];
            Assert.ThrowsAsync<ScanException>(Read);
        }

        [Test]
        public async Task reconciliation_requires_two_complete_verifier_reads()
        {
            var s = new LocalizedScenario();
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest r) => s.Respond(r));
            var verifier = new NzbDavVerifier(client.Object, s.Settings);
            var id = s.Rows[0].DownloadId;
            (await verifier.Absent(id, CancellationToken.None)).Should().BeFalse();
            s.History.Clear();
            s.Fault = "activeVerifier";
            (await verifier.Absent(id, CancellationToken.None)).Should().BeFalse();
            s.Fault = "truncated";
            Assert.ThrowsAsync<ScanException>(() => verifier.Absent(id, CancellationToken.None));
            s.Fault = null;
            (await verifier.Absent(id, CancellationToken.None)).Should().BeTrue();
            s.Requests.Should().OnlyContain(r => r.Url.Host == "dav" && r.Headers["X-Api-Key"] == "dav-secret");
            Assert.CatchAsync<System.OperationCanceledException>(() => verifier.Absent(id, new CancellationToken(true)));
        }

        [Test]
        public void denied_grab_read_is_sanitized_and_does_not_hide_the_match()
        {
            var s = new LocalizedScenario { Fault = "history403" };
            RunJob(s, unreadableFirst: true).Should().Be(JobState.Partial);
            var item = s.Report.Items.Single();
            item.Failure.Should().Be(new CleanupFailure("Sonarr GET /api/v3/history", "httpError", 403));
            item.Localized.Match.Should().Be("matched");
            s.Writes.Should().Be(0);
        }

        [TestCase("noGrab", "missingGrab")]
        [TestCase("extra", "missingGrab")]
        [TestCase("disabled", "disabledSearch")]
        [TestCase("interactive", "disabledSearch")]
        [TestCase("unknown", "disabledSearch")]
        [TestCase("truncated", "verificationFailed")]
        [TestCase("noCategory", "noCategory")]
        [TestCase("protected", "protectedLanguage")]
        [TestCase("malformed", "lookupFailed")]
        [TestCase("stale", "changed")]
        [TestCase("file", "changed")]
        [TestCase("active", "mixedTransfer")]
        public void safety_checks_keep_the_match(string fault, string reason)
        {
            var s = new LocalizedScenario { Fault = fault, Redownload = fault != "disabled" };
            s.Options = s.Options with { ConfirmEnabled = true };
            switch (fault)
            {
                case "noCategory": s.Options = s.Options with { RemovalMethod = "changeCategory" }; break;
                case "active": s.Rows.Add(s.Rows[0] with { Id = 2, Status = "downloading" }); break;
                case "protected": s.Rules = [LocalizedPreferenceFixture.Rule(3), LocalizedPreferenceFixture.Rule(34, true)]; break;
                case "malformed": s.Rules = [LocalizedPreferenceFixture.Rule(0)]; break;
                case "interactive": s.Source = "InteractiveSearch"; break;
                case "unknown": s.Source = null; break;
                case "stale": s.Before = r => s.Score++; break;
                case "file": s.Before = r => s.Leaves[1] = s.Rows[0].Title + "." + s.Requests.Count; break;
            }

            RunJob(s);
            s.Report.Matched.Should().Be(1);
            s.Report.Eligible.Should().Be(0);
            s.Report.Items.Single().Reason.Should().Be(reason);
            s.Writes.Should().Be(0);
        }

        [Test]
        public void all_grab_pages_are_checked_for_a_pack()
        {
            var s = new LocalizedScenario { Interactive = true, Fault = "split", Source = "InteractiveSearch", Score = 0, Rules = [LocalizedPreferenceFixture.Rule(3)] };
            var row = s.Rows[0] with { Title = "La.Vida.Moderna.de.Rocko.S02", OutputPath = "/data/La.Vida.Moderna.de.Rocko.S02" };
            s.History[0] = s.Rows[0] = row;
            s.Episodes.Add(row.Episode with { Id = 2, EpisodeNumber = 2 });
            s.Rows.Add(row with { Id = 2, EpisodeId = 2, Episode = s.Episodes.Last() });
            s.Leaves[1] = row.Title + "E01";
            s.Leaves[2] = row.Title + "E02";
            RunJob(s).Should().Be(JobState.Succeeded);
            s.Report.Eligible.Should().Be(1);
            s.Requests.Count(r => r.Url.FullUri.Contains("/history?downloadId=" + row.DownloadId + "&page=2")).Should().Be(2);
        }
    }
}
