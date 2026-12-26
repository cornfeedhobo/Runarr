using System;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class AddJobsFixture : MigrationTest<AddJobs>
    {
        [Test]
        public void should_add_empty_jobs_and_preserve_existing_connections()
        {
            using var db = WithDapperMigrationTestDb(m =>
            {
                m.Insert.IntoTable("Applications").Row(new { Name = "Home", Implementation = "Sonarr" });
                m.Insert.IntoTable("ScheduledTasks").Row(new { TypeName = "Health", Interval = 5, LastExecution = DateTime.UtcNow });
                m.Insert.IntoTable("Commands").Row(new { Name = "Check", Body = "{}", Priority = 1, Status = 1, QueuedAt = DateTime.UtcNow, Trigger = 0 });
            });

            db.ExecuteScalar<int>("SELECT COUNT(*) FROM \"Jobs\"").Should().Be(0);
            db.QuerySingle<string>("SELECT \"Name\" FROM \"Applications\"").Should().Be("Home");
            db.QuerySingle<string>("SELECT \"TypeName\" FROM \"ScheduledTasks\"").Should().Be("Health");
            db.QuerySingle<string>("SELECT \"Name\" FROM \"Commands\"").Should().Be("Check");
        }
    }
}
