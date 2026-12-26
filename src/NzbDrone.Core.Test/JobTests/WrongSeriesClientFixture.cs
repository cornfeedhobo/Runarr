using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class WrongSeriesClientFixture
    {
        [TestCase("/downloads/Show", "/downloads/Show/One.mkv.strm", "/tv", true)]
        [TestCase("/downloads/Show (2)", "/downloads/Show (2)/One.mkv", "/tv", true)]
        [TestCase("/downloads/Show.mkv", "/downloads/Show.mkv", "/tv", true)]
        [TestCase("/downloads/Show", "/downloads/Show/../other.mkv", "/tv", false)]
        [TestCase("/downloads/Show", "/downloads/Show2/One.mkv", "/tv", false)]
        [TestCase("/downloads/Show", "/downloads/Show/One.mkv", "/downloads/Show/sub", false)]
        [TestCase("/downloads", "/downloads/One.mkv", "/tv", false)]
        [TestCase(@"C:\Downloads\Show", @"c:\downloads\Show\One.mkv", @"D:\TV", true)]
        [TestCase(@"C:\Downloads\Show", @"c:\downloads\Show\One.mkv", @"c:\downloads", false)]
        public void require_isolated_output(string output, string candidate, string root, bool safe)
        {
            SonarrCleanupClient.Isolated("Show", output, [candidate], [root]).Should().Be(safe);
        }

        [TestCase(HttpStatusCode.NoContent, "accepted")]
        [TestCase(HttpStatusCode.BadRequest, "rejected")]
        [TestCase(HttpStatusCode.NotFound, "conflict")]
        [TestCase(HttpStatusCode.TemporaryRedirect, "conflict")]
        [TestCase(HttpStatusCode.InternalServerError, "unknown")]
        public async Task single_removal(HttpStatusCode status, string expected)
        {
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest r) =>
                new HttpResponse(r, new HttpHeader(), new CookieCollection(), "", statusCode: status));
            var app = new SonarrSettings { BaseUrl = "https://sonarr/prefix/", ApiKey = "secret" };
            var service = new SonarrCleanupClient(client.Object, app);
            var options = new CleanupOptions(ConfirmEnabled: true);
            var result = await service.Remove(17, options, CancellationToken.None);
            result.Outcome.Should().Be(expected);
            result.Failure?.StatusCode.Should().Be(expected == "accepted" ? null : (int)status);
            client.Verify(
                c => c.ExecuteAsync(It.Is<HttpRequest>(r => r.Method == HttpMethod.Delete &&
                r.Url.FullUri == "https://sonarr/prefix/api/v3/queue/17?removeFromClient=true&blocklist=false&skipRedownload=true&changeCategory=false" &&
                !r.AllowAutoRedirect && r.SuppressTrace && !r.LogHttpError && r.RequestTimeout == TimeSpan.FromSeconds(30) &&
                r.Headers["X-Api-Key"] == "secret" && r.ContentData == null)),
                Times.Once);
            Assert.CatchAsync<OperationCanceledException>(async () => await service.Remove(17, options, new CancellationToken(true)));
            client.VerifyNoOtherCalls();
        }
    }
}
