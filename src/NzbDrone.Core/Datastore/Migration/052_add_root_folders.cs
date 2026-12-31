using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(52)]
    public class AddRootFolders : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("RootFolders")
                .WithColumn("Path").AsString().NotNullable()
                .WithColumn("PathKey").AsString().NotNullable().Unique();
        }
    }
}
