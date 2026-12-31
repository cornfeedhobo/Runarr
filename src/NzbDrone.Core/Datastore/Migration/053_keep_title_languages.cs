using System.Linq;
using System.Text.Json;
using Dapper;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(53)]
    public class KeepTitleLanguages : NzbDroneMigrationBase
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
                    if (options?.TitleLanguages == null)
                    {
                        continue;
                    }

                    var converted = options.Normalized() with { ConfirmEnabled = false };

                    // An old "remove all" selection has no valid nonempty complement. Protect everything until reviewed.
                    if (converted.KeepTitleLanguages is { Length: 0 })
                    {
                        converted = converted with { KeepTitleLanguages = SonarrTitleLanguages.All.Select(l => l.Id).ToArray() };
                    }

                    var json = JsonSerializer.Serialize(converted, JsonSerializerOptions.Web);
                    db.Execute(update, new { row.Id, json }, tx);
                }
            });
        }
    }
}
