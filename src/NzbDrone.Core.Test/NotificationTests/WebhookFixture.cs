using Moq;
using NUnit.Framework;
using NzbDrone.Core.HealthCheck;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Webhook;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class WebhookFixture : CoreTest<Webhook>
    {
        [Test]
        public void should_send_health_messages_without_generated_links()
        {
            var check = new Core.HealthCheck.HealthCheck(GetType(), HealthCheckResult.Warning, HealthCheckReason.SystemTime, "Clock is out of sync");
            var settings = new WebhookSettings();
            Subject.Definition = new NotificationDefinition { Settings = settings };

            Subject.OnHealthIssue(check);
            Subject.OnHealthRestored(check);

            Mocker.GetMock<IWebhookProxy>().Verify(
                p => p.SendWebhook(It.Is<WebhookHealthPayload>(body => body.Message == check.Message && body.WikiUrl == null), settings),
                Times.Exactly(2));
        }
    }
}
