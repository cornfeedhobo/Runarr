using System;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications.Sonarr;

namespace NzbDrone.Core.Jobs
{
    internal sealed class NzbDavVerifier(IHttpClient client, SonarrSettings app) : ArrReader(client)
    {
        private record Result(View History, View Queue);
        private record View(int? Noofslots, Slot[] Slots);
        private record Slot([property: JsonPropertyName("nzo_id")] Guid Id, string Name, string Status, long? Bytes, string Category);

        private async Task<Slot[]> Slots(string mode, Guid? id, CancellationToken token)
        {
            var request = new HttpRequestBuilder(app.NzbDavBaseUrl.TrimEnd('/')).Resource("api")
                .SetHeader("X-Api-Key", app.NzbDavApiKey).AddQueryParam("mode", mode).AddQueryParam("output", "json");
            if (id.HasValue)
            {
                request.AddQueryParam("nzo_ids", id.Value.ToString());
            }

            var endpoint = mode == "queue" ? "NZBdav GET /api (queue)" : "NZBdav GET /api (history)";
            var result = await Read<Result>(request, token, endpoint);
            var view = mode == "queue" ? result.Queue : result.History;
            if (view?.Slots == null || view.Noofslots != view.Slots.Length ||
                view.Slots.Any(s => s == null || s.Id == Guid.Empty || (id.HasValue && s.Id != id)) ||
                view.Slots.DistinctBy(s => s.Id).Count() != view.Slots.Length)
            {
                throw new ScanException("verificationFailed", endpoint);
            }

            return view.Slots;
        }

        public async Task<bool> Absent(string downloadId, CancellationToken token)
        {
            return Guid.TryParseExact(downloadId, "D", out var id) && id != Guid.Empty &&
                (await Slots("history", id, token)).Length == 0 && !(await Slots("queue", null, token)).Any(s => s.Id == id);
        }

        public async Task<string> Inspect(BlockedRow row, CancellationToken token)
        {
            if (!Guid.TryParseExact(row.DownloadId, "D", out var id) || id == Guid.Empty)
            {
                throw new ScanException("verificationFailed");
            }

            var history = await Slots("history", id, token);
            var queue = await Slots("queue", null, token);
            if (queue.Any(s => s.Id == id))
            {
                return "active";
            }

            if (history.Length == 0)
            {
                return "absent";
            }

            var item = history[0];
            return item.Status == "Completed" && item.Name == row.Title && item.Bytes == row.Size &&
                (row.Category == null || row.Category == item.Category) ? "completed" : "conflict";
        }
    }
}
