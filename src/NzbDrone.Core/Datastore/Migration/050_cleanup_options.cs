using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(50)]
    public class AddCleanupOptions : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Jobs").AddColumn("CleanupOptions").AsString().Nullable();
        }
    }
}
