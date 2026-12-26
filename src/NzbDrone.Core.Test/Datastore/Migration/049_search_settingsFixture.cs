using Dapper;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    public class SearchSettingsFixture : MigrationTest<SearchSettings>
    {
        [Test]
        public void upgrade_leaves_scan_settings_unset()
        {
            using var db = WithDapperMigrationTestDb(m => m.Insert.IntoTable("Jobs").Row(new
            {
                Name = "Scan", ApplicationIds = "[7]", JobType = "hashedFilenames", State = 3, Revision = 8
            }));
            var job = db.QuerySingle("""SELECT * FROM "Jobs" """);
            Assert.That((string)job.JobType, Is.EqualTo("hashedFilenames"));
            Assert.That((string)job.ApplicationIds, Is.EqualTo("[7]"));
            Assert.That((object)job.SearchScope, Is.Null);
            Assert.That((object)job.ConcurrentSearches, Is.Null);
        }
    }
}
