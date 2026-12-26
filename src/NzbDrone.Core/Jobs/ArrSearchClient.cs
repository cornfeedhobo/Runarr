using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications.Sonarr;

namespace NzbDrone.Core.Jobs
{
    public class ArrSearchClient : ArrReader
    {
        public ArrSearchClient(IHttpClient client)
            : base(client)
        {
        }

        public async Task<SearchLibrary> Collect(RunTarget app, CancellationToken token)
        {
            var library = new SearchLibrary(app);
            var sonarr = app.Settings is SonarrSettings;
            if (sonarr)
            {
                MissingSeasonReader.Collect(library, await Read<JsonElement[]>(Request(app.Settings, "series"), token));
            }
            else
            {
                MissingMovieReader.Collect(library, await Pages<JsonElement>(app.Settings, true, false, null, token));
            }

            var queue = await Pages<JsonElement>(app.Settings, false, sonarr, row => Number(row, "id"), token);
            foreach (var row in queue)
            {
                if (sonarr)
                {
                    MissingSeasonReader.Block(library, row);
                }
                else if (Number(row, "movieId") is int id && id > 0)
                {
                    library.Queue.Add(new LocalKey(id, null));
                }
                else
                {
                    library.Incomplete = true;
                }
            }

            return library;
        }

        public Task<string> Search(RunTarget app, LocalKey local, CancellationToken token) =>
            local.SeasonNumber is int season ?
                Submit(app, new { name = "SeasonSearch", seriesId = local.Id, seasonNumber = season }, token) :
                Submit(app, new { name = "MoviesSearch", movieIds = new[] { local.Id } }, token);

        internal static bool? Flag(JsonElement row, string name)
        {
            return row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var field) &&
                   field.ValueKind is JsonValueKind.True or JsonValueKind.False ? field.GetBoolean() : null;
        }

        internal static string Title(JsonElement row, string fallback)
        {
            var title = row.TryGetProperty("title", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (string.IsNullOrWhiteSpace(title) || title.Any(c => char.IsControl(c) || c is '/' or '\\'))
            {
                return fallback;
            }

            title = title.Trim();
            return title is "." or ".." || (title.Length > 1 && title[1] == ':' && char.IsAsciiLetter(title[0])) ? fallback : title;
        }

        internal static int? Number(JsonElement row, string name)
        {
            return row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var field) &&
                   field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var value) ? value : null;
        }

        private async Task<string> Submit(RunTarget app, object command, CancellationToken token)
        {
            var request = Build(Request(app.Settings, "command"));
            request.Method = HttpMethod.Post;
            request.Headers.ContentType = "application/json";
            request.SetContent(JsonSerializer.SerializeToUtf8Bytes(command));
            token.ThrowIfCancellationRequested();
            try
            {
                var reply = await Client.ExecuteAsync(request);
                if (reply.HasHttpRedirect)
                {
                    return "unconfirmed";
                }

                if (reply.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created)
                {
                    using var doc = JsonDocument.Parse(reply.Content);
                    return Number(doc.RootElement, "id") > 0 ? "submitted" : "unconfirmed";
                }

                return (int)reply.StatusCode is >= 400 and < 500 and not 408 ? "failed" : "unconfirmed";
            }
            catch (Exception)
            {
                // The provider may have accepted this command even when the reply is lost.
                return "unconfirmed";
            }
        }
    }
}
