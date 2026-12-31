using System;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.LazyLibrarian;
using NzbDrone.Core.Applications.Lidarr;
using NzbDrone.Core.Applications.Mylar;
using NzbDrone.Core.Applications.Radarr;
using NzbDrone.Core.Applications.Readarr;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Applications.Whisparr;

namespace NzbDrone.Core.Test.Applications
{
    [TestFixture]
    public class ApplicationConnectionFixture
    {
        [TestCase(null, null, null, true)]
        [TestCase("client", "https://dav/prefix", "key", true)]
        [TestCase("client", "https://dav", null, false)]
        [TestCase(null, "https://dav", "key", false)]
        [TestCase("client", "https://user@dav", "key", false)]
        [TestCase("client", "https://dav?token=x", "key", false)]
        public void verifier_binding(string name, string url, string key, bool valid)
        {
            var settings = new SonarrSettings { ApiKey = "secret", NzbDavClientName = name, NzbDavBaseUrl = url, NzbDavApiKey = key };
            settings.Validate().IsValid.Should().Be(valid);
        }

        [TestCase("https://streams/media", true)]
        [TestCase("http://dav:3000/view/", true)]
        [TestCase("file:///downloads", false)]
        [TestCase("http://user:pass@streams", false)]
        [TestCase("https://streams/view?downloadKey=secret", false)]
        public void validate_stream_server_independently_of_verifier(string url, bool valid)
        {
            new SonarrSettings { ApiKey = "secret", StrmBaseUrl = url }.Validate().IsValid.Should().Be(valid);
        }

        [TestCase(typeof(Sonarr), "/api/v3/system/status")]
        [TestCase(typeof(Radarr), "/api/v3/system/status")]
        [TestCase(typeof(Whisparr), "/api/v3/system/status")]
        [TestCase(typeof(Lidarr), "/api/v1/system/status")]
        [TestCase(typeof(Readarr), "/api/v1/system/status")]
        [TestCase(typeof(Mylar), "/api?cmd=getVersion&apikey=secret")]
        [TestCase(typeof(LazyLibrarian), "/api?cmd=getVersion&apikey=secret")]
        public void should_only_read_authenticated_status(Type type, string path)
        {
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            var app = (IApplication)Activator.CreateInstance(type, client.Object);
            const string config = """{"baseUrl":"https://localhost/prefix/","apiKey":"secret"}""";
            app.Definition = new ApplicationDefinition { Settings = (IApplicationSettings)Json.Deserialize(config, app.ConfigContract) };
            const string status = """{"version":"9.1.0.0","success":true}""";
            client.Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), new CookieCollection(), status));

            app.Test().IsValid.Should().BeTrue();

            client.Verify(
                c => c.Execute(It.Is<HttpRequest>(r =>
                    r.Method == HttpMethod.Get &&
                    r.Url.FullUri == "https://localhost/prefix" + path &&
                    (path.Contains("apikey=") || r.Headers["X-Api-Key"] == "secret") &&
                    !r.AllowAutoRedirect && !r.LogHttpError && r.SuppressTrace)),
                Times.Once);
            client.VerifyNoOtherCalls();
        }

        [TestCase("{}", HttpStatusCode.OK)]
        [TestCase("not JSON", HttpStatusCode.OK)]
        [TestCase("""{"version":"1.0.0"}""", HttpStatusCode.OK)]
        [TestCase("""{"version":"9.1.0"}""", HttpStatusCode.Redirect)]
        [TestCase("secret", HttpStatusCode.Unauthorized)]
        public void should_fail_closed_without_exposing_remote_content(string content, HttpStatusCode code)
        {
            var client = new Mock<IHttpClient>();
            client.Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), new CookieCollection(), content, statusCode: code));
            var app = new Sonarr(client.Object)
            {
                Definition = new ApplicationDefinition { Settings = new SonarrSettings { ApiKey = "secret" } }
            };

            var result = app.Test();

            result.IsValid.Should().BeFalse();
            result.ToString().Should().NotContain("secret");
        }
    }
}
