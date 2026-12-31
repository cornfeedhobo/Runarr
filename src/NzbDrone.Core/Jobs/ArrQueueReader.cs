using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;

namespace NzbDrone.Core.Jobs
{
    public class ScanException : Exception
    {
        public string Endpoint { get; }
        public int? StatusCode { get; }

        public ScanException(string reason, string endpoint = null, int? statusCode = null)
            : base(reason)
        {
            Endpoint = endpoint;
            StatusCode = statusCode;
        }
    }

    public abstract class ArrReader
    {
        protected readonly IHttpClient Client;

        protected ArrReader(IHttpClient client)
        {
            Client = client;
        }

        private record PageData<T>(int Page, int PageSize, int? TotalRecords, T[] Records);

        protected static HttpRequestBuilder Request(IApplicationSettings app, string path)
        {
            var builder = new HttpRequestBuilder(app.BaseUrl.TrimEnd('/')).Accept(HttpAccept.Json)
                .Resource("/api/v3/" + path).SetHeader("X-Api-Key", app.ApiKey);
            if (!string.IsNullOrWhiteSpace(app.AuthUsername) || !string.IsNullOrWhiteSpace(app.AuthPassword))
            {
                builder.NetworkCredential = new BasicNetworkCredential(app.AuthUsername, app.AuthPassword);
            }

            return builder;
        }

        protected static HttpRequest Build(HttpRequestBuilder builder)
        {
            var request = builder.Build();
            request.AllowAutoRedirect = false;
            request.SuppressTrace = true;
            request.LogHttpError = false;
            request.SuppressHttpError = true;
            request.RequestTimeout = TimeSpan.FromSeconds(30);
            return request;
        }

        protected async Task<T> Read<T>(HttpRequestBuilder builder, CancellationToken token, string endpoint = null)
            where T : class
        {
            token.ThrowIfCancellationRequested();
            var request = Build(builder);
            try
            {
                var response = await Client.ExecuteAsync(request);
                token.ThrowIfCancellationRequested();
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    throw new ScanException("credentialsRejected", endpoint, (int)response.StatusCode);
                }

                if (response.StatusCode != HttpStatusCode.OK || response.HasHttpRedirect)
                {
                    throw new ScanException("invalidResponse", endpoint, (int)response.StatusCode);
                }

                return JsonSerializer.Deserialize<T>(response.Content, JsonSerializerOptions.Web) ?? throw new ScanException("invalidResponse", endpoint);
            }
            catch (Exception ex) when (ex is JsonException or WebException { Status: WebExceptionStatus.ReceiveFailure or WebExceptionStatus.ProtocolError })
            {
                throw new ScanException("invalidResponse", endpoint);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is TimeoutException or OperationCanceledException or WebException { Status: WebExceptionStatus.Timeout })
            {
                throw new ScanException("timeout", endpoint);
            }
            catch (Exception ex) when (ex is WebException or HttpRequestException)
            {
                throw new ScanException("unreachable", endpoint, (int?)(ex as HttpRequestException)?.StatusCode);
            }
        }

        protected Task<List<T>> Pages<T>(IApplicationSettings app, bool missing, bool includeEpisode, Func<T, int?> queueId, CancellationToken token)
        {
            var flag = app is SonarrSettings ? "includeUnknownSeriesItems" : "includeUnknownMovieItems";
            HttpRequestBuilder Page(int page, int size)
            {
                var request = missing ? Request(app, "wanted/missing").AddQueryParam("monitored", "true") : Request(app, "queue");
                request.AddQueryParam("page", page).AddQueryParam("pageSize", size);
                if (!missing)
                {
                    request.AddQueryParam("sortKey", "title").AddQueryParam("sortDirection", "ascending").AddQueryParam(flag, "true");
                    if (includeEpisode)
                    {
                        request.AddQueryParam("includeEpisode", "true");
                    }
                }

                return request;
            }

            return Pages<T>(Page, missing ? null : queueId, missing ? "incompleteLibrary" : "incompleteQueue", null, token);
        }

