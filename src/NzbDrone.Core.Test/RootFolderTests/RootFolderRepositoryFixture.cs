using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RootFolderTests
{
    public class RootFolderRepositoryFixture : DbTest<RootFolderRepository, RootFolder>
    {
        [Test]
        public void scope_mappings_to_each_application()
        {
            var apps = Mocker.Resolve<ApplicationRepository>();
            int AddApp(string name) => apps.Insert(new ApplicationDefinition { Name = name, Implementation = "Sonarr", Settings = new SonarrSettings() }).Id;
            var a = AddApp("TV");
            var b = AddApp("Anime");
            var tv = Subject.TryAdd("/tv", "/tv").Value;
            var anime = Subject.TryAdd("/anime", "/anime").Value;
            var mapping = Subject.SaveMapping(null, a, "/data/", tv);
            Subject.SaveMapping(null, b, "/data", anime);
            Subject.SaveMapping(null, a, "/data/new", anime);
            Subject.SaveMapping(null, a, @"D:\Downloads", tv);
            string Resolve(int id, string path) => RemotePathMapping.Resolve(path, Subject.Mappings(id));
            Resolve(a, "/data/Show.mkv").Should().Be(System.IO.Path.Join("/tv", "Show.mkv"));
            Resolve(b, "/data/Show.mkv").Should().Be(System.IO.Path.Join("/anime", "Show.mkv"));
            Resolve(a, "/data/new/Show.mkv").Should().Be(System.IO.Path.Join("/anime", "Show.mkv"));
            Resolve(a, @"d:\downloads\Show.mkv").Should().Be(System.IO.Path.Join("/tv", "Show.mkv"));
            Resolve(a, "/database/Show.mkv").Should().BeNull();
            Resolve(a, "/data/../tv/Show.mkv").Should().BeNull();
            Resolve(a, "/data//Show.mkv").Should().BeNull();
            Subject.SaveMapping(mapping.Id, a, "/data", anime);
            Subject.RemoveMapping(mapping.Id).Should().BeTrue();
            apps.Delete(a);
            Subject.Mappings(a).Should().BeEmpty();
            Subject.Mappings(b).Should().ContainSingle();
        }

        [Test]
        public async Task only_one_insert_wins_for_the_same_key()
        {
            var repo = Subject;
            var ids = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => repo.TryAdd("/TV", "/TV"))));
            ids.Single(id => id.HasValue).Should().BePositive();
            ids.Single(id => !id.HasValue).Should().BeNull();
            StoredModel.Path.Should().Be("/TV");
            StoredModel.PathKey.Should().Be("/TV");
            repo.TryAdd("/Movies", "/Movies").Should().BePositive();
            repo.All().Should().HaveCount(2);
        }

        [Test]
        public void other_constraints_are_not_duplicates()
        {
            Action insert = () => Subject.TryAdd(null, "/key");
            insert.Should().Throw<System.Data.Common.DbException>();
        }
    }
}
