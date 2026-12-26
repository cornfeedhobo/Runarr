using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Integration.Test.Client;

namespace NzbDrone.Integration.Test.ApiTests
{
    [TestFixture]
    public class CommandFixture : IntegrationTest
    {
        [TestCase("ApplicationIndexerSync")]
        [TestCase("IndexerDefinitionUpdate")]
        [TestCase("CleanUpHistory")]
        [TestCase("ClearHistory")]
        [TestCase("Unknown")]
        public void should_reject_unknown_commands(string name)
        {
            Commands.InvalidPost(new SimpleCommandResource { Name = name });
        }

        [TestCase("CheckHealth")]
        [TestCase("ApplicationUpdateCheck")]
        public void should_enqueue_known_commands(string name)
        {
            var response = Commands.Post(new SimpleCommandResource { Name = name });

            response.Id.Should().NotBe(0);
        }
    }
}
