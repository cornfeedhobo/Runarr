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
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class WrongSeriesRunnerFixture : DbTest<JobRepository, Job>
    {
        private sealed class Scenario
        {
            public SonarrSettings Settings { get; } = new()
            {
                BaseUrl = "https://sonarr/base", ApiKey = "sonarr-secret", NzbDavClientName = "nzbdav",
                NzbDavBaseUrl = "https://dav/dl", NzbDavApiKey = "dav-secret"
            };

            public List<BlockedRow> Rows { get; } = new();
            public List<BlockedRow> History { get; } = new();
            public List<HttpRequest> Requests { get; } = new();
            public List<SonarrEpisode> Episodes { get; } = new();
            public Dictionary<int, string> Names { get; } = new()
            {
                [71470] = "Star Trek: The Next Generation", [83294] = "Total Drama", [433558] = "Total Drama Island (2023)",
                [75729] = "Rocko's Modern Life", [76885] = "Cowboy Bebop"
            };

            public Dictionary<int, string> Leaves { get; } = new();
            public Action<HttpRequest> Before { get; set; }
            public CleanupOptions Options { get; set; } = new(ConfirmEnabled: true);
            public string Fault { get; set; }
            public CleanupEvidence Report { get; set; }
            public bool LoseReply { get; set; }
            public bool KeepHistory { get; set; }
            public int Writes => Requests.Count(r => r.Method == HttpMethod.Delete);

            public Scenario()
            {
                Add(71470, 2, 11, "Contagion", "Star.Trek.S02E11.Fridays.Child.1080p.AMZN.WEB-DL");
                Add(83294, 1, 3, "The Big Sleep", "Total.Drama.Island.S01E03.Drown.Town.Abbey.1080p.AUBC.WEB-DL");
                Episodes.Add(new SonarrEpisode(300, 433558, 1, 3, "Drown Town Abbey"));
            }

            public void Add(int series, int season, int number, string expected, string name)
            {
                var id = Rows.Count + 1;
                var episode = new SonarrEpisode(id, series, season, number, expected);
                Episodes.Add(episode);
                var row = new BlockedRow(id, "nzbdav", Guid.NewGuid().ToString(), name, "/data/downloads/" + name, 900000, series, id, season, "completed", "importBlocked", episode, "tv");
                Rows.Add(row);
                History.Add(row);
            }

            public HttpResponse Respond(HttpRequest request)
            {
                Requests.Add(request);
                Before?.Invoke(request);
                var uri = new Uri(request.Url.FullUri);
                var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
                HttpResponse Reply(object body, HttpStatusCode status = HttpStatusCode.OK) =>
                    new(request, new HttpHeader(), new CookieCollection(), JsonSerializer.Serialize(body, JsonSerializerOptions.Web), statusCode: status);

                if (Fault == "root403" && uri.AbsolutePath == "/base/api/v3/rootfolder")
                {
                    return Reply("private payload", HttpStatusCode.Forbidden);
                }

                if (Fault == "episode403" && uri.AbsolutePath == "/base/api/v3/episode" && query["seriesId"] == "71470")
                {
                    return Reply("private payload", HttpStatusCode.Forbidden);
                }

                if (uri.Host == "broken")
                {
                    return query["page"] == "1"
                        ? Reply(new { page = 1, pageSize = 1, totalRecords = 2, records = Rows.Take(1) })
                        : Reply(null, HttpStatusCode.Unauthorized);
                }

                if (Fault == "rejected" && request.Method == HttpMethod.Delete)
                {
                    return Reply("private payload", HttpStatusCode.BadRequest);
                }

                if (Fault == "queue" && uri.AbsolutePath.EndsWith("/queue", StringComparison.Ordinal) && Writes > 0)
                {
                    return Reply(null, HttpStatusCode.Unauthorized);
                }

                if (Fault == "limited" && request.Url.Host == "api.tvmaze.com")
                {
                    return Reply(null, HttpStatusCode.TooManyRequests);
                }

                if (Fault == "broken" && uri.AbsolutePath == "/search/shows")
                {
                    return Reply(new[] { new { show = new { } } });
                }

                if (Fault == "truncated" && request.Url.Host == "dav")
                {
                    return Reply(new { history = new { slots = Array.Empty<object>(), noofslots = 1 } });
                }

                if (request.Method == HttpMethod.Delete)
                {
                    var target = Rows.Single(r => uri.AbsolutePath == "/base/api/v3/queue/" + r.Id);
                    Rows.RemoveAll(r => r.DownloadId == target.DownloadId);
                    if (!KeepHistory && query["removeFromClient"] == "true")
                    {
                        History.RemoveAll(r => r.DownloadId == target.DownloadId);
                    }

                    return LoseReply ? throw new TimeoutException() : Reply(null, Fault == "conflict" ? HttpStatusCode.NotFound : HttpStatusCode.NoContent);
                }

                switch (uri.AbsolutePath)
                {
                    case "/base/api/v3/queue":
                        var page = int.Parse(query["page"]);
                        return Reply(new { page, pageSize = 10, totalRecords = Rows.Count, records = Rows.Skip(10 * (page - 1)).Take(10) });
                    case "/base/api/v3/series":
                        return Reply(Names.Select(n => new CleanupSeries(n.Key, n.Key, n.Value, "/tv/" + n.Key, [])));
                    case "/base/api/v3/rootfolder":
                        return Reply(new[] { new { path = "/tv" } });
                    case "/base/api/v3/episode":
                        return Reply(Episodes.Where(e => e.SeriesId.ToString() == query["seriesId"]));
                    case "/base/api/v3/manualimport":
                        return Reply(Rows.Where(r => r.DownloadId == query["downloadId"]).Select(r =>
                            new PreviewFile(r.DownloadId, r.OutputPath + "/" + Leaves.GetValueOrDefault(r.Id, r.Title.Replace('.', ' ')) + ".mkv.strm", 191)));
                    case "/search/shows" when Fault == "alias" && query["q"] == "Star Trek":
                        return Reply(new[] { new { show = new { id = 490, name = "Other name", externals = new { thetvdb = 77526 } } } });
                    case "/shows/490/akas":
                        return Reply(new[] { new { name = "Star Trek" } });
                    case "/search/shows":
                        return query["q"] switch
                        {
                            "Star Trek" => Reply(new[] { new { show = new { id = 490, name = "Star Trek", externals = new { thetvdb = 77526 } } } }),
                            "Total Drama Island" => Reply(new[] { new { show = new { id = 68076, name = "Total Drama Island", externals = new { thetvdb = 433558 } } } }),
                            _ => Reply(Array.Empty<object>())
                        };
                    case "/shows/490/episodes":
                        return Reply(new[] { new { season = 2, number = 11, name = "Friday's Child" }, new { season = 2, number = 12, name = "The Deadly Years" } });
                    case "/shows/68076/episodes":
                        return Reply(new[] { new { season = 1, number = 3, name = "Drown Town Abbey" } });
                    case "/dl/api" when query["mode"] == "history":
                        var slots = History.Where(r => r.DownloadId == query["nzo_ids"]).Select(r => new { nzo_id = r.DownloadId, name = r.Title, status = "Completed", bytes = r.Size, category = r.Category }).ToArray();
                        return Reply(new { history = new { slots, noofslots = slots.Length } });
                    case "/dl/api" when query["mode"] == "queue":
                        return Reply(new { queue = new { slots = Array.Empty<object>(), noofslots = 0 } });
                    default:
                        throw new InvalidOperationException();
                }
            }
        }

        private JobState RunJob(Scenario scenario, bool scheduled = false, bool unreadableFirst = false)
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            apps.Setup(a => a.Find(1)).Returns(new ApplicationDefinition { Id = 1, Name = "Sonarr", Implementation = "Sonarr", Settings = scenario.Settings });
            apps.Setup(a => a.Find(2)).Returns(new ApplicationDefinition
            {
                Id = 2, Name = "Broken", Implementation = "Sonarr", Settings = new SonarrSettings { BaseUrl = "https://broken", ApiKey = "broken-secret" }
            });
            var events = Mocker.GetMock<IEventAggregator>().Object;
            var handler = CreateHandler(scenario);
            var service = new JobService(Subject, apps.Object, events, [handler]);
            var runner = new JobRunner(Subject, service, events, TestLogger);
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                var job = Subject.Insert(new Job { Name = "Cleanup", ApplicationIds = unreadableFirst ? [2, 1] : [1], JobType = handler.Type.Id, CleanupOptions = scenario.Options, IntervalMinutes = 1, NextDueUtc = DateTime.UtcNow.AddMinutes(1) });
                if (scheduled)
                {
                    runner.CheckDue(job.NextDueUtc.Value);
                }
                else
                {
                    runner.Run(job.Id);
                }

                SpinWait.SpinUntil(() => !Subject.Get(job.Id).IsBusy(), 10000).Should().BeTrue();
                var history = Mocker.Resolve<JobHistoryRepository>();
                var rows = history.Page(job.Id, 1, false, DateTime.UtcNow).Records;
                scenario.Report = history.Detail(rows.Single(r => r.ApplicationId == 1).Id, DateTime.UtcNow).Cleanup;
                var latest = history.Latest([job.Id], DateTime.UtcNow)[job.Id];
                if (unreadableFirst)
                {
                    rows.Single(r => r.ApplicationId == 2).State.Should().Be(JobState.Failed);
                    latest.Results.First().Reason.Should().Be("credentialsRejected");
                    latest.Results.First().Cleanup.Failure.Should().Be(new CleanupFailure("Sonarr GET /api/v3/queue", "httpError", 401));
                    latest.Results.Last().Cleanup.Should().BeEquivalentTo(scenario.Report);
                }
                else
                {
                    latest.Cleanup.Should().BeEquivalentTo(scenario.Report);
                }

                return Subject.Get(job.Id).State;
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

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

        private static RemoveWrongSeriesDownloads CreateHandler(Scenario scenario)
        {
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest r) => scenario.Respond(r));
            return new RemoveWrongSeriesDownloads(client.Object);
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
