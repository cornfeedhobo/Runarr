using System;
using System.IO;
using System.Linq;

namespace NzbDrone.Core.RootFolders
{
    public sealed record RemotePathMapping
    {
        public int Id { get; init; }
        public int ApplicationId { get; init; }
        public string RemotePath { get; init; }
        public int RootFolderId { get; init; }
        public string LocalPath { get; init; }

        internal static string Canonical(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl))
            {
                return null;
            }

            var windows = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
            if (!windows && (path[0] != '/' || path.Contains('\\')))
            {
                return null;
            }

            var normalized = windows ? path.Replace('\\', '/').ToUpperInvariant() : path;
            var parts = normalized[(windows ? 3 : 1)..].TrimEnd('/').Split('/');
            return parts.Any(p => p is "" or "." or ".." || (windows && (p.EndsWith('.') || p.EndsWith(' ') || p.Contains(':'))))
                ? null : normalized.TrimEnd('/') + "/";
        }

        // Mappings are scoped to one application. Never try a different mount on a miss.
        internal static string Resolve(string path, RemotePathMapping[] mappings)
        {
            if (mappings == null || mappings.Length == 0)
            {
                return path;
            }

            var key = Canonical(path);
            var mapping = mappings.Where(m => key?.StartsWith(m.RemotePath + "/", StringComparison.Ordinal) == true)
                .MaxBy(m => m.RemotePath.Length);
            if (mapping == null || path.Length <= mapping.RemotePath.Length + 1)
            {
                return null;
            }

            var suffix = path[(mapping.RemotePath.Length + 1)..].Replace('\\', '/');
            return Path.Join(mapping.LocalPath, suffix.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
