using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(51)]
    public class AddPendingCleanup : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.Table("PendingCleanup")
                .WithColumn("TransferKey").AsString(64).PrimaryKey()
                .WithColumn("DownloadId").AsString(128).NotNullable()
                .WithColumn("SonarrKey").AsString(64).NotNullable()
                .WithColumn("ApplicationId").AsInt32().NotNullable()
                .WithColumn("RunId").AsInt32().NotNullable()
                .WithColumn("CreatedAt").AsDateTimeOffset().NotNullable()
                .WithColumn("RemovalMethod").AsString().NotNullable()
                .WithColumn("VerifierBound").AsBoolean().NotNullable();

            Create.Index().OnTable("PendingCleanup").OnColumn("ApplicationId").Ascending().OnColumn("DownloadId").Ascending().WithOptions().Unique();
        }
    }
}
