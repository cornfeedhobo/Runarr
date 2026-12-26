using System;
using System.Linq;
using Dapper;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    public class JobHistoryFixture : MigrationTest<JobHistory>
    {
        [Test]
        public void keeps_only_recorded_unexpired_targets_and_preserves_the_identity_sequence()
        {
            var end = DateTime.UtcNow.AddDays(-1).ToString("O");
            using var db = WithDapperMigrationTestDb(m =>
            {
                void Add(string name, string report) => m.Insert.IntoTable("Jobs").Row(new
                {
                    Name = name, JobType = "hashedFilenames", ApplicationIds = "[42]", IntervalMinutes = 15, Revision = 8, State = 3, LatestAttempt = report
                });

                Add("One", $$$"""{"applicationId":1,"trigger":"manual","finishedAt":"{{{end}}}","applicationName":"First","findings":[{"title":"/private/Movie","reference":"pack","filenames":["/private/file.mkv"],"reason":"allHashNames"}]}""");
                Add("Two", $$$"""{"trigger":"scheduled","finishedAt":"{{{end}}}","results":[{"applicationId":9,"counts":{"eligible":0}},{"applicationId":2,"counts":{"eligible":0}}]}""");
                Add("Old", """{"applicationId":1,"trigger":"manual","startedAt":"2000-01-01T00:00:00Z"}""");
                Add("Deleted", null);
                m.Execute.Sql("""DELETE FROM "Jobs" WHERE "Name" = 'Deleted'""");
            });
            var jobs = db.Query<Job>("""SELECT * FROM "Jobs" """).ToList();
            Assert.That(jobs.Count, Is.EqualTo(3));
            Assert.That(jobs.All(j => j.ApplicationIds.Single() == 42 && j.IntervalMinutes == 15 && j.Revision == 8));
            var rows = db.Query<JobRunApp>("""SELECT * FROM "JobRunApps" ORDER BY "RunId","Ordinal" """).ToList();
            Assert.That(rows.Select(r => r.ApplicationId), Is.EqualTo(new[] { 1, 9, 2 }));
            Assert.That(rows[0].ApplicationName, Is.EqualTo("First"));
            Assert.That(rows[0].Evidence.Findings.Single().Title, Is.EqualTo("Movie"));
            Assert.That(rows[0].Evidence.Findings.Single().Filenames, Is.EqualTo(new[] { "file.mkv" }));
            Assert.That(rows[0].State, Is.EqualTo(JobState.Succeeded));
            Assert.That(rows[1].Evidence.Counts.Eligible, Is.Zero);
            var runs = db.Query<JobRun>("""SELECT * FROM "JobRuns" """).ToList();
            Assert.That(runs.Count, Is.EqualTo(2));
            Assert.That(runs.All(r => r.AcceptedAt == null && r.JobName == null && r.ExpiresAt > DateTime.UtcNow));
            Assert.That(db.ExecuteScalar<int>("""INSERT INTO "Jobs" ("Name","JobType","ApplicationIds","Revision","State") VALUES ('New','hashedFilenames','[7]',0,0) RETURNING "Id" """), Is.GreaterThan(4));
        }

        [Test]
        public void undated_and_busy_attempts_receive_deadlines_without_inventing_start_dates()
        {
            using var db = WithDapperMigrationTestDb(m =>
            {
                foreach (var state in new[] { 2, 3 })
                {
                    m.Insert.IntoTable("Jobs").Row(new { Name = "Job", ApplicationIds = "[7]", JobType = "hashedFilenames", State = state, Revision = 0, LatestAttempt = """{"applicationId":7,"trigger":"manual"}""" });
                }
            });
            var runs = db.Query<JobRun>("""SELECT * FROM "JobRuns" ORDER BY "Id" """).ToList();
            Assert.That(runs[0].State, Is.EqualTo(JobState.Interrupted));
            Assert.That(runs[1].FinishedAt, Is.Null);
            Assert.That(runs.All(r => r.StartedAt == null && r.ExpiresAt > DateTime.UtcNow.AddDays(29)));
        }

        [Test]
        public void malformed_nonempty_attempt_aborts_upgrade()
        {
            var error = Assert.Catch(() => WithDapperMigrationTestDb(m => m.Insert.IntoTable("Jobs").Row(new { Name = "Job", ApplicationIds = "[7]", JobType = "hashedFilenames", State = 3, Revision = 0, LatestAttempt = "broken" })));
            Assert.That(error.ToString(), Does.Contain("Invalid saved report"));
            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
