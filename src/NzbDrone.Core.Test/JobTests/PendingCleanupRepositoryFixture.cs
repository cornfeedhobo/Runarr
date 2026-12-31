using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class PendingMigrationFixture : MigrationTest<AddPendingCleanup>
    {
        [Test]
        public void upgrade_keeps_existing_options()
        {
            using var db = WithDapperMigrationTestDb(m => m.Insert.IntoTable("Jobs").Row(new
            {
                Name = "Cleanup", ApplicationIds = "[7]", JobType = "removeWrongSeriesDownloads", State = 3, Revision = 8, CleanupOptions = "{}"
            }));
            db.QuerySingle<string>("""SELECT "CleanupOptions" FROM "Jobs" """).Should().Be("{}");
            db.QuerySingle<int>("""SELECT COUNT(*) FROM "PendingCleanup" """).Should().Be(0);
        }
    }

    public class PendingCleanupRepositoryFixture : DbTest<PendingCleanupRepository, JobRun>
    {
        [Test]
        public async Task only_one_owner_can_reserve_and_release()
        {
            var app = new SonarrSettings { BaseUrl = "https://sonarr", NzbDavBaseUrl = "https://verifier/secret/", NzbDavClientName = "dav" };
            var claim = PendingCleanup.Create(app, "dav", "abc", 1, 2, "removeFromClient");
            var repo = Subject;
            var results = await Task.WhenAll(Enumerable.Range(1, 4).Select(id => Task.Run(() => repo.Acquire(claim with { RunId = id }))));
            results.Count(won => won).Should().Be(1);
            var owner = repo.ForApp(1).Single();
            repo.Release(owner with { RunId = 10 });
            repo.Acquire(claim with { ApplicationId = 2 }).Should().BeFalse();
            app.NzbDavBaseUrl = "https://changed";
            var changed = PendingCleanup.Create(app, "dav", "ABC", 1, 11, "removeFromClient");
            repo.Acquire(changed).Should().BeFalse();
            repo.Release(owner);
            repo.Acquire(changed).Should().BeTrue();
        }
    }
}
