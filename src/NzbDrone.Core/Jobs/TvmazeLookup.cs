using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Jobs
{
    internal sealed class TvmazeLookup(IHttpClient client) : ArrReader(client)
    {
        private record SearchHit(Show Show);
        private record Show(int Id, string Name, ExternalIds Externals);
        private record ExternalIds([property: JsonPropertyName("thetvdb")] int? TvdbId);
        private record Alias(string Name);
        private record Episode(int? Season, int? Number, string Name);

        private const string Search = "TVmaze GET /search/shows";
        private const string Aliases = "TVmaze GET /shows/{id}/akas";
        private const string Episodes = "TVmaze GET /shows/{id}/episodes";
        private readonly Dictionary<string, Task<string>> _cache = new();
        private DateTime _resume;

        private async Task<string> Fetch(HttpRequest request, string endpoint, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (DateTime.UtcNow < _resume)
            {
                throw new ScanException("rateLimited", endpoint);
            }

            var response = await Client.ExecuteAsync(request);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var delay = new TooManyRequestsException(request, response).RetryAfter;
                _resume = DateTime.UtcNow.Add(delay > TimeSpan.Zero ? delay : TimeSpan.FromSeconds(10));
            }

            if (response.StatusCode != HttpStatusCode.OK || response.HasHttpRedirect)
            {
                throw new ScanException("lookupFailed", endpoint, (int)response.StatusCode);
            }

            return response.Content;
        }

        private async Task<T[]> ReadList<T>(string path, string endpoint, CancellationToken token, string query = null)
            where T : class
        {
            var builder = new HttpRequestBuilder("https://api.tvmaze.com").Resource(path).WithRateLimit(0.55);
            if (query != null)
            {
                builder.AddQueryParam(path == "search/shows" ? "q" : "specials", query);
            }

            var request = Build(builder);
            if (!_cache.TryGetValue(request.Url.FullUri, out var task))
            {
                task = Fetch(request, endpoint, token);
                _cache.Add(request.Url.FullUri, task);
            }

            try
            {
                var values = JsonSerializer.Deserialize<T[]>(await task, JsonSerializerOptions.Web);
                return values == null || values.Contains(null) ? throw new ScanException("lookupFailed", endpoint) : values;
            }
            catch (Exception ex) when (ex is not ScanException && !token.IsCancellationRequested)
            {
                var failure = CleanupFailure.From(ex, endpoint);
                throw new ScanException(failure.Reason, endpoint, failure.StatusCode);
            }
        }

        public async Task<List<ListedShow>> Candidates(string name, CancellationToken token)
        {
            var found = new List<ListedShow>();
            var key = WrongSeriesMatcher.Key(name);
            foreach (var hit in await ReadList<SearchHit>("search/shows", Search, token, name))
            {
                var show = hit.Show;
                if (show == null || show.Id <= 0 || string.IsNullOrWhiteSpace(show.Name))
                {
                    throw new ScanException("lookupFailed", Search);
                }

                if (WrongSeriesMatcher.Key(show.Name) != key)
                {
                    var aliases = await ReadList<Alias>($"shows/{show.Id}/akas", Aliases, token);
                    if (aliases.Any(a => string.IsNullOrWhiteSpace(a.Name)))
                    {
                        throw new ScanException("lookupFailed", Aliases);
                    }

                    if (!aliases.Any(a => WrongSeriesMatcher.Key(a.Name) == key))
                    {
                        continue;
                    }
                }

                var episodes = await ReadList<Episode>($"shows/{show.Id}/episodes", Episodes, token, "1");
                if (episodes.Length == 0 || episodes.Any(e => string.IsNullOrWhiteSpace(e.Name) || e.Season == null))
                {
                    throw new ScanException("lookupFailed", Episodes);
                }

                found.Add(new ListedShow(new CleanupShow(show.Name, show.Externals?.TvdbId ?? 0, show.Id),
                    episodes.Select(e => new ReleasePart(name, e.Season.Value, e.Number ?? -1, e.Name)).ToArray()));
            }

            return found;
        }
    }
}
