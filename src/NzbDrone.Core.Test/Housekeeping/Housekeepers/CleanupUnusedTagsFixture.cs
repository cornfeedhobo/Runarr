using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Housekeeping.Housekeepers;
using NzbDrone.Core.Tags;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Housekeeping.Housekeepers
{
    [TestFixture]
    public class CleanupUnusedTagsFixture : DbTest<CleanupUnusedTags, Tag>
    {
        [Test]
        public void should_delete_unused_tags()
        {
            var tags = Builder<Tag>.CreateListOfSize(2)
                .All()
                .With(x => x.Id = 0)
                .BuildList();

            Db.InsertMany(tags);
            Subject.Clean();
            AllStoredModels.Should().BeEmpty();
        }

        [Test]
        public void should_not_delete_used_tags()
        {
            var tags = Builder<Tag>
                .CreateListOfSize(2)
                .All()
                .With(x => x.Id = 0)
                .BuildList();

            Db.InsertMany(tags);

            var settings = Builder<SonarrSettings>.CreateNew().Build();

            var applications = Builder<ApplicationDefinition>.CreateListOfSize(2)
                .All()
                .With(x => x.Id = 0)
                .With(x => x.Settings = settings)
                .With(v => v.Tags.Add(tags[0].Id))
                .BuildList();
            Db.InsertMany(applications);

            Subject.Clean();
            AllStoredModels.Should().HaveCount(1);
        }
    }
}
