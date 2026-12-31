using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RootFolderTests
{
    public class RootFolderRepositoryFixture : DbTest<RootFolderRepository, RootFolder>
    {
        [Test]
        public void scope_mappings_and_confirmation_to_each_application()
        {
            var apps = Mocker.Resolve<ApplicationRepository>();
            var jobs = Mocker.Resolve<JobRepository>();
            int AddApp(string name) => apps.Insert(new ApplicationDefinition { Name = name, Implementation = "Sonarr", Settings = new SonarrSettings() }).Id;
            Job AddJob(int app) => jobs.Insert(new Job
            {
                Name = "Audio", ApplicationIds = [app], JobType = RemoveLocalizedReleases.TypeId,
                CleanupOptions = new CleanupOptions(ConfirmEnabled: true, MatchMethod: "audioOnly", KeepAudioLanguages: [1])
            });
            var a = AddApp("TV");
            var b = AddApp("Anime");
            var tv = Subject.TryAdd("/tv", "/tv").Value;
            var anime = Subject.TryAdd("/anime", "/anime").Value;
            var one = AddJob(a);
            var two = AddJob(b);
            var mapping = Subject.SaveMapping(null, a, "/data/", tv);
            jobs.Get(one.Id).CleanupOptions.ConfirmEnabled.Should().BeFalse();
            jobs.Get(two.Id).CleanupOptions.ConfirmEnabled.Should().BeTrue();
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
            var fresh = AddJob(a);
            Subject.SaveMapping(mapping.Id, a, "/data", tv);
            jobs.Get(fresh.Id).CleanupOptions.ConfirmEnabled.Should().BeTrue();
            Subject.SaveMapping(mapping.Id, a, "/data", anime);
            jobs.Get(fresh.Id).CleanupOptions.ConfirmEnabled.Should().BeFalse();
            var next = AddJob(a);
            Subject.RemoveMapping(mapping.Id).Should().BeTrue();
            jobs.Get(next.Id).CleanupOptions.ConfirmEnabled.Should().BeFalse();
            apps.Delete(a);
            Subject.Mappings(a).Should().BeEmpty();
            Subject.Mappings(b).Should().ContainSingle();
        }

        [Test]
        public async Task concurrent_last_deletions_serialize_with_confirmation()
        {
            var roots = Subject;
            var jobs = Mocker.Resolve<JobRepository>();
            var pending = Mocker.Resolve<PendingCleanupRepository>();
            var claim = PendingCleanup.Create(new SonarrSettings { BaseUrl = "http://localhost" }, "client", "abc", 1, 1, "ignore");
            pending.Acquire(claim).Should().BeTrue();
            var a = roots.TryAdd("/a", "/a").Value;
            var b = roots.TryAdd("/b", "/b").Value;
            var c = roots.TryAdd("/c", "/c").Value;
            var options = new CleanupOptions("ignore", "blocklistOnly", true, MatchMethod: "audioOnly", KeepAudioLanguages: [1]);
            Job Add(CleanupOptions value) => jobs.Insert(new Job
            {
                Name = "Test", ApplicationIds = [1], JobType = RemoveLocalizedReleases.TypeId, CleanupOptions = value,
                IntervalMinutes = 60, State = JobState.Running
            });
            var audio = Add(options);
            var title = Add(options with { MatchMethod = "titleOnly", KeepTitleLanguages = [3], KeepAudioLanguages = null });
            var preview = Add(options with { ConfirmEnabled = false });
            var edit = Add(options with { ConfirmEnabled = false });
            roots.Remove(c).JobsChanged.Should().BeFalse();
            jobs.Get(audio.Id).Revision.Should().Be(audio.Revision);
            edit.CleanupOptions = options;
            await Task.WhenAll(Task.Run(() => roots.Remove(a)), Task.Run(() => roots.Remove(b)), Task.Run(() =>
            {
                try
                {
                    jobs.TrySave(edit, requireRoot: true).Should().BeTrue();
                }
                catch (FluentValidation.ValidationException)
                {
                    // Deletion won the race.
                }
            }));
            roots.HasItems().Should().BeFalse();
            jobs.Get(edit.Id).CleanupOptions.ConfirmEnabled.Should().BeFalse();
            var saved = jobs.Get(audio.Id);
            saved.CleanupOptions.SameSettings(options with { ConfirmEnabled = false }).Should().BeTrue();
            saved.Revision.Should().Be(audio.Revision + 1);
            saved.State.Should().Be(JobState.Running);
            saved.IntervalMinutes.Should().Be(60);
            saved.ApplicationIds.Should().Equal(1);
            jobs.TrySave(audio).Should().BeFalse();
            jobs.Get(title.Id).Revision.Should().Be(title.Revision);
            jobs.Get(preview.Id).Revision.Should().Be(preview.Revision);
            pending.Exists(claim).Should().BeTrue();
        }

        [Test]
        public void failed_job_read_rolls_back_final_root_deletion()
        {
            var id = Subject.TryAdd("/a", "/a").Value;
            var jobs = Mocker.Resolve<JobRepository>();
            var job = jobs.Insert(new Job { Name = "Test", JobType = RemoveLocalizedReleases.TypeId, ApplicationIds = [1] });
            using (var db = Mocker.Resolve<IMainDatabase>().OpenConnection())
            {
                db.Execute("""UPDATE "Jobs" SET "CleanupOptions" = 'invalid' WHERE "Id" = @Id""", new { job.Id });
            }

            Assert.Catch(() => Subject.Remove(id));
            Subject.HasItems().Should().BeTrue();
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
