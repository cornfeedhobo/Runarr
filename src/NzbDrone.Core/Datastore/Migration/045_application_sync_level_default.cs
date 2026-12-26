using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(45)]
    public class ApplicationSyncLevelDefault : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // Keep historical values while allowing new connections to omit the retired column.
            Alter.Column("SyncLevel").OnTable("Applications").AsInt32().NotNullable().WithDefaultValue(0);
        }
    }
}
