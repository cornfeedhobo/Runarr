using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json.Serialization;
using Dapper;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    public class JobHistoryRow
    {
        public int Id { get; set; }
        public int RunId { get; set; }
        public int Ordinal { get; set; }
        public int JobId { get; set; }
        public string JobName { get; set; }
        public string JobType { get; set; }
        public bool JobMissing { get; set; }
        public string Trigger { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public DateTime? RunStartedAt { get; set; }
        public DateTime? RunFinishedAt { get; set; }
        public JobState RunState { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public int? ApplicationId { get; set; }
        public string ApplicationName { get; set; }
        public bool ApplicationMissing { get; set; }
        public JobState State { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
    }

    public class JobHistoryDetail : JobHistoryRow
    {
        public DateTime ServerTime { get; set; }
        public JobProgress Progress { get; set; }
        [JsonIgnore]
        public AppEvidence Evidence { get; set; }
        public CleanupEvidence Cleanup => Evidence?.Cleanup;
        public SearchEvidence Search => Evidence?.Search;
        public Counts Counts => Evidence?.Counts;
        public List<Finding> Findings => Evidence?.Findings;
        public List<UncheckedDownload> Unchecked => Evidence?.Unchecked;
        public string Reason => Evidence?.Reason;
    }

    public class JobHistoryRepository
    {
        private const string Visible = """(r."ExpiresAt" IS NULL OR r."ExpiresAt" > @now)""";
        private readonly IMainDatabase _database;

        public JobHistoryRepository(IMainDatabase database)
        {
            _database = database;
        }

        public Dictionary<int, LatestAttempt> Latest(int[] ids, DateTime now)
        {
            if (ids.Length == 0)
            {
                return new();
            }

            using var db = _database.OpenConnection();
            var filter = db is Npgsql.NpgsqlConnection ? "r.\"JobId\" = ANY(@ids)" : "r.\"JobId\" IN @ids";
            var sql = $"""
                SELECT r.*, a.* FROM "JobRuns" r JOIN "JobRunApps" a ON a."RunId" = r."Id"
                WHERE r."Id" IN (
                    SELECT MAX(r."Id") FROM "JobRuns" r WHERE {filter} AND {Visible} GROUP BY r."JobId"
                ) ORDER BY r."Id", a."Ordinal"
                """;
            var latest = new Dictionary<int, LatestAttempt>();
            var groups = db.Query<JobRun, JobRunApp, (JobRun Run, JobRunApp App)>(sql, (r, a) => (r, a), new { ids, now });
            foreach (var group in groups.GroupBy(x => x.Run.JobId))
            {
                var run = group.First().Run;
                var attempt = new LatestAttempt
                {
                    Trigger = run.Trigger,
                    JobType = run.JobType,
                    StartedAt = run.StartedAt,
                    FinishedAt = run.State == JobState.Interrupted ? null : run.FinishedAt
                };
                latest.Add(run.JobId, attempt);
                var apps = group.Select(x => x.App).ToList();
                foreach (var app in apps)
                {
                    var result = apps.Count == 1 ? attempt : new ApplicationResult();
                    result.ApplicationId = app.ApplicationId;
                    result.ApplicationName = app.ApplicationName;
                    result.Cleanup = app.Evidence?.Cleanup;
                    result.Search = app.Evidence?.Search;
                    result.Reason = app.Evidence?.Reason;
                    result.Counts = app.Evidence?.Counts;
                    result.Findings = app.Evidence?.Findings;
                    result.Unchecked = app.Evidence?.Unchecked;
                    if (apps.Count > 1)
                    {
                        attempt.Results ??= new();
                        attempt.Results.Add(result);
                    }
                }

                if (apps.Count > 1)
                {
                    var counts = apps.Select(a => a.Evidence?.Counts).Where(c => c != null).ToList();
                    if (counts.Count > 0)
                    {
                        attempt.Counts = new Counts(counts.Sum(c => c.Eligible), counts.Sum(c => c.Checked), counts.Sum(c => c.Flagged), counts.Sum(c => c.Unchecked));
                    }
                }
            }

            return latest;
        }

        public const int PageSize = 20;

        private const string Columns = """
            a."Id", a."RunId", a."Ordinal", a."ApplicationId", a."ApplicationName",
            a."State", a."StartedAt", a."FinishedAt", r."JobId", r."JobName", r."JobType", r."Trigger",
            r."AcceptedAt", r."StartedAt" AS "RunStartedAt", r."FinishedAt" AS "RunFinishedAt",
            r."State" AS "RunState", r."ExpiresAt", (j."Id" IS NULL) AS "JobMissing",
            (a."ApplicationId" IS NOT NULL AND c."Id" IS NULL) AS "ApplicationMissing"
            """;
        private const string From = """FROM "JobRuns" r JOIN "JobRunApps" a ON a."RunId" = r."Id" """;
        private const string References = """
            LEFT JOIN "Jobs" j ON j."Id" = r."JobId"
            LEFT JOIN "Applications" c ON c."Id" = a."ApplicationId"
            """;

        public (int Number, int Total, DateTime? NextExpiry, List<JobHistoryRow> Records) Page(int? jobId, int page, bool ascending, DateTime now)
        {
            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction(db is Npgsql.NpgsqlConnection ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable);
            var filter = jobId.HasValue ? Visible + " AND r.\"JobId\" = @jobId" : Visible;
            var total = db.ExecuteScalar<int>($"SELECT COUNT(*) {From} WHERE {filter}", new { jobId, now }, tx);
            var expirySql = $"""SELECT r."ExpiresAt" FROM "JobRuns" r WHERE {filter} AND r."ExpiresAt" IS NOT NULL ORDER BY r."ExpiresAt" LIMIT 1""";
            var expiry = db.QueryFirstOrDefault<DateTime?>(expirySql, new { jobId, now }, tx);
            var number = Math.Min(page, (Math.Max(0, total - 1) / PageSize) + 1);
            var direction = ascending ? "ASC" : "DESC";
            var sql = $"""
                SELECT {Columns} {From} {References}
                WHERE {filter}
                ORDER BY CASE WHEN COALESCE(r."AcceptedAt",r."StartedAt") IS NULL THEN 1 ELSE 0 END,
                    COALESCE(r."AcceptedAt",r."StartedAt") {direction}, r."Id" {direction}, a."Ordinal"
                LIMIT @size OFFSET @skip
                """;
            var rows = db.Query<JobHistoryRow>(sql, new { jobId, now, size = PageSize, skip = (number - 1) * PageSize }, tx).ToList();
            tx.Commit();
            return (number, total, expiry, rows);
        }

        public JobHistoryDetail Detail(int id, DateTime now)
        {
            using var db = _database.OpenConnection();
            const string sql = $"""SELECT {Columns}, a."Evidence" {From} {References} WHERE a."Id" = @id AND {Visible}""";
            var detail = db.QuerySingleOrDefault<JobHistoryDetail>(sql, new { id, now });
            if (detail != null)
            {
                detail.ServerTime = now;
            }

            return detail;
        }

        public void Trim(DateTime now)
        {
            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction();
            const string expired = """SELECT "Id" FROM "JobRuns" WHERE "ExpiresAt" <= @now""";
            db.Execute($"""DELETE FROM "JobRunApps" WHERE "RunId" IN ({expired})""", new { now }, tx);
            db.Execute("""DELETE FROM "JobRuns" WHERE "ExpiresAt" <= @now""", new { now }, tx);
            tx.Commit();
        }
    }
}
