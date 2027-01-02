using System;
using System.Collections.Generic;
using System.Net;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class JobRunnerFixture : DbTest<JobRepository, Job>
    {
        [Test]
        public void cleanup_rechecks_language_ids_by_value()
        {
            var audio = new CleanupOptions(KeepAudioLanguages: [8, 1], MatchMethod: "audioOnly");
            audio.SameSettings(audio with { KeepAudioLanguages = [1, 8] }).Should().BeTrue();
            audio.SameSettings(audio with { MatchMethod = "titleOnly" }).Should().BeFalse();
            audio.SameSettings(audio with { KeepAudioLanguages = [2] }).Should().BeFalse();
            audio.SameSettings(audio with { KeepAudioLanguages = null }).Should().BeFalse();
            var options = new CleanupOptions(KeepTitleLanguages: [3, 4]);
            options.SameSettings(new CleanupOptions(KeepTitleLanguages: [3, 4])).Should().BeTrue();
            options.SameSettings(options with { KeepTitleLanguages = [4] }).Should().BeFalse();
            options.SameSettings(options with { ConfirmEnabled = true }).Should().BeFalse();
            options.SameSettings(null).Should().BeFalse();
        }

        [Test]
        public void audio_cleanup_skips_due_slot_without_a_root()
        {
            var runner = CreateRunner(new RemoveLocalizedReleases(null, null, null));
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                var due = DateTime.UtcNow.AddMinutes(1);
                var job = Subject.Insert(new Job
                {
                    Name = "Audio", JobType = RemoveLocalizedReleases.TypeId, ApplicationIds = [1], IntervalMinutes = 1, NextDueUtc = due,
                    CleanupOptions = new CleanupOptions(MatchMethod: "audioOnly", KeepAudioLanguages: [1], ConfirmEnabled: true)
                });
                runner.CheckDue(due.AddSeconds(1));
                var saved = Subject.Get(job.Id);
                saved.State.Should().Be(JobState.NeverRun);
                saved.NextDueUtc.Should().BeCloseTo(due.AddMinutes(1), TimeSpan.FromMilliseconds(1));
                saved.CleanupOptions.KeepAudioLanguages.Should().Equal(1);
                saved.CleanupOptions.ConfirmEnabled.Should().BeTrue();
                Assert.Throws<NzbDroneClientException>(() => runner.Run(job.Id)).StatusCode.Should().Be(HttpStatusCode.Conflict);
                Subject.ActiveRun(job.Id).Should().BeNull();
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        [Test]
        public void a_restart_interrupts_unfinished_attempts_without_replaying_them()
        {
            var pending = Subject.Insert(new Job
            {
                Name = "Incomplete",
                IntervalMinutes = 10,
                NextDueUtc = DateTime.UtcNow.AddMinutes(-25),
                ApplicationIds = [1, 2]
            });
            pending.State = JobState.Waiting;
            var run = new JobRun { JobId = pending.Id, JobType = pending.JobType, Trigger = "manual", State = JobState.Waiting, AcceptedAt = DateTime.UtcNow };
            var first = new JobRunApp { ApplicationId = 1, State = JobState.Waiting };
            var second = new JobRunApp { ApplicationId = 2, Ordinal = 1, State = JobState.Waiting };
            Subject.Claim(pending, run, [first, second], null).Should().BeTrue();
            pending.State = run.State = first.State = JobState.Running;
            run.StartedAt = first.StartedAt = DateTime.UtcNow;
            Subject.Checkpoint(pending, run, first).Should().BeTrue();
            first.State = JobState.Succeeded;
            first.Evidence = new AppEvidence { Counts = new Counts(0, 0, 0, 0) };
            Subject.Checkpoint(pending, run, first).Should().BeTrue();
            var runner = CreateRunner();
            runner.Handle(new ApplicationStartedEvent());
            runner.Handle(new ApplicationShutdownRequested());
            Subject.Get(pending.Id).State.Should().Be(JobState.Interrupted);
            Subject.Get(pending.Id).NextDueUtc.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(5), TimeSpan.FromSeconds(2));
            Latest(pending.Id).Results[0].Counts.Should().NotBeNull();
            Latest(pending.Id).Results[1].Counts.Should().BeNull();
            Subject.Checkpoint(pending, run, second).Should().BeFalse();
            Assert.Throws<NzbDroneClientException>(() => runner.Run(pending.Id));
            Mocker.GetMock<IHttpClient>().VerifyNoOtherCalls();
        }

        [Test]
        public void busy_job_is_protected_until_worker_finishes()
        {
            var response = new TaskCompletionSource<HttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            Mocker.GetMock<IHttpClient>().Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).Returns(response.Task);
            var job = Subject.Insert(new Job { Name = "Scan", ApplicationIds = [1] });
            var runner = CreateRunner();
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                runner.Run(job.Id);
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Running, 5000).Should().BeTrue();
                Assert.Throws<NzbDroneClientException>(() => runner.Run(job.Id)).StatusCode.Should().Be(HttpStatusCode.Conflict);
                response.SetException(new WebException("private"));
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Failed, 5000).Should().BeTrue();
                Latest(job.Id).Reason.Should().Be("unreachable");
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        [Test]
        public void ticks_consume_each_slot_once_and_recover_after_failure()
        {
            var runner = CreateRunner();
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                var start = DateTime.UtcNow.AddMinutes(1);
                var job = Subject.Insert(new Job { Name = "Scheduled", ApplicationIds = [1], IntervalMinutes = 1, NextDueUtc = start });
                var unavailable = Subject.Insert(new Job { Name = "Unavailable", ApplicationIds = [2], IntervalMinutes = 1, NextDueUtc = start });
                var calls = 0;
                Mocker.GetMock<IHttpClient>().Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest request) =>
                {
                    if (Interlocked.Increment(ref calls) == 1)
                    {
                        throw new WebException("offline");
                    }

                    return new HttpResponse(request, new HttpHeader(), new CookieCollection(), """{"page":1,"pageSize":100,"totalRecords":0,"records":[]}""");
                });

                for (var i = 0; i < 5; i++)
                {
                    var now = start.AddMinutes(i).AddSeconds(15);
                    runner.CheckDue(now);
                    SpinWait.SpinUntil(() => !Subject.Get(job.Id).IsBusy(), 5000).Should().BeTrue();
                    runner.CheckDue(now);
                    var current = Subject.Get(job.Id);
                    current.State.Should().Be(i == 0 ? JobState.Failed : JobState.Succeeded);
                    Latest(job.Id).Trigger.Should().Be("scheduled");
                    current.NextDueUtc.Should().BeCloseTo(start.AddMinutes(i + 1), TimeSpan.FromMilliseconds(1));
                }

                calls.Should().Be(5);
                Subject.Get(unavailable.Id).State.Should().Be(JobState.NeverRun);
                Subject.Get(unavailable.Id).NextDueUtc.Should().BeCloseTo(start.AddMinutes(5), TimeSpan.FromMilliseconds(1));
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        [Test]
        public void a_manual_start_and_a_tick_cannot_both_claim_the_same_slot()
        {
            var runner = CreateRunner();
            var response = new TaskCompletionSource<HttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var http = Mocker.GetMock<IHttpClient>();
            http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).Returns(response.Task);
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                var due = DateTime.UtcNow.AddSeconds(-5);
                var job = Subject.Insert(new Job { Name = "Race", ApplicationIds = [1], IntervalMinutes = 1, NextDueUtc = due });
                Parallel.Invoke(
                    () => runner.CheckDue(DateTime.UtcNow),
                    () =>
                    {
                        try
                        {
                            runner.Run(job.Id);
                        }
                        catch (NzbDroneClientException ex)
                        {
                            ex.StatusCode.Should().Be(HttpStatusCode.Conflict);
                        }
                    });

                response.SetException(new WebException());
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Failed, 5000).Should().BeTrue();
                Subject.Get(job.Id).NextDueUtc.Should().BeCloseTo(due.AddMinutes(1), TimeSpan.FromMilliseconds(1));
                http.Verify(c => c.ExecuteAsync(It.IsAny<HttpRequest>()), Times.Once());
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        [Test]
        public void target_removed_after_claim_fails_without_using_stale_settings()
        {
            var runner = CreateRunner();
            var apps = Mocker.GetMock<IApplicationsRepository>();
            var target = apps.Object.Find(1);
            apps.SetupSequence(a => a.Find(1)).Returns(target).Returns((ApplicationDefinition)null);
            var job = Subject.Insert(new Job { Name = "Scan", ApplicationIds = [1] });
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                runner.Run(job.Id);
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Failed, 5000).Should().BeTrue();
                Latest(job.Id).Reason.Should().Be("missingTarget");
                Mocker.GetMock<IHttpClient>().VerifyNoOtherCalls();
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        [Test]
        public void scheduled_runs_keep_working_targets_and_report_all_failures_without_old_totals()
        {
            var runner = CreateRunner();
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                var now = DateTime.UtcNow.AddMinutes(1);
                var job = Subject.Insert(new Job { Name = "Both", ApplicationIds = [2, 1], IntervalMinutes = 5, NextDueUtc = now });
                var http = Mocker.GetMock<IHttpClient>();
                http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest request) =>
                    new HttpResponse(request, new HttpHeader(), new CookieCollection(), """{"page":1,"pageSize":100,"totalRecords":0,"records":[]}"""));

                runner.CheckDue(now.AddSeconds(1));
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Partial, 5000).Should().BeTrue();
                var attempt = Latest(job.Id);
                attempt.Trigger.Should().Be("scheduled");
                attempt.Results[0].Reason.Should().Be("missingTarget");
                attempt.Results[1].Counts.Should().Be(new Counts(0, 0, 0, 0));
                attempt.Counts.Should().Be(attempt.Results[1].Counts);

                http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ThrowsAsync(new WebException());
                runner.CheckDue(now.AddMinutes(5).AddSeconds(1));
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Failed, 5000).Should().BeTrue();
                var failed = Latest(job.Id);
                failed.Counts.Should().BeNull();
                failed.Results[1].Reason.Should().Be("unreachable");
                http.Verify(c => c.ExecuteAsync(It.IsAny<HttpRequest>()), Times.Exactly(2));
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        [Test]
        public void scheduled_search_uses_the_claimed_definition_and_local_season()
        {
            var http = Mocker.GetMock<IHttpClient>();
            var runner = CreateRunner(new SearchMissingContent(new ArrSearchClient(http.Object)));
            var commands = new List<string>();
            http.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest request) =>
            {
                var body = request.Url.FullUri.EndsWith("/series") ?
                    """[{"id":1,"tvdbId":82,"monitored":true,"seasons":[{"seasonNumber":2,"monitored":true,"statistics":{"episodeFileCount":0,"episodeCount":2}}]}]""" :
                    """{"page":1,"pageSize":100,"totalRecords":0,"records":[]}""";
                if (request.Method == System.Net.Http.HttpMethod.Post)
                {
                    commands.Add(request.GetContent());
                    body = """{"id":123}""";
                }

                return new HttpResponse(request, new HttpHeader(), new CookieCollection(), body);
            });

            runner.Handle(new ApplicationStartedEvent());
            try
            {
                var due = DateTime.UtcNow.AddMinutes(1);
                var job = Subject.Insert(new Job
                {
                    Name = "Search", JobType = Job.SearchType, ApplicationIds = [1], SearchScope = "combined",
                    ConcurrentSearches = false, IntervalMinutes = 5, NextDueUtc = due
                });
                runner.CheckDue(due.AddSeconds(1));
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == JobState.Succeeded, 5000).Should().BeTrue();
                var result = Latest(job.Id);
                result.Trigger.Should().Be("scheduled");
                result.Search.Outcome.Should().Be("submitted");
                result.Counts.Should().BeNull();
                commands.Should().Equal("""{"name":"SeasonSearch","seriesId":1,"seasonNumber":2}""");
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        private sealed class BrokenCoordinator : IRunJobHandler
        {
            public JobType Type => new(Job.SearchType, "Search", "Help", ["Sonarr"]);

            public async IAsyncEnumerable<AppOutcome> Execute(Job job, IReadOnlyList<RunTarget> targets, Func<RunTarget, bool> current, [EnumeratorCancellation] CancellationToken token)
            {
                await Task.Yield();
                if (job.ConcurrentSearches == true)
                {
                    var season = new SearchTarget("season", "Show", TvdbId: 5, SeasonNumber: 2);
                    targets[0].Submission = Task.FromResult(AppOutcome.Search(0, "unconfirmed", season));
                    yield return AppOutcome.Search(2, "submitted", season);
                }

                throw new InvalidOperationException("private detail");
            }
        }

        [TestCase(false, JobState.Failed)]
        [TestCase(true, JobState.Partial)]
        public void coordinator_failure_keeps_completed_and_in_flight_results(bool dispatched, JobState expected)
        {
            var runner = CreateRunner(new BrokenCoordinator());
            var apps = Mocker.GetMock<IApplicationsRepository>();
            var app = apps.Object.Find(1);
            apps.Setup(a => a.Find(It.IsAny<int>())).Returns(app);
            var job = Subject.Insert(new Job
            {
                Name = "Search", JobType = Job.SearchType, ApplicationIds = [1, 2, 3, 4],
                SearchScope = Job.DefaultScope, ConcurrentSearches = dispatched
            });
            runner.Handle(new ApplicationStartedEvent());
            try
            {
                runner.Run(job.Id);
                SpinWait.SpinUntil(() => Subject.Get(job.Id).State == expected, 5000).Should().BeTrue();
                var results = Latest(job.Id).Results;
                results[0].Search.Outcome.Should().Be(dispatched ? "unconfirmed" : "failed");
                results[1].Reason.Should().Be("runnerFailure");
                results[2].Search.Outcome.Should().Be(dispatched ? "submitted" : "failed");
                results[3].Search.Outcome.Should().Be("failed");
            }
            finally
            {
                runner.Handle(new ApplicationShutdownRequested());
            }
        }

        private LatestAttempt Latest(int id)
        {
            return Mocker.Resolve<JobHistoryRepository>().Latest([id], DateTime.UtcNow)[id];
        }

        private JobRunner CreateRunner(IJobHandler handler = null)
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            apps.Setup(a => a.Find(1)).Returns(new ApplicationDefinition
            {
                Id = 1,
                Name = "Home",
                Implementation = "Sonarr",
                Settings = new SonarrSettings { ApiKey = "secret", BaseUrl = "http://localhost" }
            });
            var events = Mocker.GetMock<IEventAggregator>().Object;
            var hashFilenameJob = new QueueRemoveDownloadsWithHashFilenames(Mocker.GetMock<IHttpClient>().Object, Mocker.Resolve<PendingCleanupRepository>());
            var service = new JobService(Subject, apps.Object, events, [handler ?? hashFilenameJob], Mocker.Resolve<RootFolderRepository>());
            return new JobRunner(Subject, service, events, TestLogger);
        }
    }
}
