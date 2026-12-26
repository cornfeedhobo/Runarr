using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ThingiProviderTests
{
    public class ProviderRepositoryFixture : DbTest<ApplicationRepository, ApplicationDefinition>
    {
        [Test]
        public void should_read_write_application_provider()
        {
            var model = Builder<ApplicationDefinition>.CreateNew().BuildNew();
            var sonarrSettings = Builder<SonarrSettings>.CreateNew().Build();
            model.Settings = sonarrSettings;
            Subject.Insert(model);

            var storedProvider = Subject.Single();

            storedProvider.Settings.Should().BeOfType<SonarrSettings>();

            var storedSetting = (SonarrSettings)storedProvider.Settings;

            storedSetting.Should().BeEquivalentTo(sonarrSettings, o => o.IncludingAllRuntimeProperties());
        }
    }
}
