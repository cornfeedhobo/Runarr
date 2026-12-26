using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Radarr;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    public class JobRepositoryFixture : DbTest<JobRepository, Job>
    {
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
