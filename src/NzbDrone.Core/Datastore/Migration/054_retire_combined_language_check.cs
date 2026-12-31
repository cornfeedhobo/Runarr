using System.Text.Json;
using Dapper;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(54)]
    public class RetireCombinedLanguageCheck : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Execute.WithConnection((db, tx) =>
            {
                const string select = """
                    SELECT "Id", "CleanupOptions" FROM "Jobs"
                    WHERE "JobType" = 'removeLocalizedReleases' AND "CleanupOptions" IS NOT NULL
                    """;
                const string update = """
                    UPDATE "Jobs" SET "CleanupOptions" = @json, "Revision" = "Revision" + 1 WHERE "Id" = @Id
                    """;
                foreach (var row in db.Query<(int Id, string Json)>(select, transaction: tx))
                {
                    var options = JsonSerializer.Deserialize<CleanupOptions>(row.Json, JsonSerializerOptions.Web);
                    var implicitCombined = options is { MatchMethod: null, KeepAudioLanguages: not null } &&
                        (options.KeepTitleLanguages != null || options.TitleLanguages != null);
                    if (options?.MatchMethod != "titleAndAudio" && !implicitCombined)
                    {
                        continue;
                    }

                    // Audio alone can qualify transfers the title check used to protect.
                    var preview = options with { MatchMethod = "audioOnly", KeepTitleLanguages = null, TitleLanguages = null, ConfirmEnabled = false };
                    var json = JsonSerializer.Serialize(preview, JsonSerializerOptions.Web);
                    db.Execute(update, new { row.Id, json }, tx);
                }
            });
        }
    }
}
