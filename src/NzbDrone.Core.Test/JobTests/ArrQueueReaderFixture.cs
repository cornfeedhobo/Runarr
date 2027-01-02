using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Radarr;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    public abstract class HashFilenameJobTest
    {
        protected readonly List<HttpRequest> Requests = new();
        private readonly Queue<(string Body, HttpStatusCode Status)> _responses = new();
        protected QueueRemoveDownloadsWithHashFilenames Handler;

        [SetUp]
        public void Setup()
        {
            Requests.Clear();
            _responses.Clear();
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest request) =>
            {
                Requests.Add(request);
                var response = _responses.Dequeue();
                return new HttpResponse(request, new HttpHeader(), new CookieCollection(), response.Body, statusCode: response.Status);
            });
            Handler = new QueueRemoveDownloadsWithHashFilenames(client.Object, null);
        }

        protected void Respond(string body, HttpStatusCode status = HttpStatusCode.OK) => _responses.Enqueue((body, status));

        protected async Task<AppEvidence> Run(bool sonarr = true)
        {
            IApplicationSettings settings = sonarr
                ? new SonarrSettings { BaseUrl = "https://localhost/prefix/", ApiKey = "secret" }
                : new RadarrSettings { BaseUrl = "https://localhost/prefix/", ApiKey = "secret" };
            var attempt = new AppEvidence();
            await Handler.Execute(settings, attempt, new AppJobContext([], () => true), CancellationToken.None);
            return attempt;
        }
    }

    [TestFixture]
    public class ArrQueueReaderFixture : HashFilenameJobTest
    {
        [TestCase(true, "includeUnknownSeriesItems")]
        [TestCase(false, "includeUnknownMovieItems")]
        public async Task should_group_across_pages_before_listing_media(bool sonarr, string flag)
        {
            Respond("""{"page":1,"pageSize":1,"totalRecords":2,"records":[{"id":1,"downloadId":"a&b","outputPath":"/data/a&b/Release","status":"completed","trackedDownloadState":"importBlocked"}]}""");
            Respond("""{"page":2,"pageSize":1,"totalRecords":2,"records":[{"id":2,"downloadId":"a&b","outputPath":"/data/a&b/Release","status":"completed","trackedDownloadState":"importBlocked"}]}""");
            Respond("""[{"path":"/data/a&b/Release/0123456789abcdef0123456789abcdef.mkv"},{"path":"/data/a&b/Release/subtitle.srt"}]""");

            var result = await Run(sonarr);
            result.Counts.Should().Be(new Counts(1, 1, 1, 0));
            result.Findings[0].Filenames.Should().Equal("0123456789abcdef0123456789abcdef.mkv");
            Requests.Should().HaveCount(3);
            Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get && r.Headers["X-Api-Key"] == "secret" &&
                r.RequestTimeout == TimeSpan.FromSeconds(30) && r.SuppressTrace && !r.LogHttpError && !r.AllowAutoRedirect);
            Requests[0].Url.FullUri.Should().StartWith("https://localhost/prefix/api/v3/queue?page=1&").And.Contain(flag + "=true");
            Requests[1].Url.FullUri.Should().Contain("page=2&");
            Requests[2].Url.FullUri.Should().Be("https://localhost/prefix/api/v3/filesystem/mediafiles?path=%2Fdata%2Fa%26b");
        }

        [TestCase(HttpStatusCode.Unauthorized, "credentialsRejected")]
        [TestCase(HttpStatusCode.Forbidden, "credentialsRejected")]
        [TestCase(HttpStatusCode.Redirect, "invalidResponse")]
        [TestCase(HttpStatusCode.InternalServerError, "invalidResponse")]
        [TestCase(HttpStatusCode.OK, "invalidResponse")]
        public async Task the_same_error_fails_the_queue_but_only_skips_a_listing(HttpStatusCode status, string reason)
        {
            Respond("/private/secret", status);
            Assert.ThrowsAsync<ScanException>(() => Run()).Message.Should().Be(reason);

            Respond("""{"page":1,"pageSize":1,"totalRecords":1,"records":[{"id":1,"downloadId":"abc","outputPath":"/dl/abc","status":"completed","trackedDownloadState":"importPending"}]}""");
            Respond("/private/secret", status);
            var attempt = await Run();
            attempt.Unchecked.Should().ContainSingle().Which.Reason.Should().Be(reason);
            Requests.Should().HaveCount(3);
        }

        [TestCase(WebExceptionStatus.Timeout, "timeout")]
        [TestCase(WebExceptionStatus.ConnectFailure, "unreachable")]
        [TestCase(WebExceptionStatus.TrustFailure, "unreachable")]
        [TestCase(WebExceptionStatus.ReceiveFailure, "invalidResponse")]
        public void transport_errors_are_safe(WebExceptionStatus status, string reason)
        {
            var client = new Mock<IHttpClient>();
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ThrowsAsync(new WebException("private-secret", status));
            Handler = new QueueRemoveDownloadsWithHashFilenames(client.Object, null);
            Assert.ThrowsAsync<ScanException>(() => Run()).Message.Should().Be(reason);
        }

        [TestCase(1, 2, 2, "new")]
        [TestCase(2, 3, 2, "new")]
        [TestCase(2, 2, 1, "new")]
        [TestCase(2, 2, 2, "a")]
        public void inconsistent_page_two_discards_the_queue_without_listing_media(int page, int total, int id, string downloadId)
        {
            Respond("""{"page":1,"pageSize":1,"totalRecords":2,"records":[{"id":1,"downloadId":"a","status":"completed","trackedDownloadState":"importPending"}]}""");
            Respond($$"""{"page":{{page}},"pageSize":1,"totalRecords":{{total}},"records":[{"id":{{id}},"downloadId":"{{downloadId}}","status":"downloading"}]}""");
            Assert.ThrowsAsync<ScanException>(() => Run()).Message.Should().Be("incompleteQueue");
            Requests.Should().HaveCount(2);
        }

        [TestCase("""{"page":1,"pageSize":1,"totalRecords":2,"records":[]}""", "incompleteQueue")]
        [TestCase("""{"page":1,"pageSize":1,"records":[]}""", "invalidResponse")]
        [TestCase("""{"page":1,"pageSize":1,"totalRecords":1,"records":[{"id":1,"status":"completed"}]}""", "invalidResponse")]
        public void malformed_queue_is_not_a_successfulScan(string json, string reason)
        {
            Respond(json);
            Assert.ThrowsAsync<ScanException>(() => Run()).Message.Should().Be(reason);
        }

        [Test]
        public async Task empty_queue_has_no_candidates()
        {
            Respond("""{"page":1,"pageSize":100,"totalRecords":0,"records":[]}""");
            (await Run()).Counts.Should().Be(new Counts(0, 0, 0, 0));
            Requests.Should().HaveCount(1);
        }
    }
}
