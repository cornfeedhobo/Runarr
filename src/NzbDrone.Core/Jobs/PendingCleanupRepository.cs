using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    internal record PendingCleanup
    {
        public string TransferKey { get; init; }
        public string DownloadId { get; init; }
        public string SonarrKey { get; init; }
        public int ApplicationId { get; init; }
        public int RunId { get; init; }
        public DateTime CreatedAt { get; init; }
        public string RemovalMethod { get; init; }
        public bool VerifierBound { get; init; }

        private static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        private static string Canonical(string url) => new Uri(url).AbsoluteUri.TrimEnd('/');
        private static string Key(string client, string id) => Digest($"{client.Length}:{client}{id.Length}:{id}");

        public static PendingCleanup Create(IApplicationSettings app, string client, string download, int appId, int runId, string method)
        {
            var sonarr = app as SonarrSettings;
            var bound = sonarr != null && client == sonarr.NzbDavClientName;
            var id = download.ToUpperInvariant();
            return new PendingCleanup
            {
                TransferKey = Key(bound ? Canonical(sonarr.NzbDavBaseUrl) : client.Trim().ToUpperInvariant(), id),
                DownloadId = id,
                SonarrKey = Digest(Canonical(app.BaseUrl)),
                ApplicationId = appId,
                RunId = runId,
                CreatedAt = DateTime.UtcNow,
                RemovalMethod = method,
                VerifierBound = bound
            };
        }

        public bool NeedsVerifier => VerifierBound && RemovalMethod == "removeFromClient";

        public bool CanVerify(IApplicationSettings app) => SonarrKey == Digest(Canonical(app.BaseUrl)) &&
            (!NeedsVerifier || (app is SonarrSettings sonarr && !string.IsNullOrWhiteSpace(sonarr.NzbDavBaseUrl) && TransferKey == Key(Canonical(sonarr.NzbDavBaseUrl), DownloadId)));
    }

    public class PendingCleanupRepository(IMainDatabase database)
    {
        internal List<PendingCleanup> ForApp(int applicationId)
        {
            using var db = database.OpenConnection();
            return db.Query<PendingCleanup>("""SELECT * FROM "PendingCleanup" WHERE "ApplicationId" = @applicationId """, new { applicationId }).AsList();
        }

        internal bool Exists(PendingCleanup claim)
        {
            using var db = database.OpenConnection();
            const string sql = """
                SELECT COUNT(*) FROM "PendingCleanup"
                WHERE "TransferKey" = @TransferKey OR ("ApplicationId" = @ApplicationId AND "DownloadId" = @DownloadId)
                """;
            return db.ExecuteScalar<int>(sql, claim) > 0;
        }

        internal bool Acquire(PendingCleanup claim)
        {
            using var db = database.OpenConnection();
            const string sql = """
                INSERT INTO "PendingCleanup" ("TransferKey", "DownloadId", "SonarrKey", "ApplicationId", "RunId", "CreatedAt", "RemovalMethod", "VerifierBound")
                VALUES (@TransferKey, @DownloadId, @SonarrKey, @ApplicationId, @RunId, @CreatedAt, @RemovalMethod, @VerifierBound)
                ON CONFLICT DO NOTHING
                """;
            return db.Execute(sql, claim) == 1;
        }

        internal void Release(PendingCleanup claim)
        {
            using var db = database.OpenConnection();
            db.Execute("""DELETE FROM "PendingCleanup" WHERE "TransferKey" = @TransferKey AND "RunId" = @RunId """, claim);
        }
    }
}
