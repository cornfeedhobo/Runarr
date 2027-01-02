using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.Jobs
{
    internal record ReleasePart(string Show, int Season, int Number, string Title);
    internal record ListedShow(CleanupShow Show, ReleasePart[] Episodes);

    internal static class WrongSeriesMatcher
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        private static readonly Regex Episode = new(@"^([\p{L}\p{M}\d &'’!(),-]+?) +S(\d{1,3})E(\d{1,4}) +(.+)$", Options);
        private static readonly Regex Technical = new(@"(?:^| +)(?:\d{3,4}[pi]|WEB[- ]?DL|WEBRip|HDTV|BluRay)(?: |$)", Options);
        private static readonly Regex Extension = new(@"\.(?:mkv|mp4|avi|ts|m4v)(?:\.strm)?$|\.strm$", Options);

        public static string Key(string text) => new string((text ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        public static string StripExtension(string name) => Extension.Replace(name, "");

        public static ReleasePart Parse(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(char.IsControl) || name.IndexOfAny(['/', '\\', '@', '=', ':']) >= 0)
            {
                return null;
            }

            var match = Episode.Match(StripExtension(name).Replace('.', ' ').Replace('_', ' ').Trim());
            if (!match.Success || !int.TryParse(match.Groups[2].Value, out var season) || !int.TryParse(match.Groups[3].Value, out var number))
            {
                return null;
            }

            var show = match.Groups[1].Value.Trim();
            var title = Technical.Split(match.Groups[4].Value, 2)[0].Trim();
            return show.Length > 120 || Key(show).Length == 0 || Technical.IsMatch(show) || UnknownTitle(title) || number <= 0 ||
                Regex.IsMatch(match.Groups[4].Value, @"\bS\d{1,3}E\d{1,4}\b", Options)
                ? null : new ReleasePart(show, season, number, title);
        }

        public static ReleasePart[] Members(BlockedRow[] rows, PreviewFile[] files)
        {
            var parts = files.Select(f => Parse(QueueRemoveDownloadsWithHashFilenames.Leaf(f.Path))).ToArray();
            if (parts.Length != rows.Length || parts.Any(p => p == null) ||
                parts.DistinctBy(p => (p.Season, p.Number)).Count() != rows.Length ||
                rows.Any(r => !parts.Any(p => p.Season == r.SeasonNumber && p.Number == r.Episode.EpisodeNumber)) ||
                rows.DistinctBy(r => r.Episode.EpisodeNumber).Count() != rows.Length)
            {
                return null;
            }

            var release = rows[0].Title;
            if (rows.Length == 1)
            {
                return Same(Parse(release), parts[0]) ? parts : null;
            }

            var pack = Regex.Match(release.Replace('.', ' ').Replace('_', ' '), @"^([\p{L}\p{M}\d &'’!(),-]+?) +S(\d{1,3})(?: +(?:\d{3,4}[pi]|WEB[- ]?DL|WEBRip|HDTV|BluRay)(?: |$).*)?$", Options);
            return pack.Success && int.TryParse(pack.Groups[2].Value, out var season) &&
                parts.All(p => p.Season == season && Key(p.Show) == Key(pack.Groups[1].Value)) ? parts : null;
        }

        public static bool Same(ReleasePart left, ReleasePart right) => left != null && right != null &&
            left.Season == right.Season && left.Number == right.Number && Key(left.Title) == Key(right.Title) && Key(left.Show) == Key(right.Show);

        public static bool Named(CleanupSeries series, string show) =>
            Key(series.Title) == Key(show) || series.AlternateTitles?.Any(a => Key(a?.Title) == Key(show)) == true;

        public static bool UnknownTitle(string title) => Key(title) is "" or "TBA" or "TBD" or "UNKNOWN";

        public static bool FitsIntended(string title, IEnumerable<SonarrEpisode> episodes)
        {
            static IEnumerable<string> Titles(string value) => value.Split([" / ", " - ", " & "], StringSplitOptions.None).Append(value).Select(Key);
            var keys = Titles(title).ToHashSet();
            return episodes.Any(e => keys.Overlaps(Titles(e.Title)) ||
                keys.Contains(Key(Regex.Replace(e.Title, @"^Session #\d+:\s*", "", Options))));
        }

        public static CleanupShow Alternative(List<ListedShow> candidates, int intended, ReleasePart[] parts)
        {
            if (candidates.Any(c => c.Show.TvdbId <= 0))
            {
                return null;
            }

            var matches = candidates.Where(c => parts.Any(part => c.Episodes.Any(e => Same(e, part)))).ToList();
            if (matches.Count != 1 || matches[0].Show.TvdbId == intended)
            {
                return null;
            }

            return parts.All(p => matches[0].Episodes.Count(e => e.Season == p.Season && e.Number == p.Number) == 1 &&
                matches[0].Episodes.Any(e => Same(e, p))) ? matches[0].Show : null;
        }
    }
}
