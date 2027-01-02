using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.Jobs
{
    internal sealed class LocalizedTitleMatcher
    {
        private static readonly Regex Marker = new(@"(?:^|[ ._-]+)S([0-9]{1,3})(?:E([0-9]{1,4}))?(?=$|[ ._-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ExtraEpisode = new(@"^(?:[ ._-]+E|-)[0-9]{1,4}(?:$|[ ._-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Separator = new(@"[^\p{L}\p{M}\p{Nd}]+", RegexOptions.NonBacktracking);
        private static readonly Regex Year = new(@" (?:19|20)[0-9]{2}$");
        private readonly Dictionary<string, HashSet<int>> _owners = new();
        private readonly Dictionary<int, CleanupSeries> _shows;

        public LocalizedTitleMatcher(CleanupSeries[] shows)
        {
            _shows = shows.ToDictionary(s => s.Id);
            foreach (var show in shows)
            {
                foreach (var name in show.AlternateTitles.Select(a => a.Title).Concat(show.Translations.Select(t => t.Title)).Append(show.Title).Append(show.OriginalTitle))
                {
                    var key = Base(Key(name));
                    if (key.Length > 0)
                    {
                        if (!_owners.TryGetValue(key, out var ids))
                        {
                            _owners[key] = ids = new HashSet<int>();
                        }

                        ids.Add(show.Id);
                    }
                }
            }
        }

        private static string Key(string value) => Separator.Replace((value ?? "").Normalize(NormalizationForm.FormKC).ToUpperInvariant(), " ").Trim();
        private static string Base(string key) => Year.Replace(key, "");

        private static (string Name, int Season, int? Episode)? Parse(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 512 || value.Any(char.IsControl) || value.IndexOfAny(['/', '\\', '@', '=']) >= 0)
            {
                return null;
            }

            var marker = Marker.Match(value);
            if (!marker.Success || marker.Index == 0 || marker.NextMatch().Success || ExtraEpisode.IsMatch(value[(marker.Index + marker.Length)..]))
            {
                return null;
            }

            var name = Key(value[..marker.Index]);
            return name.Length == 0 ? null : (name, int.Parse(marker.Groups[1].Value), marker.Groups[2].Success ? int.Parse(marker.Groups[2].Value) : null);
        }

        public LocalizedDecision Match(string release, CleanupSeries show, int[] keepLanguages)
        {
            var outside = new LocalizedDecision("outsideScope");
            if (show == null || Parse(release) is not { } part || !SonarrTitleLanguages.Known(show.OriginalLanguage?.Id ?? 0) ||
                Base(part.Name) == Base(Key(show.Title)) || Base(part.Name) == Base(Key(show.OriginalTitle)))
            {
                return outside;
            }

            var translations = show.Translations.Where(t => Key(t.Title) == part.Name).ToList();
            var ids = translations.Select(t => t.Language?.Id ?? 0).Distinct().ToArray();
            if (ids.Length == 0)
            {
                return outside;
            }

            if (ids.Length != 1 || !SonarrTitleLanguages.Known(ids[0]))
            {
                return new("ambiguousLanguage");
            }

            var id = ids[0];
            if (SonarrTitleLanguages.Family(id) == SonarrTitleLanguages.Family(show.OriginalLanguage.Id))
            {
                return outside;
            }

            if (keepLanguages.Contains(id))
            {
                return new("wantedTitle", translations[0].Title, id, SonarrTitleLanguages.All[id - 1].Name);
            }

            var conflicts = _owners[Base(part.Name)].Where(owner => owner != show.Id).OrderBy(owner => owner)
                .Select(owner => new CleanupShow(_shows[owner].Title, _shows[owner].TvdbId)).ToArray();
            return new(conflicts.Length == 0 ? "matched" : "sharedTitle", translations[0].Title, id, SonarrTitleLanguages.All[id - 1].Name, conflicts);
        }

        public static bool Covers(BlockedRow[] rows, PreviewFile[] files)
        {
            if (Parse(rows[0].Title) is not { } release || files.Length != rows.Length || (!release.Episode.HasValue && rows.Length < 2))
            {
                return false;
            }

            var episodes = rows.Select(r => r.Episode.EpisodeNumber).ToHashSet();
            if (rows.Any(r => r.SeasonNumber != release.Season || r.Episode.EpisodeNumber is not > 0) ||
                (release.Episode.HasValue && (episodes.Count != 1 || !episodes.Contains(release.Episode))))
            {
                return false;
            }

            foreach (var file in files)
            {
                var leaf = QueueRemoveDownloadsWithHashFilenames.Leaf(file.Path);
                var stem = WrongSeriesMatcher.StripExtension(leaf);
                if (leaf == stem || Parse(stem) is not { } part || part.Name != release.Name || part.Season != release.Season ||
                    !part.Episode.HasValue || !episodes.Remove(part.Episode))
                {
                    return false;
                }
            }

            return episodes.Count == 0;
        }
    }
}
