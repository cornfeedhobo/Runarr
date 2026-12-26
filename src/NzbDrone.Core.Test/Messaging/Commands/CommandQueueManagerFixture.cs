using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.HealthCheck;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Messaging.Commands
{
    [TestFixture]
    public class CommandQueueManagerFixture : CoreTest<CommandQueueManager>
    {
        [Test]
        public void should_replay_retired_work_as_skipped_alongside_maintenance()
        {
            var retired = new UnknownCommand { ContractName = "ApplicationIndexerSync" };
            var pending = new List<CommandModel>
            {
                new CommandModel { Id = 1, Body = retired },
                new CommandModel { Id = 2, Body = new CheckHealthCommand() }
            };
            Mocker.GetMock<ICommandRepository>().Setup(s => s.Queued()).Returns(pending);

            Subject.Requeue();

            Subject.All().Should().BeEquivalentTo(pending);
            retired.CompletionMessage.Should().Be("Skipped");
            retired.SendUpdatesToClient.Should().BeFalse();
        }

        [SetUp]
        public void Setup()
        {
            var id = 0;
            var commands = new List<CommandModel>();

            Mocker.GetMock<ICommandRepository>()
                  .Setup(s => s.Insert(It.IsAny<CommandModel>()))
                  .Returns<CommandModel>(c =>
                  {
                      c.Id = id + 1;
                      commands.Add(c);
                      id++;

                      return c;
                  });

            Mocker.GetMock<ICommandRepository>()
                  .Setup(s => s.Get(It.IsAny<int>()))
                  .Returns<int>(c =>
                  {
                      return commands.SingleOrDefault(e => e.Id == c);
                  });
        }
    }
}
