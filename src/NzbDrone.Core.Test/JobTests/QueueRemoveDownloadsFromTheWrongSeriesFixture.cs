using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Test.JobTests
{
    public class QueueRemoveDownloadsFromTheWrongSeriesFixture : CleanupFixture
    {
        protected override IAppJobHandler BuildHandler(Scenario scenario) => CreateHandler(scenario);

        [TestCase(false)]
        [TestCase(true)]
        public void retain_all_33_controls(bool scheduled)
        {
            var scenario = new Scenario();
            for (var i = 1; i <= 29; i++)
            {
                scenario.Add(75729, 1, i, "Rocko " + i, $"La.Vida.Moderna.de.Rocko.S01E{i:00}.Segmento.-.Otro.480p.WEB-DL");
            }

            var number = 13;
            foreach (var title in new[] { "Jupiter Jazz (2)", "Bohemian Rhapsody", "My Funny Valentine", "Black Dog Serenade" })
            {
                scenario.Add(76885, 1, number, "Other " + number, $"Kauboi.bibappu.S01E{number}.{title}.1080p.WEB-DL");
                scenario.Episodes.Add(new SonarrEpisode(number + 100, 76885, 1, number + 10, $"Session #{number}: {title}"));
                number++;
            }

            var keep = scenario.Rows.Skip(2).ToArray();
            RunJob(scenario, scheduled).Should().Be(JobState.Succeeded);
            scenario.Report.Kept.Should().Be(33);
            scenario.Report.Removed.Should().Be(2);
            scenario.Report.Items[0].Alternative.TvdbId.Should().Be(77526);
            scenario.Report.Items[1].Episodes[0].IntendedTitle.Should().Be("The Big Sleep");
            scenario.Rows.Should().Equal(keep);
            scenario.History.Should().Equal(keep);
            scenario.Writes.Should().Be(2);
            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Writes.Should().Be(2);
            scenario.Requests.Count(r => r.Url.Host == "api.tvmaze.com" && r.Url.FullUri.Contains("Rocko")).Should().BeLessThanOrEqualTo(2);
        }

        [TestCase("complete", 1)]
        [TestCase("mixed", 0)]
        [TestCase("missing", 0)]
        [TestCase("client", 0)]
        [TestCase("active", 0)]
        [TestCase("overlap", 0)]
        [TestCase("changed", 0)]
        public void pack_across_pages(string mode, int writes)
        {
            var scenario = new Scenario();
            var pack = scenario.Rows[0] with { Title = "Star.Trek.S02.1080p", OutputPath = "/data/downloads/Star.Trek.S02.1080p" };
            scenario.Rows.Clear();
            scenario.Rows.Add(pack);
            scenario.History.Clear();
            scenario.History.Add(pack);
            for (var i = 2; i <= 10; i++)
            {
                scenario.Rows.Add(pack with { Id = i, DownloadId = null, Status = "paused", TrackedDownloadState = "downloading", OutputPath = mode == "overlap" ? pack.OutputPath + "/extra" : null });
            }

            var episode = new SonarrEpisode(11, pack.SeriesId, 2, 12, "The Royale");
            scenario.Episodes.Add(episode);
            var second = pack with { Id = 11, EpisodeId = 11, Episode = episode };
            scenario.Rows.Add(mode switch
            {
                "client" => second with { DownloadClient = "other" },
                "active" => second with { Status = "downloading" },
                _ => second
            });
            scenario.Leaves[1] = "Star Trek S02E11 Fridays Child 1080p";
            scenario.Leaves[11] = mode == "missing" ? "unknown" :
                mode == "mixed" ? "Star Trek S02E12 The Royale 1080p" : "Star Trek S02E12 The Deadly Years 1080p";
            if (mode == "changed")
            {
                scenario.Before = r =>
                {
                    if (r.Url.Host == "api.tvmaze.com")
                    {
                        scenario.Leaves[11] = "replacement";
                    }
                };
            }

            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Writes.Should().Be(writes);
        }

        private QueueRemoveDownloadsFromTheWrongSeries CreateHandler(Scenario scenario)
        {
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest r) => scenario.Respond(r));
            return new QueueRemoveDownloadsFromTheWrongSeries(client.Object, Mocker.Resolve<PendingCleanupRepository>());
        }

        [TestCase("id")]
        [TestCase("size")]
        [TestCase("target")]
        [TestCase("status")]
        [TestCase("output")]
        [TestCase("settings")]
        public async Task changes_before_dispatch_are_skipped(string change)
        {
            var scenario = new Scenario();
            var ready = true;
            scenario.Before = r =>
            {
                if (r.Url.Host == "dav")
                {
                    ready = false;
                    for (var i = 0; i < scenario.Rows.Count; i++)
                    {
                        var row = scenario.Rows[i];
                        scenario.Rows[i] = change switch
                        {
                            "id" => row with { Id = row.Id + 10 },
                            "size" => row with { Size = 2 },
                            "target" => row with { SeriesId = 1 },
                            "status" => row with { TrackedDownloadState = "importing" },
                            "output" => row with { OutputPath = "/changed" },
                            _ => row
                        };
                    }
                }
            };
            await CreateHandler(scenario).Execute(scenario.Settings, new AppEvidence(), new AppJobContext([], () => change != "settings" || ready, scenario.Options), CancellationToken.None);
            scenario.Writes.Should().Be(0);
        }

        [Test]
        public async Task overlapping_jobs_recheck_and_cancel_without_replay()
        {
            var scenario = new Scenario();
            var second = new Scenario();
            var first = CreateHandler(scenario);
            var next = CreateHandler(second);
            using var cancel = new CancellationTokenSource();
            Task overlapping = null;
            scenario.Before = r =>
            {
                if (r.Method == HttpMethod.Delete && overlapping == null)
                {
                    overlapping = next.Execute(second.Settings, new AppEvidence(), new AppJobContext([], () => true, second.Options), cancel.Token);
                    cancel.Cancel();
                }
            };
            await first.Execute(scenario.Settings, new AppEvidence(), new AppJobContext([], () => true, scenario.Options), CancellationToken.None);
            Assert.CatchAsync<OperationCanceledException>(async () => await overlapping);
            second.Writes.Should().Be(0);
            scenario.Writes.Should().Be(2);
        }

        [Test]
        public async Task uncertain_write_is_not_repeated_by_another_target_in_the_run()
        {
            var scenario = new Scenario { LoseReply = true, KeepHistory = true };
            var original = scenario.Rows.ToArray();
            var handler = CreateHandler(scenario);
            var context = new AppJobContext([], () => true, scenario.Options);
            var result = new AppEvidence();
            await handler.Execute(scenario.Settings, result, context, CancellationToken.None);
            result.Cleanup.Unconfirmed.Should().Be(2);
            scenario.Rows.AddRange(original);
            await handler.Execute(scenario.Settings, new AppEvidence(), context, CancellationToken.None);
            scenario.Writes.Should().Be(2);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void preview_by_default_never_writes(bool scheduled)
        {
            var scenario = new Scenario { Options = scheduled ? null : new CleanupOptions("ignore", "blocklistAndSearch") };
            RunJob(scenario, scheduled).Should().Be(JobState.Succeeded);
            scenario.Report.Options.ConfirmEnabled.Should().BeFalse();
            scenario.Report.Items.Should().OnlyContain(i => i.Reason == "preview" && i.Alternative != null && i.Sonarr == "notAttempted");
            scenario.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get);
            scenario.Rows.Should().HaveCount(2);
            scenario.History.Should().HaveCount(2);
        }

        [Test]
        public void disabling_confirmation_before_dispatch_prevents_writes()
        {
            var scenario = new Scenario();
            scenario.Before = request =>
            {
                if (request.Url.Host == "dav")
                {
                    scenario.Before = null;
                    var job = Subject.All().Single();
                    job.CleanupOptions = job.CleanupOptions with { ConfirmEnabled = false };
                    Subject.TrySave(job).Should().BeTrue();
                }
            };

            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Report.Items.Should().OnlyContain(i => i.Reason == "changed");
            scenario.Writes.Should().Be(0);
            Subject.All().Single().CleanupOptions.ConfirmEnabled.Should().BeFalse();
        }

        [Test]
        public void category_change_without_support_never_falls_back_to_deletion()
        {
            var scenario = new Scenario { Options = new CleanupOptions("changeCategory", "blocklistOnly", true) };
            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Report.Items.Should().OnlyContain(i => i.Reason == "noCategory");
            scenario.Writes.Should().Be(0);
        }

        [Test]
        public void apply_selected_actions(
            [Values("removeFromClient", "changeCategory", "ignore")] string removal,
            [Values("doNotBlocklist", "blocklistOnly", "blocklistAndSearch")] string blocklist)
        {
            var scenario = new Scenario { Options = new CleanupOptions(removal, blocklist, true) };
            scenario.Rows[0] = scenario.Rows[0] with { DownloadClientHasPostImportCategory = true };
            scenario.Rows.RemoveAt(1);
            RunJob(scenario, scheduled: true).Should().Be(JobState.Succeeded);
            scenario.Report.Options.Should().Be(scenario.Options);
            var delete = scenario.Requests.Single(r => r.Method == HttpMethod.Delete);
            var flags = System.Web.HttpUtility.ParseQueryString(new Uri(delete.Url.FullUri).Query);
            bool.Parse(flags["removeFromClient"]).Should().Be(removal == "removeFromClient");
            bool.Parse(flags["changeCategory"]).Should().Be(removal == "changeCategory");
            bool.Parse(flags["blocklist"]).Should().Be(blocklist != "doNotBlocklist");
            bool.Parse(flags["skipRedownload"]).Should().Be(blocklist != "blocklistAndSearch");
            scenario.History.Should().HaveCount(removal == "removeFromClient" ? 1 : 2);
            scenario.Report.Items.Single().Outcome.Should().Be(removal == "removeFromClient" ? "removed" : "cleared");
        }

        [Test]
        public void outstanding_cleanup_blocks_another_handler()
        {
            var scenario = new Scenario();
            var row = scenario.Rows[0];
            Mocker.Resolve<PendingCleanupRepository>().Acquire(PendingCleanup.Create(scenario.Settings, row.DownloadClient, row.DownloadId, 1, 99, "removeFromClient")).Should().BeTrue();
            RunJob(scenario).Should().Be(JobState.Partial);
            scenario.Report.Items.First().Reason.Should().Be("pending");
            scenario.Writes.Should().Be(1);
        }

        [Test]
        public void unreadable_second_page_does_not_block_the_next_app()
        {
            var scenario = new Scenario();
            scenario.Settings.NzbDavClientName = "another";
            RunJob(scenario, unreadableFirst: true).Should().Be(JobState.Partial);
            scenario.Requests.Where(r => r.Url.Host == "broken").Should().HaveCount(2).And.OnlyContain(r => r.Method == HttpMethod.Get);
            scenario.Writes.Should().Be(2);
            scenario.Report.Unconfirmed.Should().Be(2);
            scenario.Report.Items.Should().OnlyContain(i => i.Sonarr == "removed" && i.Downloader == "unknown");
        }

        [TestCase("conflict", 2, "unconfirmed", "removed", "removed")]
        [TestCase("rejected", 2, "failed", "rejected", "present")]
        [TestCase("unbound", 2, "unconfirmed", "removed", "unknown")]
        [TestCase("queue", 1, "unconfirmed", "unknown", "removed")]
        [TestCase("present", 2, "failed", "removed", "present")]
        public void preserve_independent_observations(string fault, int writes, string outcome, string sonarr, string downloader)
        {
            var scenario = new Scenario { Fault = fault, KeepHistory = fault == "present" };
            if (fault == "unbound")
            {
                scenario.Settings.NzbDavClientName = "another";
            }

            RunJob(scenario).Should().Be(JobState.Partial);
            scenario.Writes.Should().Be(writes);
            var first = scenario.Report.Items[0];
            if (fault == "rejected")
            {
                first.Failure.Should().Be(new CleanupFailure("Sonarr DELETE /api/v3/queue/{id}", "httpError", 400));
            }

            if (fault == "queue")
            {
                scenario.Report.Failure.Should().Be(new CleanupFailure("Sonarr GET /api/v3/queue", "httpError", 401));
                scenario.Report.Attempted.Should().Be(1);
                scenario.Report.Unevaluated.Should().Be(1);
            }

            first.Outcome.Should().Be(outcome);
            first.Sonarr.Should().Be(sonarr);
            first.Downloader.Should().Be(downloader);
            first.Alternative.Title.Should().Be("Star Trek");
            scenario.Report.Items.Should().HaveCount(2);
            JsonSerializer.Serialize(scenario.Report).Should().NotContain("secret").And.NotContain("/data").And.NotContain("private payload");
        }

        [Test]
        public void unsafe_display_values_are_replaced()
        {
            var scenario = new Scenario();
            scenario.Rows[0] = scenario.Rows[0] with { Title = "sonarr-secret", DownloadClient = "/private", DownloadId = "http://dav" };
            RunJob(scenario).Should().Be(JobState.Succeeded);
            var item = scenario.Report.Items[0];
            item.Title.Should().Be("1");
            item.Reference.Should().Be("1");
            item.Client.Should().Be("1");
            scenario.Writes.Should().Be(1);
        }

        [Test]
        public void exact_alias_requires_complete_intended_episode_evidence()
        {
            var scenario = new Scenario { Fault = "alias" };
            var row = scenario.Rows[1];
            scenario.Rows[1] = row with { Episode = row.Episode with { Title = "TBA" } };
            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Writes.Should().Be(1);
            scenario.Report.Items[0].Alternative.Title.Should().Be("Other name");
            scenario.Report.Items[1].Reason.Should().Be("incompleteEvidence");
        }

        [TestCase(null)]
        [TestCase("root403")]
        public void local_roots_never_replace_sonarr_protection(string fault)
        {
            var scenario = new Scenario { Fault = fault };
            var row = scenario.Rows[0];
            scenario.Rows.Clear();
            scenario.Rows.Add(row with { OutputPath = "/tv/" + row.Title });
            var settings = JsonSerializer.Serialize(scenario.Settings);
            var repository = Mocker.Resolve<RootFolderRepository>();

            string[] Check()
            {
                scenario.Requests.Clear();
                RunJob(scenario);
                scenario.Writes.Should().Be(0);
                JsonSerializer.Serialize(scenario.Settings).Should().Be(settings);
                if (fault == null)
                {
                    scenario.Report.Items.Single().Reason.Should().Be("unsafeOutput");
                }
                else
                {
                    scenario.Report.Failure.Should().Be(new CleanupFailure("Sonarr GET /api/v3/rootfolder", "httpError", 403));
                }

                return scenario.Requests.Select(r => r.Url.FullUri).ToArray();
            }

            var before = Check();
            var id = repository.TryAdd("/tv", "/tv").Value;
            Check().Should().Equal(before);
            repository.Remove(id).Removed.Should().BeTrue();
            Check().Should().Equal(before);
        }

        [TestCase(35)]
        [TestCase(23)]
        public void report_one_root_folder_failure_before_any_evaluation(int count)
        {
            var scenario = new Scenario { Fault = "root403", Options = new CleanupOptions() };
            while (scenario.Rows.Count < count)
            {
                scenario.Add(71470, 1, scenario.Rows.Count, "Title", "Show.S01E01.Example");
            }

            RunJob(scenario).Should().Be(JobState.Failed);
            scenario.Report.Failure.Should().Be(new CleanupFailure("Sonarr GET /api/v3/rootfolder", "httpError", 403));
            scenario.Report.Items.Should().HaveCount(count);
            scenario.Report.Unevaluated.Should().Be(count);
            scenario.Report.Evaluated.Should().Be(0);
            scenario.Report.Attempted.Should().Be(0);
            scenario.Report.Failed.Should().Be(0);
            scenario.Requests.Count(r => r.Url.FullUri.EndsWith("/rootfolder", StringComparison.Ordinal)).Should().Be(1);
            scenario.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get && r.Url.Host == "sonarr");
            JsonSerializer.Serialize(scenario.Report).Should().NotContain("secret").And.NotContain("private payload").And.NotContain("/base/");
        }

        [Test]
        public void episode_failure_is_local_to_the_transfer()
        {
            var scenario = new Scenario { Fault = "episode403" };
            RunJob(scenario).Should().Be(JobState.Partial);
            scenario.Report.Failure.Should().BeNull();
            scenario.Report.Items[0].Failure.Should().Be(new CleanupFailure("Sonarr GET /api/v3/episode", "httpError", 403));
            scenario.Report.Evaluated.Should().Be(1);
            scenario.Report.Attempted.Should().Be(1);
            scenario.Report.Removed.Should().Be(1);
        }

        [TestCase("limited")]
        [TestCase("broken")]
        [TestCase("truncated")]
        [TestCase("unavailable")]
        public void required_lookup_failure_preserves_downloads(string fault)
        {
            var scenario = new Scenario { Fault = fault };
            scenario.Before = r =>
            {
                if (fault == "unavailable" && r.Url.Host == "dav")
                {
                    throw new TimeoutException();
                }
            };
            RunJob(scenario).Should().Be(JobState.Partial);
            scenario.Writes.Should().Be(0);
            var failure = scenario.Report.Items[0].Failure;
            failure.Endpoint.Should().Be(fault is "limited" or "broken" ? "TVmaze GET /search/shows" : "NZBdav GET /api (history)");
            failure.Reason.Should().Be(fault switch
            {
                "limited" => "httpError",
                "unavailable" => "timeout",
                _ => "invalidResponse"
            });
            if (fault == "limited")
            {
                failure.StatusCode.Should().Be(429);
                scenario.Requests.Count(r => r.Url.Host == "api.tvmaze.com").Should().Be(1);
            }
        }

        [Test]
        public void contradictory_verifier_keeps_transfer()
        {
            var scenario = new Scenario();
            scenario.History[0] = scenario.History[0] with { Size = 191 };
            scenario.History[1] = scenario.History[1] with { DownloadId = Guid.NewGuid().ToString() };
            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Writes.Should().Be(0);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void remove_only_confirmed_transfers(bool scheduled)
        {
            var scenario = new Scenario();
            RunJob(scenario, scheduled).Should().Be(JobState.Succeeded);
            scenario.Writes.Should().Be(2);
            scenario.Rows.Should().BeEmpty();
            scenario.History.Should().BeEmpty();
            RunJob(scenario).Should().Be(JobState.Succeeded);
            scenario.Writes.Should().Be(2);
            foreach (var request in scenario.Requests)
            {
                request.AllowAutoRedirect.Should().BeFalse();
                request.SuppressTrace.Should().BeTrue();
                request.Url.FullUri.Should().NotContain("secret");
                if (request.Url.Host == "api.tvmaze.com")
                {
                    request.Headers.ContainsKey("X-Api-Key").Should().BeFalse();
                    request.Url.FullUri.Should().NotContain("1080p");
                    request.RateLimit.Should().Be(TimeSpan.FromSeconds(0.55));
                }
                else
                {
                    request.Headers["X-Api-Key"].Should().Be(request.Url.Host == "dav" ? "dav-secret" : "sonarr-secret");
                }

                if (request.Method != HttpMethod.Get)
                {
                    request.Method.Should().Be(HttpMethod.Delete);
                    request.Url.Host.Should().Be("sonarr");
                }
            }
        }
    }
}
