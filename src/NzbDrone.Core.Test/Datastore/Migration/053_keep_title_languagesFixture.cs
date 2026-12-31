using System.Linq;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    public class KeepTitleLanguagesFixture : MigrationTest<KeepTitleLanguages>
    {
        [Test]
        public void migrate_only_legacy_title_jobs_and_require_new_confirmation()
        {
            var all = SonarrTitleLanguages.All.Select(l => l.Id).ToArray();
            using var db = WithDapperMigrationTestDb(m =>
            {
                void Add(string name, CleanupOptions options) => m.Insert.IntoTable("Jobs").Row(new
                {
                    Name = name, ApplicationIds = "[7]", JobType = "removeLocalizedReleases", State = 3, Revision = 8,
                    IntervalMinutes = 30, CleanupOptions = JsonSerializer.Serialize(options, JsonSerializerOptions.Web)
                });
                Add("combined", new CleanupOptions("ignore", "blocklistOnly", true, [3], [8]));
                Add("all", new CleanupOptions(ConfirmEnabled: true, TitleLanguages: all));
                Add("audio", new CleanupOptions(ConfirmEnabled: true, KeepAudioLanguages: [1], MatchMethod: "audioOnly"));
            });
            var jobs = db.Query<Job>("""SELECT * FROM "Jobs" ORDER BY "Id" """).ToArray();
            var converted = jobs[0];
            converted.Revision.Should().Be(9);
            converted.IntervalMinutes.Should().Be(30);
            converted.ApplicationIds.Should().Equal(7);
            converted.CleanupOptions.SameSettings(new CleanupOptions("ignore", "blocklistOnly", KeepTitleLanguages: all.Except([3]).ToArray(), KeepAudioLanguages: [8])).Should().BeTrue();
            jobs[1].CleanupOptions.KeepTitleLanguages.Should().Equal(all);
            jobs[1].CleanupOptions.ConfirmEnabled.Should().BeFalse();
            jobs[2].CleanupOptions.ConfirmEnabled.Should().BeTrue();
            jobs[2].Revision.Should().Be(8);
        }
    }
}
