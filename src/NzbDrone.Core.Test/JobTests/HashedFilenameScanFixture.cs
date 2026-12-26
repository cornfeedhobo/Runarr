using System.Linq;
using System.Net;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class HashedFilenameScanFixture : ScanTest
    {
        [TestCase(true)]
        [TestCase(false)]
        public async Task incomplete_groups_do_not_hide_other_findings(bool sonarr)
        {
            Respond("""
                {"page":1,"pageSize":4,"totalRecords":8,"records":[
                {"id":1,"downloadId":"pack","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":2,"downloadId":"single","status":"completed","trackedDownloadState":"importPending","title":"/private/Example"},
                {"id":3,"downloadId":"active","status":"downloading"},
                {"id":4,"downloadId":"empty","status":"completed","trackedDownloadState":"importPending"}]}
                """);
            Respond("""
                {"page":2,"pageSize":4,"totalRecords":8,"records":[
                {"id":5,"downloadId":"pack","status":"completed","trackedDownloadState":"importPending"},
                {"id":6,"downloadId":"gone","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":7,"downloadId":"double","status":"COMPLETED","trackedDownloadState":"IMPORTBLOCKED"},
                {"id":8,"downloadId":"readable","status":"completed","trackedDownloadState":"importPending"}]}
                """);
            Respond("""[{"path":"0123456789abcdef0123456789abcdef.mkv"},{"path":"Episode.mkv"}]""");
            Respond("""[{"path":"C:\\private\\0123456789ABCDEF0123456789abcdef.mkv","rejections":[{}]},{"path":"cover.jpg"}]""");
            Respond("[]");
            Respond("private", HttpStatusCode.NotFound);
            Respond("""[{"relativePath":"a/0123456789abcdef0123456789abcdef01234567.mkv"},{"path":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef.mp4"}]""");
            Respond("""[{"path":"Readable.mkv"}]""");

            var result = await Run(sonarr);
            result.Counts.Should().Be(new Counts(6, 4, 2, 2));
            result.Findings.Select(f => f.Reference).Should().Equal("single", "double");
            result.Findings[0].Title.Should().Be("Example");
            result.Findings[0].Filenames.Should().Equal("0123456789ABCDEF0123456789abcdef.mkv");
            result.Findings[1].Filenames.Should().HaveCount(2);
            result.Unchecked.Select(f => f.Reason).Should().Equal("noCandidates", "invalidResponse");
            Requests.Skip(2).Select(r => r.Url.FullUri).Should().Equal(new[] { "pack", "single", "empty", "gone", "double", "readable" }
                .Select(id => $"https://localhost/prefix/api/v3/manualimport?downloadId={id}&filterExistingFiles=true"));
        }

        [Test]
        public async Task skip_unsafe_references_and_incomplete_previews()
        {
            Respond("""
                {"page":1,"pageSize":100,"totalRecords":5,"records":[
                {"id":1,"status":"completed","trackedDownloadState":"importBlocked"},
                {"id":2,"downloadId":"private/id","status":"completed","trackedDownloadState":"importPending"},
                {"id":3,"downloadId":"empty","status":"completed","trackedDownloadState":"importPending"},
                {"id":4,"downloadId":"wrong","status":"completed","trackedDownloadState":"importBlocked"},
                {"id":5,"downloadId":"missing","status":"completed","trackedDownloadState":"importPending"}]}
                """);
            Respond("""[{"path":"captions.srt"}]""");
            Respond("""[{"path":"file.mkv","downloadId":"other"}]""");
            Respond("""[{"path":"0123456789abcdef0123456789abcdef.mkv"},{"name":"not a filename"}]""");
            var result = await Run();
            result.Unchecked.Select(f => f.Reference).Should().Equal("1", "2", "empty", "wrong", "missing");
            result.Unchecked.Select(f => f.Reason).Should().Equal("missingDownloadId", "missingDownloadId", "noCandidates", "incompleteCandidates", "incompleteCandidates");
            result.Counts.Should().Be(new Counts(5, 0, 0, 5));
            Requests.Should().HaveCount(4);
        }

        [TestCase(32, true)]
        [TestCase(40, true)]
        [TestCase(64, true)]
        [TestCase(31, false)]
        [TestCase(41, false)]
        public void checks_the_entire_stem(int length, bool matches)
        {
            var hash = new string('A', length);
            HashedFilenameScan.IsHashName(hash + ".mkv").Should().Be(matches);
            HashedFilenameScan.IsHashName(hash + ".1080p.mkv").Should().BeFalse();
            HashedFilenameScan.IsHashName(hash[1..] + "g.mp4").Should().BeFalse();
        }

        [TestCase(@"C:\downloads\Readable.mkv", "Readable.mkv")]
        [TestCase("/0123456789abcdef0123456789abcdef/Show.S01E01.mkv", "Show.S01E01.mkv")]
        public void ignores_directories(string path, string name)
        {
            HashedFilenameScan.Leaf(path).Should().Be(name);
        }
    }
}
