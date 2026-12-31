using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http.Proxy;

namespace NzbDrone.Core.Jobs
{
    internal record AudioTracks(int[] Languages, string PointerHash = null);

    internal static class AudioTrackProbe
    {
        private const int MaxPointerBytes = 8192;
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

        internal static Uri StreamUrl(string text, string baseUrl)
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var root) ||
                !Uri.TryCreate(text, UriKind.Absolute, out var url) || !url.IsWellFormedOriginalString() || text.Any(char.IsControl) ||
                url.Scheme is not ("http" or "https") || url.UserInfo.Length != 0 || url.Fragment.Length != 0 ||
                url.Scheme != root.Scheme || url.IdnHost != root.IdnHost || url.Port != root.Port ||
                !url.AbsolutePath.StartsWith(root.AbsolutePath.TrimEnd('/') + "/", StringComparison.Ordinal) ||
                Regex.IsMatch(url.AbsolutePath, "%(2f|5c|25|2e)", RegexOptions.IgnoreCase))
            {
                return null;
            }

            return url;
        }

        public static async Task<AudioTracks> Read(string path, CancellationToken token, IHttpProxySettingsProvider proxies, string streamBaseUrl = null, string executable = "ffprobe", int timeoutMilliseconds = 15000)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".mkv" or ".mp4" or ".avi" or ".m4v" or ".ts" or ".webm" or ".strm"))
            {
                return new([]);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(timeoutMilliseconds);
            try
            {
                token.ThrowIfCancellationRequested();
                Uri url = null;
                string pointerHash = null;
                if (extension == ".strm")
                {
                    using var file = File.OpenRead(path);
                    var bytes = new byte[MaxPointerBytes + 1];
                    var length = await file.ReadAtLeastAsync(bytes, bytes.Length, false, timeout.Token);
                    if (length > MaxPointerBytes)
                    {
                        return new([]);
                    }

                    var text = new UTF8Encoding(false, true).GetString(bytes, 0, length).TrimStart('\uFEFF').Trim();
                    url = StreamUrl(text, streamBaseUrl);
                    if (url == null)
                    {
                        return new([]);
                    }

                    pointerHash = Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, length)));
                }

                var start = new ProcessStartInfo(executable)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardInput = url != null,
                    ArgumentList =
                    {
                        "-v", "quiet",
                        "-format_whitelist", "matroska,webm,mov,mp4,m4a,3gp,3g2,mj2,avi,mpegts",
                        "-select_streams", "a", "-show_entries", "stream=index:stream_tags=language,title",
                        "-of", "json", "-protocol_whitelist"
                    }
                };

                string inputUrl = null;
                if (url != null)
                {
                    inputUrl = ConfigureStream(start, url, proxies);
                }
                else
                {
                    start.ArgumentList.Add("file");
                    start.ArgumentList.Add("-i");
                    start.ArgumentList.Add(path);
                }

                using var process = Process.Start(start);
                try
                {
                    if (inputUrl != null)
                    {
                        using var input = process.StandardInput.BaseStream;
                        await input.WriteAsync(Encoding.UTF8.GetBytes(inputUrl), timeout.Token);
                    }

                    using var output = new System.Net.Http.StreamContent(process.StandardOutput.BaseStream);
                    await output.LoadIntoBufferAsync(65536, timeout.Token);
                    await process.WaitForExitAsync(timeout.Token);
                    if (process.ExitCode != 0)
                    {
                        return new([]);
                    }

                    using var json = JsonDocument.Parse(await output.ReadAsByteArrayAsync(timeout.Token));
                    var languages = json.RootElement.GetProperty("streams").EnumerateArray().Select(stream =>
                    {
                        if (!stream.TryGetProperty("tags", out var tags))
                        {
                            return 0;
                        }

                        return Language(tags.TryGetProperty("language", out var code) ? code.GetString() : null,
                                        tags.TryGetProperty("title", out var title) ? title.GetString() : null);
                    }).ToArray();
                    return new(languages, pointerHash);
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
                OperationCanceledException or System.Net.Http.HttpRequestException or KeyNotFoundException or InvalidOperationException or
                DecoderFallbackException or UnauthorizedAccessException or UriFormatException)
            {
                return new([]);
            }
        }

        private static string ConfigureStream(ProcessStartInfo start, Uri url, IHttpProxySettingsProvider proxies)
        {
            var (proxy, bypassed) = proxies.GetProxySettings(url);
            if (proxy != null || bypassed)
            {
                foreach (var key in new[] { "http_proxy", "https_proxy", "all_proxy", "no_proxy" })
                {
                    start.Environment.Remove(key);
                    start.Environment.Remove(key.ToUpperInvariant());
                }
            }

            if (proxy != null)
            {
                // libcurl resolves SOCKS destinations at the proxy. Keep credentials out of argv.
                var address = proxy.GetAddress();
                var scheme = proxy.Type == ProxyType.Socks5 ? "socks5h" : address.Scheme;
                var credentials = proxy.GetCredentials();
                var auth = credentials == null ? "" : $"{Uri.EscapeDataString(credentials.UserName)}:{Uri.EscapeDataString(credentials.Password)}@";
                start.Environment[url.Scheme + "_proxy"] = $"{scheme}://{auth}{address.Host}:{address.Port}";
                start.ArgumentList.Add("libcurl," + url.Scheme);
            }
            else
            {
                start.ArgumentList.Add(url.Scheme == "https" ? "https,tls,tcp" : "http,tcp");
            }

            start.ArgumentList.Add("-max_redirects");
            start.ArgumentList.Add("0");
            if (url.Scheme == "https")
            {
                start.ArgumentList.Add("-tls_verify");
                start.ArgumentList.Add("1");
                if (proxy != null && start.Environment.TryGetValue("SSL_CERT_FILE", out var caFile) && !string.IsNullOrEmpty(caFile))
                {
                    start.ArgumentList.Add("-ca_file");
                    start.ArgumentList.Add(caFile);
                }
            }

            // Read the URL argument from stdin so signed links stay out of the process list.
            start.Environment.Remove("FFREPORT");
            start.ArgumentList.Add("-/i");
            start.ArgumentList.Add("pipe:0");
            return proxy == null ? url.AbsoluteUri : "libcurl:" + url.AbsoluteUri;
        }
    }
}
