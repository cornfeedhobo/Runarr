using Dapper;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class JobTargetsFixture : MigrationTest<JobTargets>
    {
        [Test]
        public void keep_existing_jobs_and_results()
        {
            var report = """{"applicationId":17,"applicationName":"Home","trigger":"manual"}""";
            using var db = WithDapperMigrationTestDb(m => m.Insert.IntoTable("Jobs").Row(new
            {
                Name = "Imports", ApplicationId = 17, IntervalMinutes = 15, State = 3, LatestAttempt = report, Revision = 5
            }));
            var row = db.QuerySingle("""SELECT * FROM "Jobs" """);
            Assert.That((string)row.JobType, Is.EqualTo("hashedFilenames"));
            Assert.That((string)row.ApplicationIds, Is.EqualTo("[17]"));
            Assert.That((string)row.LatestAttempt, Is.EqualTo(report));
            Assert.That((int)row.IntervalMinutes, Is.EqualTo(15));
        }
    }
}
