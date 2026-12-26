using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Core.Applications;

namespace NzbDrone.Core.Jobs
{
    public class HashedFilenameScan : IAppJobHandler
    {
        public const string TypeId = "hashedFilenames";
        public JobType Type { get; } = new(TypeId, "JobHashedFilenameScan", "JobHashedFilenameScanHelp", new[] { "Sonarr", "Radarr" });

        private readonly ArrQueueReader _reader;

        public HashedFilenameScan(ArrQueueReader reader)
        {
            _reader = reader;
        }

        public static string Leaf(string path) => path?.Replace('\\', '/').Split('/')[^1];

        public static bool IsHashName(string name)
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            return stem.Length is 32 or 40 or 64 && stem.All(char.IsAsciiHexDigit);
        }

        public async Task Execute(IApplicationSettings app, AppEvidence attempt, AppJobContext context, CancellationToken token)
        {
            var downloads = await _reader.Queue(app, token);
            var findings = new List<Finding>();
            var skipped = new List<UncheckedDownload>();
            foreach (var download in downloads)
            {
                try
                {
                    var paths = await _reader.Preview(app, download.DownloadId, token);
                    var files = paths.Select(Leaf).Where(f => Path.GetExtension(f)?.ToLowerInvariant() is not
                        (".srt" or ".ass" or ".ssa" or ".sub" or ".idx" or ".vtt" or ".jpg" or ".jpeg" or ".png" or ".webp")).ToArray();
                    if (files.Length == 0)
                    {
                        throw new ScanException("noCandidates");
                    }

                    if (files.Any(f => string.IsNullOrWhiteSpace(f) || f.Any(char.IsControl)))
                    {
                        throw new ScanException("incompleteCandidates");
                    }

                    if (files.All(IsHashName))
                    {
                        findings.Add(new Finding(download.Reference, download.Title, files));
                    }
                }
                catch (ScanException ex)
                {
                    skipped.Add(new UncheckedDownload(download.Reference, download.Title, ex.Message));
                }
            }

            attempt.Counts = new Counts(downloads.Count, downloads.Count - skipped.Count, findings.Count, skipped.Count);
            attempt.Findings = findings;
            attempt.Unchecked = skipped;
        }
    }
}
