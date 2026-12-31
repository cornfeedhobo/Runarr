using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public abstract class CleanupFixture : DbTest<JobRepository, Job>
    {
        protected class Scenario
        {
            public SonarrSettings Settings { get; } = new()
            {
                BaseUrl = "https://sonarr/base", ApiKey = "sonarr-secret", NzbDavClientName = "nzbdav",
                NzbDavBaseUrl = "https://dav/dl", NzbDavApiKey = "dav-secret"
            };

            internal List<BlockedRow> Rows { get; } = new();
            internal List<BlockedRow> History { get; } = new();
            public List<HttpRequest> Requests { get; } = new();
            internal List<SonarrEpisode> Episodes { get; } = new();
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

            protected virtual object Extra(Uri uri, System.Collections.Specialized.NameValueCollection query) => null;

            public HttpResponse Respond(HttpRequest request)
            {
                Requests.Add(request);
                Before?.Invoke(request);
                var uri = new Uri(request.Url.FullUri);
                var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
                HttpResponse Reply(object body, HttpStatusCode status = HttpStatusCode.OK) =>
                    new(request, new HttpHeader(), new CookieCollection(), JsonSerializer.Serialize(body, JsonSerializerOptions.Web), statusCode: status);

                if (Fault == "history403" && uri.AbsolutePath == "/base/api/v3/history")
                {
                    return Reply("private payload", HttpStatusCode.Forbidden);
                }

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

                if (Extra(uri, query) is { } extra)
                {
                    return Reply(extra);
                }

                switch (uri.AbsolutePath)
                {
                    case "/base/api/v3/queue":
                        var page = int.Parse(query["page"]);
                        var size = Fault == "split" ? 1 : 10;
                        return Reply(new { page, pageSize = size, totalRecords = Rows.Count, records = Rows.Skip(size * (page - 1)).Take(size) });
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
                        var active = Rows.Where(r => Fault == "activeVerifier").Select(r => new { nzo_id = r.DownloadId }).ToArray();
                        return Reply(new { queue = new { slots = active, noofslots = active.Length } });
                    default:
                        throw new InvalidOperationException();
                }
            }
        }

        protected JobState RunJob(Scenario scenario, bool scheduled = false, bool unreadableFirst = false)
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            apps.Setup(a => a.Find(1)).Returns(new ApplicationDefinition { Id = 1, Name = "Sonarr", Implementation = "Sonarr", Settings = scenario.Settings });
            apps.Setup(a => a.Find(2)).Returns(new ApplicationDefinition
            {
                Id = 2, Name = "Broken", Implementation = "Sonarr", Settings = new SonarrSettings { BaseUrl = "https://broken", ApiKey = "broken-secret" }
            });
            var events = Mocker.GetMock<IEventAggregator>().Object;
            var handler = BuildHandler(scenario);
            var service = new JobService(Subject, apps.Object, events, [handler], Mocker.Resolve<RootFolderRepository>());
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

        protected abstract IAppJobHandler BuildHandler(Scenario scenario);
    }
}
