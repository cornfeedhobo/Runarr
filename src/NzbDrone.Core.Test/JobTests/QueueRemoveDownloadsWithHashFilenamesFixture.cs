using System.Linq;
using System.Net;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class QueueRemoveDownloadsWithHashFilenamesFixture : HashFilenameJobTest
    {
        [TestCase(true)]
        [TestCase(false)]
        public async Task incomplete_groups_do_not_hide_other_findings(bool sonarr)
        {
            Respond("""
                {"page":1,"pageSize":4,"totalRecords":8,"records":[
                {"id":1,"downloadId":"pack","outputPath":"/private/pack","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":2,"downloadId":"single","outputPath":"/private/single","status":"completed","trackedDownloadState":"importPending","title":"/private/Example"},
                {"id":3,"downloadId":"active","status":"downloading"},
                {"id":4,"downloadId":"empty","outputPath":"/private/empty","status":"completed","trackedDownloadState":"importPending"}]}
                """);
            Respond("""
                {"page":2,"pageSize":4,"totalRecords":8,"records":[
                {"id":5,"downloadId":"pack","outputPath":"/private/pack","status":"completed","trackedDownloadState":"importPending"},
                {"id":6,"downloadId":"gone","outputPath":"/unreachable/gone","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":7,"downloadId":"double","outputPath":"/private/double","status":"COMPLETED","trackedDownloadState":"IMPORTBLOCKED"},
                {"id":8,"downloadId":"readable","outputPath":"/private/readable","status":"completed","trackedDownloadState":"importPending"}]}
                """);
            Respond("""
                [{"path":"/private/pack/0123456789abcdef0123456789abcdef.mkv"},
                 {"path":"/private/pack/Disc2/Episode.mkv"},
                 {"path":"/private/single/0123456789ABCDEF0123456789abcdef.mkv.strm"},
                 {"path":"/private/single/cover.JPG"},
                 {"path":"/private/single2/Unrelated.mkv"},
                 {"path":"/private/double/a/0123456789abcdef0123456789abcdef01234567.mkv"},
                 {"path":"/private/double/0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef.mp4"},
                 {"path":"/private/readable/Readable.mkv"}]
                """);
            Respond("private", HttpStatusCode.NotFound);

            var result = await Run(sonarr);
            result.Counts.Should().Be(new Counts(6, 4, 2, 2));
            result.Findings.Select(f => f.Reference).Should().Equal("single", "double");
            result.Findings[0].Title.Should().Be("Example");
            result.Findings[0].Filenames.Should().Equal("0123456789ABCDEF0123456789abcdef.mkv.strm");
            result.Findings[1].Filenames.Should().HaveCount(2);
            result.Unchecked.Select(f => f.Reason).Should().Equal("noCandidates", "invalidResponse");
            Requests.Skip(2).Select(r => r.Url.FullUri).Should().Equal(
                "https://localhost/prefix/api/v3/filesystem/mediafiles?path=%2Fprivate",
                "https://localhost/prefix/api/v3/filesystem/mediafiles?path=%2Funreachable");
        }

        [Test]
        public async Task skip_unsafe_references_and_invalid_or_conflicting_output_paths()
        {
            Respond("""
                {"page":1,"pageSize":100,"totalRecords":7,"records":[
                {"id":1,"status":"completed","trackedDownloadState":"importBlocked"},
                {"id":2,"downloadId":"private/id","status":"completed","trackedDownloadState":"importPending"},
                {"id":3,"downloadId":"empty","status":"completed","trackedDownloadState":"importPending"},
                {"id":4,"downloadId":"relative","outputPath":"/dl/../folder","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":5,"downloadId":"root","outputPath":"/folder","status":"completed","trackedDownloadState":"importPending"},
                {"id":6,"downloadId":"mixed","outputPath":"/dl/a","status":"completed","trackedDownloadState":"importPending"},
                {"id":7,"downloadId":"mixed","outputPath":"/dl/b","status":"completed","trackedDownloadState":"importPending"}]}
                """);
            var result = await Run();
            result.Unchecked.Select(f => f.Reference).Should().Equal("1", "2", "empty", "relative", "root", "mixed");
            result.Unchecked.Take(2).Should().OnlyContain(f => f.Reason == "missingDownloadId");
            result.Unchecked.Skip(2).Should().OnlyContain(f => f.Reason == "invalidOutputPath");
            result.Counts.Should().Be(new Counts(6, 0, 0, 6));
            Requests.Should().ContainSingle();
        }

        [TestCase("null")]
        [TestCase("{}")]
        [TestCase("""{"path":"/downloads2/other.mkv"}""")]
        [TestCase("""{"path":"/downloads/a/../bad.mkv"}""")]
        public async Task corrupt_listing_skips_all_siblings_without_retrying(string bad)
        {
            Respond("""
                {"page":1,"pageSize":100,"totalRecords":2,"records":[
                {"id":1,"downloadId":"a","outputPath":"/downloads/a","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":2,"downloadId":"b","outputPath":"/downloads/b","status":"completed","trackedDownloadState":"importBlocked"}]}
                """);
            Respond($$"""[{"path":"/downloads/a/0123456789abcdef0123456789abcdef.mkv"},{{bad}}]""");
            var result = await Run();
            result.Counts.Should().Be(new Counts(2, 0, 0, 2));
            result.Unchecked.Should().OnlyContain(f => f.Reason == "incompleteCandidates");
            Requests.Should().HaveCount(2);
        }

        [Test]
        public async Task match_windows_folders_and_single_file_outputs_in_one_listing()
        {
            Respond("""
                {"page":1,"pageSize":100,"totalRecords":2,"records":[
                {"id":1,"downloadId":"folder","outputPath":"C:\\Downloads\\Show\\","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":2,"downloadId":"file","outputPath":"c:/downloads/0123456789abcdef0123456789abcdef.mkv.strm","status":"completed","trackedDownloadState":"importBlocked"}]}
                """);
            Respond("""
                [{"path":"c:/DOWNLOADS/show/sub/0123456789abcdef0123456789abcdef.MKV.STRM"},
                 {"path":"C:\\Downloads\\0123456789abcdef0123456789abcdef.mkv.strm"}]
                """);
            (await Run()).Counts.Should().Be(new Counts(2, 2, 2, 0));
            Requests.Should().HaveCount(2);
        }

        [TestCase(32, true)]
        [TestCase(40, true)]
        [TestCase(64, true)]
        [TestCase(31, false)]
        [TestCase(41, false)]
        public void checks_the_entire_stem(int length, bool matches)
        {
            var hash = new string('A', length);
            QueueRemoveDownloadsWithHashFilenames.IsHashName(hash + ".mkv").Should().Be(matches);
            QueueRemoveDownloadsWithHashFilenames.IsHashName(hash + ".1080p.mkv.strm").Should().Be(matches);
            QueueRemoveDownloadsWithHashFilenames.IsHashName(hash).Should().Be(matches);
            QueueRemoveDownloadsWithHashFilenames.IsHashName("Title." + hash + ".mkv.strm").Should().BeFalse();
            QueueRemoveDownloadsWithHashFilenames.IsHashName(hash[1..] + "g.mp4").Should().BeFalse();
        }

        [TestCase(@"C:\downloads\Readable.mkv", "Readable.mkv")]
        [TestCase("/0123456789abcdef0123456789abcdef/Show.S01E01.mkv", "Show.S01E01.mkv")]
        public void ignores_directories(string path, string name)
        {
            QueueRemoveDownloadsWithHashFilenames.Leaf(path).Should().Be(name);
        }
    }
}
