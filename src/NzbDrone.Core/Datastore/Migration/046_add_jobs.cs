using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(46)]
    public class AddJobs : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("Jobs")
                .WithColumn("Name").AsString().NotNullable()
                .WithColumn("ApplicationId").AsInt32().NotNullable()
                .WithColumn("IntervalMinutes").AsInt32().Nullable()
                .WithColumn("NextDueUtc").AsDateTimeOffset().Nullable()
                .WithColumn("State").AsInt32().NotNullable()
                .WithColumn("LatestAttempt").AsString().Nullable()
                .WithColumn("Revision").AsInt64().NotNullable();
        }
    }
}
