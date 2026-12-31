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
    public class RetireCombinedLanguageCheckFixture : MigrationTest<RetireCombinedLanguageCheck>
    {
        [Test]
        public void only_combined_jobs_move_to_audio_preview()
        {
            var combined = new CleanupOptions("ignore", "blocklistOnly", true, KeepTitleLanguages: [4], KeepAudioLanguages: [1, 8], MatchMethod: "titleAndAudio");
            var audio = combined with { MatchMethod = "audioOnly", KeepTitleLanguages = null };
            var title = combined with { MatchMethod = null, KeepAudioLanguages = null };
            using var db = WithDapperMigrationTestDb(m =>
            {
                foreach (var options in new[] { combined, combined with { MatchMethod = null }, audio, title })
                {
                    m.Insert.IntoTable("Jobs").Row(new
                    {
                        Name = "Language", ApplicationIds = "[7]", JobType = "removeLocalizedReleases", State = 3, Revision = 8,
                        IntervalMinutes = 30, CleanupOptions = JsonSerializer.Serialize(options, JsonSerializerOptions.Web)
                    });
                }
            });
            var jobs = db.Query<Job>("""SELECT * FROM "Jobs" ORDER BY "Id" """).ToArray();
            jobs.Select(j => j.Revision).Should().Equal(9L, 9L, 8L, 8L);
            foreach (var job in jobs.Take(2))
            {
                job.ApplicationIds.Should().Equal(7);
                job.IntervalMinutes.Should().Be(30);
                job.CleanupOptions.SameSettings(audio with { ConfirmEnabled = false }).Should().BeTrue();
            }

            jobs[2].CleanupOptions.SameSettings(audio).Should().BeTrue();
            jobs[3].CleanupOptions.SameSettings(title).Should().BeTrue();
        }
    }
}
