using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(47)]
    public class JobTargets : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Jobs")
                .AddColumn("JobType").AsString().NotNullable().WithDefaultValue("hashedFilenames")
                .AddColumn("ApplicationIds").AsString().NotNullable().WithDefaultValue("[]");

            Execute.Sql("""UPDATE "Jobs" SET "ApplicationIds" = '[' || "ApplicationId" || ']'""");
            Delete.Column("ApplicationId").FromTable("Jobs");
        }
    }
}
