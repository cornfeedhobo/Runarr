using System;
using System.Data.Common;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class ApplicationSyncLevelDefaultFixture : MigrationTest<ApplicationSyncLevelDefault>
    {
        [Test]
        public void should_preserve_connections_and_allow_inserts_without_sync_level()
        {
            var providers = new[] { "Sonarr", "Radarr", "Lidarr", "Readarr", "Whisparr", "Mylar", "LazyLibrarian" };
            const string settings = """{"baseUrl":"https://localhost/app","apiKey":"test-key","syncCategories":[1]}""";
            using var db = WithDapperMigrationTestDb(c =>
            {
                for (var i = 0; i < providers.Length; i++)
                {
                    c.Insert.IntoTable("Applications").Row(new
                    {
                        Name = providers[i],
                        Implementation = providers[i],
                        ConfigContract = providers[i] + "Settings",
                        Settings = settings,
                        Tags = "[1]",
                        SyncLevel = i % 3
                    });
                }
            });

            const string insert = """INSERT INTO "Applications" ("Name", "Implementation") VALUES ('New', 'Radarr')""";
            db.Execute(insert);

            db.Query<int>("""SELECT "Id" FROM "Applications" ORDER BY "Id" """).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8);
            db.Query<int>("""SELECT "SyncLevel" FROM "Applications" ORDER BY "Id" """).Should().Equal(0, 1, 2, 0, 1, 2, 0, 0);
            const string retained = """
                SELECT "Name" FROM "Applications"
                WHERE "Tags" = '[1]' AND "Settings" = @settings AND "Name" = "Implementation"
                ORDER BY "Id"
                """;
            db.Query<string>(retained, new { settings }).Should().Equal(providers);

            Action duplicate = () => db.Execute(insert);
            duplicate.Should().Throw<DbException>();
        }
    }
}
