using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NzbDrone.Core.Jobs
{
    internal static class AudioTrackProbe
    {
        private static readonly Dictionary<string, int> Names = BuildNames();

        private static Dictionary<string, int> BuildNames()
        {
            var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var language in SonarrTitleLanguages.All)
            {
                names[language.Name] = language.Id;
            }

            foreach (var culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures))
            {
                if (names.TryGetValue(culture.EnglishName, out var id))
                {
                    names[culture.TwoLetterISOLanguageName] = id;
                    names[culture.ThreeLetterISOLanguageName] = id;
                    names[culture.NativeName] = id;
                }
            }

            names["Castellano"] = 3;
            names["Latino"] = 34;
            names["es-419"] = 34;
            names["es-MX"] = 34;
            names["pt-BR"] = 33;
            return names;
        }

        // Zero means unknown or contradictory metadata. Never infer a language from the filename.
        internal static int Language(string tag, string title)
        {
            tag = tag?.Trim() ?? "";
            var code = Names.GetValueOrDefault(tag, Names.GetValueOrDefault(tag.Split('-')[0]));
            if (code == 0 && tag.Length > 0 && !tag.Equals("und", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            var ids = Regex.Split(title ?? "", @"[^\p{L}]+")
                .Where(word => word.Length > 2 || word == title || (word.Length == 2 && word.All(char.IsUpper)))
                .Select(word => Names.GetValueOrDefault(word)).Where(id => id > 0).ToList();
            if (code > 0)
            {
                ids.Add(code);
            }

            if (ids.Count == 0 || ids.Select(SonarrTitleLanguages.Family).Distinct().Count() != 1)
            {
                return 0;
            }

            if (ids.Contains(18) && Regex.IsMatch(title ?? "", @"\b(Brazil|Brasil)\b", RegexOptions.IgnoreCase))
            {
                return 33;
            }

            return ids.Max();
        }

        internal static bool UnderRoot(string path, string[] roots)
        {
            if (roots == null || !Path.IsPathFullyQualified(path) ||
                path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]).Any(part => part is "." or ".."))
            {
                return false;
            }

            // Sonarr supplies the candidate path. Never follow links out of an allowed directory.
            var file = new FileInfo(path);
            if (!roots.Any(root => file.FullName.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
            {
                return false;
            }

            if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            for (var parent = file.Directory; parent != null; parent = parent.Parent)
            {
                if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return false;
                }
            }

            return true;
        }

        public static async Task<int[]> Read(string path, CancellationToken token, string executable = "ffprobe", int timeoutMilliseconds = 15000)
        {
            if (Path.GetExtension(path).ToLowerInvariant() is not (".mkv" or ".mp4" or ".avi" or ".m4v" or ".ts" or ".webm"))
            {
                return [];
            }

            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                ArgumentList =
                {
                    "-v", "quiet", "-protocol_whitelist", "file",
                    "-format_whitelist", "matroska,webm,mov,mp4,m4a,3gp,3g2,mj2,avi,mpegts",
                    "-select_streams", "a", "-show_entries", "stream=index:stream_tags=language,title",
                    "-of", "json", "-i", path
                }
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(timeoutMilliseconds);
            try
            {
                token.ThrowIfCancellationRequested();
                using var process = Process.Start(start);
                try
                {
                    using var output = new System.Net.Http.StreamContent(process.StandardOutput.BaseStream);
                    await output.LoadIntoBufferAsync(65536, timeout.Token);
                    await process.WaitForExitAsync(timeout.Token);
                    if (process.ExitCode != 0)
                    {
                        return [];
                    }

                    using var json = JsonDocument.Parse(await output.ReadAsByteArrayAsync(timeout.Token));
                    return json.RootElement.GetProperty("streams").EnumerateArray().Select(stream =>
                    {
                        if (!stream.TryGetProperty("tags", out var tags))
                        {
                            return 0;
                        }

                        return Language(tags.TryGetProperty("language", out var code) ? code.GetString() : null,
                                        tags.TryGetProperty("title", out var title) ? title.GetString() : null);
                    }).ToArray();
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is Win32Exception or IOException or JsonException or
                OperationCanceledException or System.Net.Http.HttpRequestException or KeyNotFoundException or InvalidOperationException)
            {
                return [];
            }
        }
    }
}
