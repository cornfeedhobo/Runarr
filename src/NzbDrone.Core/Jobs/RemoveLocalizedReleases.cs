using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Common.Http.Proxy;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;

namespace NzbDrone.Core.Jobs
{
    public sealed class RemoveLocalizedReleases(IHttpClient client, PendingCleanupRepository pending, IHttpProxySettingsProvider proxies) : IAppJobHandler
    {
        public const string TypeId = "removeLocalizedReleases";
        public JobType Type { get; } = new(TypeId, "JobRemoveLocalizedReleases", "JobRemoveLocalizedReleasesHelp", ["Sonarr"], SonarrTitleLanguages.All);

        public Task Execute(IApplicationSettings app, AppEvidence result, AppJobContext context, CancellationToken token) =>
            new Run(client, pending, proxies, (SonarrSettings)app, context, token).Execute(result);

        private sealed class Run(IHttpClient http, PendingCleanupRepository pending, IHttpProxySettingsProvider proxies, SonarrSettings app, AppJobContext context, CancellationToken token)
            : SonarrCleanup(http, pending, app, context, token)
        {
            private LocalizedTitleMatcher _index;
            private CleanupSeries[] _catalog;
            protected override bool Localized => true;

            protected override CleanupItem Classify(CleanupItem item, BlockedRow row, CleanupSeries[] shows)
            {
                var show = shows.SingleOrDefault(s => s.Id == row.SeriesId);
                if (AudioOnly)
                {
                    return show == null || Safe(show.Title) == null ? item with { Reason = "incompleteOwnership" } : item with
                    {
                        Intended = new CleanupShow(show.Title, show.TvdbId),
                        Localized = new LocalizedDecision("audioCandidate")
                    };
                }

                if (_catalog == null)
                {
                    _catalog = shows;
                    _index = new LocalizedTitleMatcher(shows);
                }

                var index = _catalog == shows ? _index : new LocalizedTitleMatcher(shows);
                var decision = index.Match(row.Title, show, Options.KeepTitleLanguages);
                if (show == null || Safe(show.Title) == null || (decision.Translation != null && Safe(decision.Translation) == null) ||
                    decision.Conflicts?.Any(s => Safe(s.Title) == null) == true)
                {
                    return item with { Reason = "incompleteEvidence", Localized = null };
                }

                return item with
                {
                    Intended = new CleanupShow(show.Title, show.TvdbId),
                    Localized = decision,
                    Reason = decision.Match == "matched" ? "mixedTransfer" : decision.Match
                };
            }

            protected override async Task<CleanupItem> Evaluate(CleanupItem item, BlockedRow[] members, PreviewFile[] files, CleanupSeries[] shows)
            {
                var row = members[0];
                if (AudioOnly)
                {
                    if (item.Localized?.Match != "audioCandidate" || !SonarrCleanupClient.CoversEpisodes(members, files))
                    {
                        return item with { Reason = "incompleteOwnership" };
                    }
                }
                else if (item.Localized?.Match != "matched" || !LocalizedTitleMatcher.Covers(members, files) ||
                         members.DistinctBy(r => r.EpisodeId).Count() != members.Length)
                {
                    return item;
                }

                var show = shows.Single(s => s.Id == row.SeriesId);
                var episodes = (await _sonarr.Episodes(show.Id, Token)).ToDictionary(e => e.Id);
                if (members.Any(r => !episodes.TryGetValue(r.EpisodeId, out var episode) || episode.SeasonNumber != r.SeasonNumber ||
                    episode.EpisodeNumber != r.Episode.EpisodeNumber))
                {
                    return AudioOnly ? item with { Reason = "incompleteOwnership" } : item;
                }

                var decision = item.Localized with
                {
                    Episodes = members.Select(r => new AffectedEpisode(r.EpisodeId, r.SeasonNumber.Value, r.Episode.EpisodeNumber.Value)).ToArray()
                };
                item = item with { Localized = decision };
                var tracks = new List<AudioTracks>();
                int[] languages;
                var wantedTrack = false;
                if (AudioOnly)
                {
                    var paths = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
                    var streamBaseUrl = StreamBaseUrl(row.DownloadClient);
                    foreach (var file in files)
                    {
                        var path = LocalAudioPath(file.Path);
                        if (path == null || !paths.Add(path))
                        {
                            return item with { Reason = "audioPathUnavailable" };
                        }

                        tracks.Add(await AudioTrackProbe.Read(path, Token, proxies, streamBaseUrl));
                    }

                    var known = tracks.SelectMany(file => file.Languages).Where(SonarrTitleLanguages.Known).ToArray();
                    decision = decision with { AudioLanguages = known.Select(id => SonarrTitleLanguages.All[id - 1].Name).ToArray() };
                    item = item with { Localized = decision };
                    wantedTrack = known.Select(SonarrTitleLanguages.Family).Intersect(Options.KeepAudioLanguages.Select(SonarrTitleLanguages.Family)).Any();
                    if (tracks.Any(file => file.Languages.Length == 0 || file.Languages.Contains(0)))
                    {
                        return item with { Reason = wantedTrack ? "wantedAudio" : "audioUnknown" };
                    }

                    languages = known.Distinct().Order().ToArray();
                }
                else
                {
                    languages = [decision.LanguageId.Value];
                }

                var preference = await _sonarr.Preference(show, languages, Token);
                decision = decision with
                {
                    Match = AudioOnly ? "audioChecked" : decision.Match,
                    Profile = Safe(preference.Profile, show.QualityProfileId.ToString()),
                    ProtectingFormat = Safe(preference.ProtectingFormat),
                    ProtectingLanguage = preference.ProtectingLanguage
                };
                item = item with { Localized = decision };
                if (wantedTrack)
                {
                    return item with { Reason = "wantedAudio" };
                }

                if (preference.ProtectingFormat != null)
                {
                    return item with { Reason = "protectedLanguage" };
                }

                var blocklist = await _sonarr.CheckBlocklist(members, Options.BlocklistMethod, Token);
                return item with
                {
                    Reason = blocklist.Reason ?? "changed",
                    Snapshot = blocklist.Reason == null ? System.Text.Json.JsonSerializer.Serialize(new { show.OriginalLanguage, show.OriginalTitle, show.Path, decision, tracks, preference.Snapshot, History = blocklist.Snapshot }) : null
                };
            }
        }
    }
}
