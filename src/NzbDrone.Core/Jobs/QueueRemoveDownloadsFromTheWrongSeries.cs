using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using static NzbDrone.Core.Jobs.WrongSeriesMatcher;

namespace NzbDrone.Core.Jobs
{
    public sealed class QueueRemoveDownloadsFromTheWrongSeries(IHttpClient client, PendingCleanupRepository pending) : IAppJobHandler
    {
        public const string TypeId = "removeWrongSeriesDownloads";
        public JobType Type { get; } = new(
            TypeId,
            "JobQueueRemoveDownloadsFromTheWrongSeries",
            "JobQueueRemoveDownloadsFromTheWrongSeriesHelp",
            ["Sonarr"]);

        public Task Execute(IApplicationSettings app, AppEvidence result, AppJobContext context, CancellationToken token) =>
            new Run(client, pending, (SonarrSettings)app, context, token).Execute(result);

        private sealed class Run(IHttpClient http, PendingCleanupRepository pending, SonarrSettings app, AppJobContext context, CancellationToken token)
            : SonarrCleanup(http, pending, app, context, token)
        {
            private readonly TvmazeLookup _catalog = new(http);

            protected override async Task<CleanupItem> Evaluate(CleanupItem item, BlockedRow[] members, PreviewFile[] files, CleanupSeries[] shows)
            {
                var row = members[0];
                var intended = shows.SingleOrDefault(s => s.Id == row.SeriesId);
                if (intended == null || intended.TvdbId <= 0 || Safe(intended.Title) == null)
                {
                    return item;
                }

                item = item with { Intended = new CleanupShow(intended.Title, intended.TvdbId) };
                var parts = Members(members, files);
                if (parts == null || parts.Any(p => Safe(p.Show) == null || Safe(p.Title) == null))
                {
                    return item;
                }

                var episodes = await _client.Episodes(row.SeriesId, Token);
                if (members.Any(r => UnknownTitle(r.Episode.Title) || !episodes.Any(e =>
                    e.Id == r.EpisodeId && e.SeasonNumber == r.SeasonNumber && e.EpisodeNumber == r.Episode.EpisodeNumber &&
                    Key(e.Title) == Key(r.Episode.Title))))
                {
                    return item;
                }

                var proof = parts.Select(p => new CleanupEpisode(
                    p.Season,
                    p.Number,
                    p.Title,
                    Safe(members.Single(r => r.SeasonNumber == p.Season && r.Episode.EpisodeNumber == p.Number).Episode.Title))).ToArray();
                item = item with { Episodes = proof };
                if (parts.Any(p => FitsIntended(p.Title, episodes)))
                {
                    return item with { Reason = "intendedMatch" };
                }

                var name = parts[0].Show;
                var candidates = await _catalog.Candidates(name, Token);
                var other = Alternative(candidates, intended.TvdbId, parts);
                if (other == null || Safe(other.Title) == null)
                {
                    return item with { Reason = "ambiguous" };
                }

                foreach (var local in shows.Where(s => s.Id != row.SeriesId && (Named(s, name) || s.TvdbId == other.TvdbId)))
                {
                    var localEpisodes = await _client.Episodes(local.Id, Token);
                    var agrees = parts.All(p => localEpisodes.Any(e => e.SeasonNumber == p.Season && e.EpisodeNumber == p.Number && Key(e.Title) == Key(p.Title)));
                    if (local.TvdbId <= 0 || (local.TvdbId == other.TvdbId ? !agrees : parts.Any(p => FitsIntended(p.Title, localEpisodes))))
                    {
                        return item with { Reason = "ambiguous" };
                    }
                }

                return item with { Alternative = other, Reason = "changed" };
            }
        }
    }
}
