using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using Dapper;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(48)]
    public class JobHistory : NzbDroneMigrationBase
    {
        private sealed class LegacyAttempt : ApplicationResult
        {
            public string JobType { get; set; }
            public string Trigger { get; set; }
            public DateTime? StartedAt { get; set; }
            public DateTime? FinishedAt { get; set; }
            public List<ApplicationResult> Results { get; set; }
        }

        protected override void MainDbUpgrade()
        {
            Create.TableForModel("JobRuns")
                .WithColumn("JobId").AsInt32().NotNullable()
                .WithColumn("JobName").AsString().Nullable()
                .WithColumn("JobType").AsString().NotNullable()
                .WithColumn("Trigger").AsString().NotNullable()
                .WithColumn("AcceptedAt").AsDateTimeOffset().Nullable()
                .WithColumn("StartedAt").AsDateTimeOffset().Nullable()
                .WithColumn("FinishedAt").AsDateTimeOffset().Nullable()
                .WithColumn("State").AsInt32().NotNullable()
                .WithColumn("ExpiresAt").AsDateTimeOffset().Nullable();

            Create.TableForModel("JobRunApps")
                .WithColumn("RunId").AsInt32().NotNullable().ForeignKey("JobRuns", "Id")
                .WithColumn("Ordinal").AsInt32().NotNullable()
                .WithColumn("ApplicationId").AsInt32().Nullable()
                .WithColumn("ApplicationName").AsString().Nullable()
                .WithColumn("State").AsInt32().NotNullable()
                .WithColumn("StartedAt").AsDateTimeOffset().Nullable()
                .WithColumn("FinishedAt").AsDateTimeOffset().Nullable()
                .WithColumn("Evidence").AsString().Nullable();

            Create.Index().OnTable("JobRuns").OnColumn("JobId").Ascending().OnColumn("Id").Ascending();
            Create.Index().OnTable("JobRuns").OnColumn("ExpiresAt").Ascending();
            Create.Index().OnTable("JobRunApps").OnColumn("RunId").Ascending().OnColumn("Ordinal").Ascending().WithOptions().Unique();
            Create.Index().OnTable("JobRunApps").OnColumn("RunId").Ascending().OnColumn("ApplicationId").Ascending().WithOptions().Unique();

            Execute.WithConnection(Import);

            // Native DROP COLUMN preserves SQLite's identity sequence even after deleting the highest ID.
            Execute.Sql("""ALTER TABLE "Jobs" DROP COLUMN "LatestAttempt" """);
        }

        private static string SafeReason(string reason) => reason switch
        {
            null or "allHashNames" or "credentialsRejected" or "unreachable" or "timeout" or "invalidResponse" or
            "incompleteQueue" or "noCandidates" or "missingDownloadId" or "incompleteCandidates" or
            "missingTarget" or "runnerFailure" => reason,
            _ => "runnerFailure"
        };

        private static AppEvidence ImportEvidence(ApplicationResult result)
        {
            return new AppEvidence
            {
                Reason = SafeReason(result.Reason),
                Counts = result.Counts,
                Findings = result.Findings?.Select(f => new Finding(
                    QueueRemoveDownloadsWithHashFilenames.Leaf(f.Reference),
                    QueueRemoveDownloadsWithHashFilenames.Leaf(f.Title),
                    f.Filenames?.Select(QueueRemoveDownloadsWithHashFilenames.Leaf).ToArray() ?? [],
                    SafeReason(f.Reason))).ToList(),
                Unchecked = result.Unchecked?.Select(u => new UncheckedDownload(
                    QueueRemoveDownloadsWithHashFilenames.Leaf(u.Reference),
                    QueueRemoveDownloadsWithHashFilenames.Leaf(u.Title),
                    SafeReason(u.Reason))).ToList()
            };
        }

        private static void Import(IDbConnection db, IDbTransaction tx)
        {
            var now = DateTime.UtcNow;
            var runs = 0;
            var apps = 0;
            var jobs = db.Query<(int Id, JobState State, string Json)>(
                """SELECT "Id","State","LatestAttempt" FROM "Jobs" WHERE "LatestAttempt" IS NOT NULL ORDER BY "Id" """, transaction: tx);
            foreach (var job in jobs)
            {
                LegacyAttempt attempt;
                try
                {
                    attempt = JsonSerializer.Deserialize<LegacyAttempt>(job.Json, JsonSerializerOptions.Web);
                }
                catch (JsonException)
                {
                    throw new InvalidOperationException($"Invalid saved report for job {job.Id}");
                }

                if (attempt == null)
                {
                    continue;
                }

                if (attempt.Trigger is not ("manual" or "scheduled") || attempt.Results is { Count: 0 })
                {
                    throw new InvalidOperationException($"Incomplete saved report for job {job.Id}");
                }

                var busy = job.State is JobState.Waiting or JobState.Running;
                var state = busy ? JobState.Interrupted : job.State;
                var started = attempt.StartedAt?.ToUniversalTime();
                var finished = busy ? now : attempt.FinishedAt?.ToUniversalTime();
                var expires = (finished ?? started ?? now).AddDays(30);
                if (expires <= now)
                {
                    continue;
                }

                const string insertRun = """
                    INSERT INTO "JobRuns" ("JobId","JobType","Trigger","StartedAt","FinishedAt","State","ExpiresAt")
                    VALUES (@Id,@type,@Trigger,@started,@finished,@state,@expires) RETURNING "Id"
                    """;
                var runId = db.ExecuteScalar<int>(insertRun, new { job.Id, type = attempt.JobType ?? "hashedFilenames", attempt.Trigger, started, finished, state, expires }, tx);
                runs++;
                var targets = attempt.Results ?? [attempt];
                for (var ordinal = 0; ordinal < targets.Count; ordinal++)
                {
                    var target = targets[ordinal];
                    var single = attempt.Results == null;
                    var outcome = single && !busy ? state :
                        target.Counts != null ? (target.Counts.Unchecked > 0 ? JobState.Partial : JobState.Succeeded) :
                        target.Reason == null && state == JobState.Interrupted ? JobState.Interrupted : JobState.Failed;
                    var evidence = ImportEvidence(target);
                    const string insertApp = """
                        INSERT INTO "JobRunApps" ("RunId","Ordinal","ApplicationId","ApplicationName","State","StartedAt","FinishedAt","Evidence")
                        VALUES (@runId,@ordinal,@ApplicationId,@ApplicationName,@outcome,@start,@end,@evidence)
                        """;
                    var app = new
                    {
                        runId, ordinal, target.ApplicationId, target.ApplicationName, outcome,
                        start = single ? started : null, end = single && !busy ? finished : null, evidence
                    };
                    db.Execute(insertApp, app, tx);
                    apps++;
                }
            }

            const string interrupt = """UPDATE "Jobs" SET "State" = @interrupted WHERE "State" IN (@waiting, @running)""";
            db.Execute(interrupt, new { interrupted = JobState.Interrupted, waiting = JobState.Waiting, running = JobState.Running }, tx);
            if (db.ExecuteScalar<int>("""SELECT COUNT(*) FROM "JobRuns" """, transaction: tx) != runs ||
                db.ExecuteScalar<int>("""SELECT COUNT(*) FROM "JobRunApps" """, transaction: tx) != apps)
            {
                throw new InvalidOperationException("Incomplete job history import");
            }
        }
    }
}
