using System;
using System.Linq;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class JobHistoryRepositoryFixture : DbTest<JobHistoryRepository, JobRun>
    {
        [Test]
        public void cleanup_round_trips_without_scan_counts()
        {
            var evidence = new AppEvidence { Cleanup = new CleanupEvidence([new CleanupItem("1", "release", "client", "kept", "ambiguous")]) };
            var copy = System.Text.Json.JsonSerializer.Deserialize<AppEvidence>(System.Text.Json.JsonSerializer.Serialize(evidence));
            copy.Cleanup.Kept.Should().Be(1);
            copy.Cleanup.Evaluated.Should().Be(1);
            var legacy = System.Text.Json.JsonSerializer.Deserialize<CleanupEvidence>(
                """{"Items":[{"Outcome":"failed","Reason":"lookupFailed","Sonarr":"notAttempted","Downloader":"notAttempted"}]}""");
            legacy.Evaluated.Should().Be(0);
            legacy.Attempted.Should().Be(0);
            legacy.Failure.Should().BeNull();
            legacy.Failed.Should().Be(1);
            copy.Counts.Should().BeNull();
            System.Text.Json.JsonSerializer.Deserialize<AppEvidence>("{}").Cleanup.Should().BeNull();
        }

        [Test]
        public void only_completed_audio_checks_contribute_language_decisions()
        {
            var audio = new CleanupOptions(MatchMethod: "audioOnly", KeepAudioLanguages: [1]);
            var report = new CleanupEvidence([], audio);
            report.Eligible.Should().Be(0);
            report.Matched.Should().BeNull();
            report.Failure = new CleanupFailure("queue", "timeout");
            report.Eligible.Should().BeNull();
            var item = new CleanupItem("a", "Show", "client", "kept", "incompleteOwnership", Localized: new LocalizedDecision("audioCandidate"));
            report.Items.Add(item);
            report.Evaluated.Should().Be(0);
            report.Eligible.Should().BeNull();
            var decision = new LocalizedDecision("audioChecked", AudioLanguages: ["Japanese"], ProtectingFormat: "Original", ProtectingLanguage: "Japanese");
            report.Items.Add(item with { Reason = "protectedLanguage", Localized = decision });
            report.Evaluated.Should().Be(1);
            report.Eligible.Should().Be(0);
            report.Items.Add(item with { Reason = "localizedRemoved", Sonarr = "removed", Localized = new LocalizedDecision("audioChecked", Eligible: true) });
            report.Evaluated.Should().Be(2);
            report.Eligible.Should().Be(1);
            report.Attempted.Should().Be(1);
            report.Matched.Should().BeNull();
        }

        [TestCase(1, Job.SearchType)]
        [TestCase(2, Job.SearchType)]
        [TestCase(1, QueueRemoveDownloadsFromTheWrongSeries.TypeId)]
        [TestCase(2, QueueRemoveDownloadsFromTheWrongSeries.TypeId)]
        [TestCase(1, RemoveLocalizedReleases.TypeId)]
        [TestCase(2, RemoveLocalizedReleases.TypeId)]
        [TestCase(1, RemoveLocalizedReleases.TypeId, "titleOnly")]
        [TestCase(1, RemoveLocalizedReleases.TypeId, "titleAndAudio")]
        [TestCase(1, RemoveLocalizedReleases.TypeId, "audioOnly")]
        public void evidence_survives_job_changes_without_scan_counts(int count, string type, string method = null)
        {
            var now = DateTime.UtcNow;
            var jobs = Mocker.Resolve<JobRepository>();
            var job = jobs.Insert(new Job { Name = "Find", JobType = type, ApplicationIds = Enumerable.Range(7, count).ToList() });
            job.State = JobState.Waiting;
            var run = new JobRun { JobId = job.Id, JobType = job.JobType, JobName = job.Name, Trigger = "manual", State = job.State };
            var apps = Enumerable.Range(0, count).Select(i => new JobRunApp { ApplicationId = i + 7, Ordinal = i, State = JobState.Waiting }).ToList();
            jobs.Claim(job, run, apps, null).Should().BeTrue();
            foreach (var app in apps)
            {
                job.State = run.State = app.State = JobState.Running;
                jobs.Checkpoint(job, run, app).Should().BeTrue();
                app.Evidence = type == Job.SearchType
                    ? new AppEvidence { Search = new SearchEvidence("noMissing") }
                    : new AppEvidence { Cleanup = new CleanupEvidence([new CleanupItem(app.Ordinal.ToString(), "Title", "Client", "kept", "ambiguous")]) };
                if (type == RemoveLocalizedReleases.TypeId)
                {
                    var options = new CleanupOptions(TitleLanguages: method == "audioOnly" ? null : [3], KeepAudioLanguages: method is "titleAndAudio" or "audioOnly" ? [1] : null, MatchMethod: method);
                    var decision = method == "audioOnly"
                        ? new LocalizedDecision("audioChecked", Eligible: true, AudioLanguages: ["Spanish"])
                        : new LocalizedDecision("matched", "La Vida Moderna de Rocko", 3, "Spanish", Eligible: true);
                    var item = app.Evidence.Cleanup.Items.Single() with { Reason = "preview", Localized = decision };
                    app.Evidence.Cleanup = new CleanupEvidence([item], options);
                }

                app.State = JobState.Succeeded;
                if (app == apps.Last())
                {
                    job.State = app.State;
                    run.Finish(app.State, now);
                }

                jobs.Checkpoint(job, run, app).Should().BeTrue();
            }

            job.JobType = QueueRemoveDownloadsWithHashFilenames.TypeId;
            jobs.TrySave(job).Should().BeTrue();
            var latest = Subject.Latest([job.Id], now)[job.Id];
            latest.JobType.Should().Be(type);
            latest.Counts.Should().BeNull();
            var last = count == 1 ? latest : latest.Results[1];
            jobs.TryDelete(job).Should().BeTrue();
            var detail = Subject.Detail(Subject.Page(job.Id, 1, false, now).Records.First().Id, now);
            if (type == Job.SearchType)
            {
                last.Search.Outcome.Should().Be("noMissing");
                detail.Search.Outcome.Should().Be("noMissing");
            }
            else
            {
                last.Cleanup.Items.Single().Reference.Should().Be((count - 1).ToString());
                detail.Cleanup.Items.Single().Reference.Should().Be("0");
            }

            if (type == RemoveLocalizedReleases.TypeId)
            {
                last.Cleanup.Eligible.Should().Be(1);
                detail.Cleanup.Options.EffectiveMethod.Should().Be(method ?? "titleOnly");
                detail.Cleanup.Should().BeEquivalentTo(latest.Results?.First().Cleanup ?? latest.Cleanup);
                if (method == "audioOnly")
                {
                    detail.Cleanup.Matched.Should().BeNull();
                    detail.Cleanup.TitleLanguageNames.Should().BeNull();
                    detail.Cleanup.KeepAudioLanguageNames.Should().Equal("English");
                }
                else
                {
                    detail.Cleanup.Options.TitleLanguages.Should().Equal(3);
                    detail.Cleanup.Items.Single().Localized.LanguageName.Should().Be("Spanish");
                }
            }

            detail.Counts.Should().BeNull();
            Subject.Detail(detail.Id, now.AddDays(30)).Should().BeNull();
        }

        [Test]
        public void expiry_is_inclusive_for_the_entire_group_before_housekeeping()
        {
            var now = DateTime.UtcNow.Date;
            using var db = Mocker.Resolve<IMainDatabase>().OpenConnection();
            var job = Mocker.Resolve<JobRepository>().Insert(new Job { Name = "Pair", ApplicationIds = [7, 8] });
            var id = AddRun(job.Id, now.AddDays(-30), 2);
            var other = AddRun(job.Id + 1, now.AddDays(-2), 1);
            var active = AddRun(job.Id + 2, null, 1);
            Mocker.Resolve<JobRepository>().TryDelete(job).Should().BeTrue();
            Subject.Latest([job.Id], now.AddSeconds(-1))[job.Id].Results.Should().HaveCount(2);
            Subject.Latest([job.Id], now).Should().BeEmpty();
            var before = Subject.Page(job.Id, 1, false, now.AddSeconds(-1));
            before.Total.Should().Be(2);
            before.NextExpiry.Should().Be(now);
            foreach (var row in before.Records)
            {
                Subject.Detail(row.Id, now.AddSeconds(-1)).JobMissing.Should().BeTrue();
                Subject.Detail(row.Id, now).Should().BeNull();
            }

            Subject.Page(job.Id, 1, false, now).Total.Should().Be(0);
            Subject.Page(null, 2, false, now).Total.Should().Be(2);
            var pending = Mocker.Resolve<PendingCleanupRepository>();
            pending.Acquire(new PendingCleanup { RunId = id, ApplicationId = 7, DownloadId = "ABC", TransferKey = "key", SonarrKey = "sonarr", RemovalMethod = "ignore", CreatedAt = now }).Should().BeTrue();
            Subject.Trim(now);
            Subject.Trim(now);
            pending.ForApp(7).Should().HaveCount(1);
            db.Query<int>("""SELECT "RunId" FROM "JobRunApps" """).Should().BeEquivalentTo([other, active]);
            db.Query<int>("""SELECT "Id" FROM "JobRuns" """).Should().NotContain(id);
        }

        [Test]
        public void date_sort_reverses_groups_without_reversing_their_targets()
        {
            var now = DateTime.UtcNow.Date;
            var oldest = AddRun(2, now.AddDays(-2), 2);
            AddRun(2, now.AddDays(-1), 2);
            for (var i = 0; i < 17; i++)
            {
                AddRun(1, now, 1);
            }

            var page = Subject.Page(null, 1, false, now);
            page.Total.Should().Be(21);
            page.Records.Should().HaveCount(20);
            page.Records[19].RunId.Should().Be(oldest);
            page.Records[19].Ordinal.Should().Be(0);
            var next = Subject.Page(null, 3, false, now);
            next.Number.Should().Be(2);
            next.Records.Should().ContainSingle().Which.Ordinal.Should().Be(1);
            var first = Subject.Page(2, 1, true, now);
            first.Records[0].RunId.Should().Be(oldest);
            first.Records.Select(x => x.Ordinal).Should().Equal(0, 1, 0, 1);
            AddRun(3, null, 1);
            Subject.Page(null, 2, true, now).Records.Last().AcceptedAt.Should().BeNull();
        }

        private int AddRun(int jobId, DateTime? end, int count)
        {
            using var db = Mocker.Resolve<IMainDatabase>().OpenConnection();
            const string insert = """
                INSERT INTO "JobRuns" ("JobId","JobName","JobType","Trigger","AcceptedAt","FinishedAt","ExpiresAt","State")
                VALUES (@jobId,'Pair','hashedFilenames','manual',@endTime,@endTime,@expires,@state) RETURNING "Id"
                """;
            var run = db.ExecuteScalar<int>(insert, new { jobId, endTime = end, expires = end?.AddDays(30), state = end.HasValue ? 3 : 2 });
            const string child = """
                INSERT INTO "JobRunApps" ("RunId","Ordinal","ApplicationId","ApplicationName","State")
                VALUES (@run,@i,@app,'App',@state)
                """;
            for (var i = 0; i < count; i++)
            {
                db.Execute(child, new { run, i, app = i + 7, state = end.HasValue ? 3 : 2 });
            }

            return run;
        }
    }
}
