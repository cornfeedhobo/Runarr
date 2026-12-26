using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Radarr;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class JobRepositoryFixture : DbTest<JobRepository, Job>
    {
        [Test]
        public void cleanup_options_are_validated_and_cleared_on_type_changes()
        {
            var apps = Mocker.GetMock<IApplicationsRepository>();
            var sonarr = new ApplicationDefinition
            {
                Id = 1, Implementation = "Sonarr", Settings = new SonarrSettings { ApiKey = "key" }
            };
            apps.Setup(a => a.All()).Returns([sonarr]);
            var service = new JobService(Subject, apps.Object, Mocker.GetMock<IEventAggregator>().Object, [new RemoveWrongSeriesDownloads(null), new HashedFilenameScan(null)]);
            const string cleanup = RemoveWrongSeriesDownloads.TypeId;
            var job = service.Save(null, "Cleanup", cleanup, [1], null);
            Subject.Get(job.Id).CleanupOptions.Should().Be(new CleanupOptions());
            var options = new CleanupOptions("ignore", "blocklistOnly", true);
            service.Save(job.Id, "Cleanup", cleanup, [1], null, cleanupOptions: options);
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(job.Id, "Bad", cleanup, [1], null, cleanupOptions: new CleanupOptions("other")));
            Assert.Throws<FluentValidation.ValidationException>(() => service.Save(job.Id, "Bad", cleanup, [1], null, cleanupOptions: new CleanupOptions(BlocklistMethod: "other")));
            Subject.Get(job.Id).CleanupOptions.Should().Be(options);
            service.Save(job.Id, "Scan", "hashedFilenames", [1], null);
            Subject.Get(job.Id).CleanupOptions.Should().BeNull();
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
            var service = new JobService(Subject, apps.Object, Mocker.GetMock<IEventAggregator>().Object, [search, new HashedFilenameScan(null)]);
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
