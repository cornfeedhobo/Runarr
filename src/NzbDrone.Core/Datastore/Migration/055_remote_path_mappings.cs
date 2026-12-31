using System.Data;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(55)]
    public class AddRemotePathMappings : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("RemotePathMappings")
                .WithColumn("ApplicationId").AsInt32().NotNullable().ForeignKey("Applications", "Id").OnDelete(Rule.Cascade)
                .WithColumn("RemotePath").AsString().NotNullable()
                .WithColumn("RootFolderId").AsInt32().NotNullable().ForeignKey("RootFolders", "Id");

            Create.Index().OnTable("RemotePathMappings").OnColumn("ApplicationId").Ascending().OnColumn("RemotePath").Ascending().WithOptions().Unique();

            // SQLite connections can have foreign key enforcement disabled.
            IfDatabase(ProcessorIdConstants.SQLite).Execute.Sql("""
                CREATE TRIGGER "RemoveApplicationMappings" AFTER DELETE ON "Applications"
                BEGIN
                    DELETE FROM "RemotePathMappings" WHERE "ApplicationId" = OLD."Id";
                END;
                """);
        }
    }
}