        protected async Task<List<T>> Pages<T>(Func<int, int, HttpRequestBuilder> request, Func<T, int?> queueId, string incomplete, string endpoint, CancellationToken token)
        {
            var ids = new HashSet<int>();
            var rows = new List<T>();
            var size = 100;
            int? total = null;
            for (var page = 1; ; page++)
            {
                var data = await Read<PageData<T>>(request(page, size), token, endpoint);
                if (data.Records == null || data.TotalRecords is null or < 0 || data.PageSize <= 0)
                {
                    throw new ScanException("invalidResponse", endpoint);
                }

                total ??= data.TotalRecords;
                if (data.Page != page || data.TotalRecords != total || (page > 1 && size != data.PageSize) ||
                    data.Records.Length != Math.Min(data.PageSize, total.Value - rows.Count))
                {
                    throw new ScanException(incomplete, endpoint);
                }

                size = data.PageSize;
                foreach (var row in data.Records)
                {
                    if (queueId != null)
                    {
                        var id = queueId(row) ?? throw new ScanException("invalidResponse", endpoint);
                        if (!ids.Add(id))
                        {
                            throw new ScanException(incomplete, endpoint);
                        }
                    }

                    rows.Add(row);
                }

                if (rows.Count == total)
                {
                    return rows;
                }
            }
        }
    }

    public class ArrQueueReader : ArrReader
    {
        public ArrQueueReader(IHttpClient client)
            : base(client)
        {
        }

        public record Download(string DownloadId, string Reference, string Title);
        private record QueueRow(int? Id, string DownloadId, string Title, string Status, string TrackedDownloadState);
        private record Candidate(string Path, string RelativePath, string DownloadId);

        public async Task<List<Download>> Queue(IApplicationSettings app, CancellationToken token)
        {
            var rows = await Pages<QueueRow>(app, false, false, row => string.IsNullOrWhiteSpace(row?.Status) ? null : row.Id, token);
            var downloads = new List<Download>();
            foreach (var group in rows.GroupBy(r => (r.DownloadId, Missing: SafeId(r.DownloadId) ? null : r.Id)))
            {
                var first = group.First();
                var eligible = Eligible(first);
                if (group.Any(r => Eligible(r) != eligible))
                {
                    throw new ScanException("incompleteQueue");
                }

                if (eligible)
                {
                    var id = group.Key.Missing == null ? first.DownloadId : null;
                    var reference = id ?? first.Id.ToString();
                    var title = group.Select(r => HashedFilenameScan.Leaf(r.Title)).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && !t.Any(char.IsControl));
                    downloads.Add(new Download(id, reference, title ?? reference));
                }
            }

            return downloads;
        }

        private static bool SafeId(string id) => !string.IsNullOrWhiteSpace(id) && !id.Any(c => c is '/' or '\\' || char.IsControl(c));

        private static bool Eligible(QueueRow row)
        {
            if (!row.Status.Equals("completed", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(row.TrackedDownloadState))
            {
                throw new ScanException("invalidResponse");
            }

            return row.TrackedDownloadState.ToLowerInvariant() is "importpending" or "importblocked";
        }

        public async Task<string[]> Preview(IApplicationSettings app, string id, CancellationToken token)
        {
            if (!SafeId(id))
            {
                throw new ScanException("missingDownloadId");
            }

            var request = Request(app, "manualimport").AddQueryParam("downloadId", id).AddQueryParam("filterExistingFiles", "true");
            var files = await Read<Candidate[]>(request, token);
            if (files.Any(f => f == null || (f.DownloadId != null && f.DownloadId != id)))
            {
                throw new ScanException("incompleteCandidates");
            }

            return files.Select(f => f.Path ?? f.RelativePath).ToArray();
        }
    }
}
