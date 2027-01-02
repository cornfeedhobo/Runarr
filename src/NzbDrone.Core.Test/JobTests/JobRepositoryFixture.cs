using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Radarr;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class JobRepositoryFixture : DbTest<JobRepository, Job>
    {
        [Test]
        public void explicit_and_legacy_language_options_share_the_same_rules()
        {
            var legacy = new CleanupOptions(TitleLanguages: [4, 3]).Normalized();
            legacy.KeepTitleLanguages.Should().Contain(1).And.NotContain(3).And.NotContain(4);
            legacy.TitleLanguages.Should().BeNull();
            new CleanupOptions(TitleLanguages: [3], KeepTitleLanguages: [1]).Normalized().ValidLanguages().Should().BeFalse();
            new CleanupOptions(TitleLanguages: [3, 3]).Normalized().ValidLanguages().Should().BeFalse();
            legacy.ValidLanguages().Should().BeTrue();
            (legacy with { MatchMethod = "titleOnly" }).ValidLanguages().Should().BeTrue();
            (legacy with { MatchMethod = "titleAndAudio" }).ValidLanguages().Should().BeFalse();
            (legacy with { MatchMethod = "audioOnly" }).ValidLanguages().Should().BeFalse();
            (legacy with { MatchMethod = "unknown" }).ValidLanguages().Should().BeFalse();
            (legacy with { KeepAudioLanguages = [1], MatchMethod = "titleOnly" }).ValidLanguages().Should().BeFalse();
            new CleanupOptions(KeepAudioLanguages: [1]).ValidLanguages().Should().BeFalse();
            (legacy with { KeepAudioLanguages = [1], MatchMethod = "titleAndAudio" }).ValidLanguages().Should().BeFalse();
            (legacy with { KeepAudioLanguages = [1] }).ValidLanguages().Should().BeFalse();
            new CleanupOptions(KeepAudioLanguages: [1], MatchMethod: "audioOnly").ValidLanguages().Should().BeTrue();
        }

        [Test]
        public void localized_options_round_trip_and_clear_on_type_switch()
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            apps.Setup(a => a.All()).Returns([new ApplicationDefinition { Id = 1, Implementation = "Sonarr", Settings = new SonarrSettings { ApiKey = "key" } }]);
            var service = new JobService(Subject, apps.Object, Mocker.GetMock<IEventAggregator>().Object, [new RemoveLocalizedReleases(null, null, null), new QueueRemoveDownloadsWithHashFilenames(null, null)], Mocker.Resolve<RootFolderRepository>());
            const string type = RemoveLocalizedReleases.TypeId;
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(null, "Local", type, [1], null));
            var job = service.Save(null, "Local", type, [1], null, cleanupOptions: new CleanupOptions(KeepTitleLanguages: [4, 3]));
            Subject.Get(job.Id).CleanupOptions.KeepTitleLanguages.Should().Equal(3, 4);
            var legacy = Subject.Insert(new Job
            {
                Name = "Audio", JobType = type, ApplicationIds = [1], IntervalMinutes = 60,
                CleanupOptions = new CleanupOptions(ConfirmEnabled: true, MatchMethod: "audioOnly", KeepAudioLanguages: [1])
            });
            var preview = legacy.CleanupOptions with { ConfirmEnabled = false };
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(legacy.Id, legacy.Name, type, [1], 30, cleanupOptions: preview));
            service.Save(legacy.Id, legacy.Name, type, [1], 60, cleanupOptions: preview);
            Subject.Get(legacy.Id).CleanupOptions.SameSettings(preview).Should().BeTrue();
            service.Save(job.Id, job.Name, QueueRemoveDownloadsWithHashFilenames.TypeId, [1], null);
            Subject.Get(job.Id).CleanupOptions.Should().Be(new CleanupOptions());
        }

        [TestCase(QueueRemoveDownloadsFromTheWrongSeries.TypeId)]
        [TestCase(QueueRemoveDownloadsWithHashFilenames.TypeId)]
        public void cleanup_options_are_validated_and_reset_when_omitted(string cleanup)
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            var sonarr = new ApplicationDefinition
            {
                Id = 1, Implementation = "Sonarr", Settings = new SonarrSettings { ApiKey = "key" }
            };
            apps.Setup(a => a.All()).Returns([sonarr]);
            var service = new JobService(Subject, apps.Object, Mocker.GetMock<IEventAggregator>().Object, [new QueueRemoveDownloadsFromTheWrongSeries(null, null), new QueueRemoveDownloadsWithHashFilenames(null, null)], Mocker.Resolve<RootFolderRepository>());
            var job = service.Save(null, "Cleanup", cleanup, [1], null);
            Subject.Get(job.Id).CleanupOptions.Should().Be(new CleanupOptions());
            var options = new CleanupOptions("ignore", "blocklistOnly", true);
            service.Save(job.Id, "Cleanup", cleanup, [1], null, cleanupOptions: options);
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(job.Id, "Bad", cleanup, [1], null, cleanupOptions: new CleanupOptions("other")));
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(job.Id, "Bad", cleanup, [1], null, cleanupOptions: new CleanupOptions(BlocklistMethod: "other")));
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(job.Id, "Bad", cleanup, [1], null, cleanupOptions: new CleanupOptions(MatchMethod: "titleOnly")));
            Subject.Get(job.Id).CleanupOptions.Should().Be(options);
            service.Save(job.Id, "Scan", "hashedFilenames", [1], null);
            Subject.Get(job.Id).CleanupOptions.Should().Be(new CleanupOptions());
        }

        [Test]
        public void search_defaults_edits_and_scan_conversion()
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            var radarr = new ApplicationDefinition
            {
                Id = 1, Implementation = "Radarr", Settings = new RadarrSettings { ApiKey = "key", BaseUrl = "http://localhost" }
            };
            apps.Setup(a => a.All()).Returns([radarr]);
            var search = Mock.Of<IJobHandler>(h => h.Type == new JobType("searchMissing", "Search", "Help", new[] { "Radarr" }));
            var service = new JobService(Subject, apps.Object, Mocker.GetMock<IEventAggregator>().Object, [search, new QueueRemoveDownloadsWithHashFilenames(null, null)], Mocker.Resolve<RootFolderRepository>());
            var job = service.Save(null, "Missing", "searchMissing", [1], null);
            job.SearchScope.Should().Be("onePerProvider");
            job.ConcurrentSearches.Should().BeFalse();
            service.Save(job.Id, "Missing", "searchMissing", [1], null, "combined", true);
            Subject.Get(job.Id).ConcurrentSearches.Should().BeTrue();
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(job.Id, "Bad", "searchMissing", [1], null, "Combined"));
            Subject.Get(job.Id).SearchScope.Should().Be("combined");
            service.Save(job.Id, "Scan", "hashedFilenames", [1], null);
            Subject.Get(job.Id).SearchScope.Should().BeNull();
            Subject.Get(job.Id).ConcurrentSearches.Should().BeNull();
        }
    }
}
