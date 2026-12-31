using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RootFolderTests
{
    public class RootFolderMigrationFixture : MigrationTest<AddRootFolders>
    {
        [TestCase(false)]
        [TestCase(true)]
        public void starts_empty_and_keeps_existing_settings(bool upgrade)
        {
            using var db = WithDapperMigrationTestDb(m =>
            {
                if (upgrade)
                {
                    m.Insert.IntoTable("Jobs").Row(new { Name = "Scan", JobType = "hashedFilenames", ApplicationIds = "[1]", State = 3, Revision = 1 });
                    m.Insert.IntoTable("Applications").Row(new { Name = "TV", SyncLevel = 0, Implementation = "Sonarr", ConfigContract = "SonarrSettings" });
                }
            });

            db.Query("""SELECT "Id", "Path", "PathKey" FROM "RootFolders" """).Should().BeEmpty();
            if (upgrade)
            {
                db.QuerySingle<string>("""SELECT "Name" FROM "Jobs" """).Should().Be("Scan");
                db.QuerySingle<string>("""SELECT "Name" FROM "Applications" """).Should().Be("TV");
            }
        }
    }
}
