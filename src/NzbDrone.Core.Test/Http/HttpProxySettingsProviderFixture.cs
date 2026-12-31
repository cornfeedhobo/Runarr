using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Common.Http.Dispatchers;
using NzbDrone.Common.Http.Proxy;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Http;
using NzbDrone.Core.Security;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Http
{
    [TestFixture]
    public class HttpProxySettingsProviderFixture : TestBase<HttpProxySettingsProvider>
    {
        private HttpProxySettings GetProxySettings()
        {
            return new HttpProxySettings(ProxyType.Socks5, "localhost", 8080, "*.httpbin.org,google.com,172.16.0.0/12", true, null, null);
        }

        [TestCase("http://eu.httpbin.org/get")]
        [TestCase("http://google.com/get")]
        [TestCase("http://localhost:8654/get")]
        [TestCase("http://172.21.0.1:8989/api/v3/system/status")]
        public void should_bypass_proxy(string url)
        {
            var settings = GetProxySettings();

            Subject.ShouldProxyBeBypassed(settings, new Uri(url)).Should().BeTrue();
        }

        [TestCase("http://google.com.example.org/get")]
        [TestCase("http://anotherhttpbin.org/get")]
        [TestCase("http://bing.com/get")]
        [TestCase("http://172.3.0.1:8989/api/v3/system/status")]
        public void should_not_bypass_proxy(string url)
        {
            var settings = GetProxySettings();

            Subject.ShouldProxyBeBypassed(settings, new Uri(url)).Should().BeFalse();
        }

        [TestCase("media.invalid", false)]
        [TestCase("192.168.0.2", true)]
        public void local_certificate_exception_requires_a_known_address_behind_a_proxy(string host, bool trusted)
        {
            var config = Mocker.GetMock<IConfigService>();
            config.SetupGet(c => c.CertificateValidation).Returns(CertificateValidationType.DisabledForLocalAddresses);
            var validation = new X509CertificateValidationService(config.Object, NLog.LogManager.CreateNullLogger());
            validation.ShouldByPassValidationError(host, null, null, SslPolicyErrors.RemoteCertificateChainErrors, true).Should().Be(trusted);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task dispatch_loopback_only_as_configured(bool bypassLocal)
        {
            using var proxy = new TcpListener(IPAddress.Loopback, 0);
            using var origin = new TcpListener(IPAddress.Loopback, 0);
            proxy.Start();
            origin.Start();
            var config = Mocker.GetMock<IConfigService>();
            config.SetupGet(c => c.ProxyEnabled).Returns(true);
            config.SetupGet(c => c.ProxyHostname).Returns("127.0.0.1");
            config.SetupGet(c => c.ProxyPort).Returns(((IPEndPoint)proxy.LocalEndpoint).Port);
            config.SetupGet(c => c.ProxyBypassLocalAddresses).Returns(bypassLocal);
            Mocker.GetMock<IUserAgentBuilder>().Setup(c => c.GetUserAgent(false)).Returns("Runarr");
            Mocker.SetConstant<IHttpProxySettingsProvider>(Subject);
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());
            var dispatcher = Mocker.Resolve<ManagedHttpDispatcher>();
            var url = $"http://{origin.LocalEndpoint}/ping";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var request = dispatcher.GetResponseAsync(new HttpRequest(url), new CookieContainer());
            using var client = await (bypassLocal ? origin : proxy).AcceptTcpClientAsync(timeout.Token);
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream);
            (await reader.ReadLineAsync(timeout.Token)).Should().Be($"GET {(bypassLocal ? "/ping" : url)} HTTP/1.1");
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n"u8.ToArray(), timeout.Token);
            (await request.WaitAsync(timeout.Token)).StatusCode.Should().Be(HttpStatusCode.OK);
            (bypassLocal ? proxy : origin).Pending().Should().BeFalse();
        }
    }
}
