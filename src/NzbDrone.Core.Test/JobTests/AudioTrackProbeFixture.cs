using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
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
                (await AudioTrackProbe.Read(path, CancellationToken.None)).Should().BeEmpty();
            }
            finally
            {
                folder.Delete(true);
            }
        }

        [Test]
        public async Task ignore_pointers_and_invalid_media()
        {
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                var media = Path.Combine(folder.FullName, "invalid.mkv");
                File.WriteAllText(media, "invalid");
                (await AudioTrackProbe.Read(media, CancellationToken.None, Path.Combine(folder.FullName, "missing"), 1000)).Should().BeEmpty();
                (await AudioTrackProbe.Read(media, CancellationToken.None, "ffprobe", 1)).Should().BeEmpty();
                if (!System.OperatingSystem.IsWindows())
                {
                    var link = File.CreateSymbolicLink(Path.Combine(folder.FullName, "link.mkv"), media);
                    AudioTrackProbe.UnderRoot(link.FullName, [folder.FullName]).Should().BeFalse();
                }

                foreach (var file in new[] { "test.mkv.strm", "not media.mkv" })
                {
                    var path = Path.Combine(folder.FullName, file);
                    File.WriteAllText(path, "invalid");
                    (await AudioTrackProbe.Read(path, CancellationToken.None)).Should().BeEmpty();
                }
            }
            finally
            {
                folder.Delete(true);
            }
        }
    }
}
