using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(49)]
    public class SearchSettings : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Jobs")
                .AddColumn("SearchScope").AsString().Nullable()
                .AddColumn("ConcurrentSearches").AsBoolean().Nullable();
        }
    }
}
