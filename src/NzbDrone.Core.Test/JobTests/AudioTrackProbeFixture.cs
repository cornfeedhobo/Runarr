using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http.Proxy;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class AudioTrackProbeFixture
    {
        [TestCase("spa", "Spanish 5.1", 3)]
        [TestCase(null, "Español", 3)]
        [TestCase("und", "English DTS-HD MA 5.1", 1)]
        [TestCase("eng", "Spanish", 0)]
        [TestCase("en-US", "Spanish", 0)]
        [TestCase("spa", "EN / ES", 0)]
        [TestCase("mul", "Spanish", 0)]
        [TestCase("en-US", "Surround", 1)]
        [TestCase("spa", "Español Latino", 34)]
        [TestCase("pt-BR", "Portuguese (Brazil)", 33)]
        [TestCase("jpn", null, 8)]
        [TestCase(null, "English / Spanish", 0)]
        [TestCase(null, "NotEnglish", 0)]
        [TestCase("und", null, 0)]
        public void resolve_audio_language(string language, string title, int expected)
        {
            AudioTrackProbe.Language(language, title).Should().Be(expected);
        }

        [TestCase(ProxyType.Http)]
        [TestCase(ProxyType.Socks4)]
        [TestCase(ProxyType.Socks5)]
        public async Task send_stream_hostname_to_proxy(ProxyType type)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var proxy = new HttpProxySettings(type, "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "", false);
            var provider = new Mock<IHttpProxySettingsProvider>();
            const string url = "https://media.invalid/view/episode.mkv";
            provider.Setup(p => p.GetProxySettings(new Uri(url))).Returns((proxy, false));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                var pointer = Path.Combine(folder.FullName, "episode.strm");
                File.WriteAllText(pointer, url);
                var read = AudioTrackProbe.Read(pointer, timeout.Token, provider.Object, "https://media.invalid/view/");
                using var client = await listener.AcceptTcpClientAsync(timeout.Token);
                using var stream = client.GetStream();
                if (type == ProxyType.Socks5)
                {
                    var greeting = new byte[3];
                    await stream.ReadExactlyAsync(greeting, timeout.Token);
                    greeting.Should().Equal(5, 1, 0);
                    await stream.WriteAsync(new byte[] { 5, 0 }, timeout.Token);
                }

                var expected = type switch
                {
                    ProxyType.Socks4 => [4, 1, 1, 187, 0, 0, 0, 1, 0, .. "media.invalid\0"u8],
                    ProxyType.Socks5 => [5, 1, 0, 3, 13, .. "media.invalid"u8, 1, 187],
                    _ => "CONNECT media.invalid:443 HTTP/1.1\r\n"u8.ToArray()
                };
                var actual = new byte[expected.Length];
                await stream.ReadExactlyAsync(actual, timeout.Token);
                actual.Should().Equal(expected);
                client.Close();
                (await read).Languages.Should().BeEmpty();
            }
            finally
            {
                folder.Delete(true);
            }
        }

        [TestCase("https://dav/base/view/.ids/a/b?downloadKey=token&extension=mkv", true)]
        [TestCase("https://dav/base/view/movie%20name.mp4", true)]
        [TestCase("https://dav/base/view/episode\nhttps://dav/base/view/second", false)]
        [TestCase("https://dav/base/viewer/episode", false)]
        [TestCase("https://dav/base/view/../api", false)]
        [TestCase("https://dav/base/view/..%2fapi", false)]
        [TestCase("https://dav/base/view/episode#foo", false)]
        [TestCase("https://user:password@dav/base/view/episode", false)]
        [TestCase("https://dav.example/base/view/episode", false)]
        [TestCase("https://dav:8080/base/view/episode", false)]
        [TestCase("http://dav/base/view/episode", false)]
        [TestCase("file:///base/view/episode", false)]
        public void restrict_streams_to_the_trusted_server_and_path(string text, bool allowed)
        {
            (AudioTrackProbe.StreamUrl(text, "https://dav/base/view") != null).Should().Be(allowed);
            AudioTrackProbe.StreamUrl(text, null).Should().BeNull();
        }

        [Test]
        public void restrict_files_to_configured_paths()
        {
            var temp = Directory.CreateTempSubdirectory();
            try
            {
                var root = temp.CreateSubdirectory("media").FullName;
                var other = temp.CreateSubdirectory("media2").FullName;
                var file = Path.Combine(root, "sample.mkv");
                var outside = Path.Combine(other, "sample.mkv");
                File.WriteAllText(file, "test");
                File.WriteAllText(outside, "test");
                AudioTrackProbe.UnderRoot(file, [root]).Should().BeTrue();
                AudioTrackProbe.UnderRoot(outside, [root]).Should().BeFalse();
                AudioTrackProbe.UnderRoot(file, []).Should().BeFalse();
                AudioTrackProbe.UnderRoot(Path.Combine(root, "..", "media", "sample.mkv"), [root]).Should().BeFalse();
                if (!System.OperatingSystem.IsWindows())
                {
                    var link = Directory.CreateSymbolicLink(Path.Combine(root, "link"), other);
                    AudioTrackProbe.UnderRoot(Path.Combine(link.FullName, "sample.mkv"), [root]).Should().BeFalse();
                }
            }
            finally
            {
                temp.Delete(true);
            }
        }

        [Test]
        public async Task video_without_audio_has_no_identifiable_tracks()
        {
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                var path = Path.Combine(folder.FullName, "silent.mkv");
                using var process = Process.Start(new ProcessStartInfo("ffmpeg")
                {
                    UseShellExecute = false,
                    ArgumentList = { "-v", "error", "-f", "lavfi", "-i", "color=size=16x16", "-frames:v", "1", "-c:v", "ffv1", path }
                });
                process.WaitForExit(5000).Should().BeTrue();
                process.ExitCode.Should().Be(0);
                (await AudioTrackProbe.Read(path, CancellationToken.None, null)).Languages.Should().BeEmpty();
            }
            finally
            {
                folder.Delete(true);
            }
        }

        [Test]
        public async Task ignore_invalid_media_and_untrusted_pointers()
        {
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                var media = Path.Combine(folder.FullName, "invalid.mkv");
                File.WriteAllText(media, "invalid");
                (await AudioTrackProbe.Read(media, CancellationToken.None, null, null, Path.Combine(folder.FullName, "missing"), 1000)).Languages.Should().BeEmpty();
                (await AudioTrackProbe.Read(media, CancellationToken.None, null, null, "ffprobe", 1)).Languages.Should().BeEmpty();
                if (!System.OperatingSystem.IsWindows())
                {
                    var link = File.CreateSymbolicLink(Path.Combine(folder.FullName, "link.mkv"), media);
                    AudioTrackProbe.UnderRoot(link.FullName, [folder.FullName]).Should().BeFalse();
                }

                foreach (var file in new[] { "test.mkv.strm", "not media.mkv" })
                {
                    var path = Path.Combine(folder.FullName, file);
                    File.WriteAllText(path, "invalid");
                    (await AudioTrackProbe.Read(path, CancellationToken.None, null)).Languages.Should().BeEmpty();
                }
            }
            finally
            {
                folder.Delete(true);
            }
        }
    }
}
