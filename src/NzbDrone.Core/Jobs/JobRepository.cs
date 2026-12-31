using System;
using System.Collections.Generic;
using System.Data;
using Dapper;
using FluentValidation;
using FluentValidation.Results;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Jobs
{
    public interface IJobRepository : IBasicRepository<Job>
    {
        IEnumerable<Job> Due(DateTime now);
        bool TrySave(Job job, DateTime? expectedDue = null, bool requireRoot = false);
        bool TryDelete(Job job);
        bool Claim(Job job, JobRun run, IList<JobRunApp> apps, DateTime? due);
        bool Checkpoint(Job job, JobRun run, JobRunApp app);
        JobRun ActiveRun(int jobId);
    }

    public class JobRepository : BasicRepository<Job>, IJobRepository
    {
        public JobRepository(IMainDatabase database, IEventAggregator events)
            : base(database, events)
        {
        }

        public IEnumerable<Job> Due(DateTime now)
        {
            using var db = _database.OpenConnection();
            return db.Query<Job>("""SELECT * FROM "Jobs" WHERE "NextDueUtc" <= @now AND "State" NOT IN (@waiting, @running)""",
                new { now, waiting = JobState.Waiting, running = JobState.Running });
        }

        public JobRun ActiveRun(int jobId)
        {
            using var db = _database.OpenConnection();
            return db.QuerySingleOrDefault<JobRun>("""SELECT * FROM "JobRuns" WHERE "JobId" = @jobId AND "ExpiresAt" IS NULL""", new { jobId });
        }

        public bool TrySave(Job job, DateTime? expectedDue = null, bool requireRoot = false) => Write(job, expectedDue, null, requireRoot);

        private bool Write(Job job, DateTime? expectedDue, Func<IDbConnection, IDbTransaction, bool> claim, bool requireRoot = false)
        {
            const string sql = """
                UPDATE "Jobs" SET "Name" = @Name, "JobType" = @JobType, "ApplicationIds" = @ApplicationIds,
                    "SearchScope" = @SearchScope, "ConcurrentSearches" = @ConcurrentSearches, "CleanupOptions" = @CleanupOptions,
                    "IntervalMinutes" = @IntervalMinutes, "NextDueUtc" = @NextDueUtc,
                    "State" = @State, "Revision" = "Revision" + 1
                WHERE "Id" = @Id AND "Revision" = @Revision
                """;
            var query = expectedDue.HasValue ? sql + " AND \"NextDueUtc\" = @expectedDue" : sql;
            if (claim != null)
            {
                query += " AND \"State\" NOT IN (@waiting,@running)";
            }

            var parameters = new DynamicParameters(job);
            parameters.Add("expectedDue", expectedDue);
            parameters.Add("waiting", JobState.Waiting);
            parameters.Add("running", JobState.Running);
            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction();
            if (requireRoot)
            {
                // SQLite already holds a write lock. Serialize with final-root deletion on Postgres too.
                if (_database.DatabaseType == DatabaseType.PostgreSQL)
                {
                    db.Execute("""LOCK TABLE "RootFolders" IN SHARE MODE""", transaction: tx);
                }

                if (!db.ExecuteScalar<bool>("""SELECT EXISTS (SELECT 1 FROM "RootFolders")""", transaction: tx))
                {
                    throw new ValidationException(new[] { new ValidationFailure("CleanupOptions", "Add a download root in Settings → Media Management before checking audio.") });
                }

                if (job.Id == 0)
                {
                    Insert(db, tx, job);
                    tx.Commit();
                    ModelCreated(job);
                    return true;
                }
            }

            if (db.Execute(query, parameters, tx) != 1 || (claim != null && !claim(db, tx)))
            {
                return false;
            }

            tx.Commit();
            job.Revision++;
            return true;
        }

        public bool Claim(Job job, JobRun run, IList<JobRunApp> apps, DateTime? due)
        {
            const string insert = """
                INSERT INTO "JobRuns" ("JobId","JobName","JobType","Trigger","AcceptedAt","State")
                VALUES (@JobId,@JobName,@JobType,@Trigger,@AcceptedAt,@State) RETURNING "Id"
                """;
            const string child = """
                INSERT INTO "JobRunApps" ("RunId","Ordinal","ApplicationId","ApplicationName","State")
                VALUES (@RunId,@Ordinal,@ApplicationId,@ApplicationName,@State)
                """;
            return Write(job, due, (db, tx) =>
            {
                run.Id = db.ExecuteScalar<int>(insert, run, tx);
                foreach (var app in apps)
                {
                    app.RunId = run.Id;
                }

                return db.Execute(child, apps, tx) == apps.Count && apps.Count > 0;
            });
        }

        public bool Checkpoint(Job job, JobRun run, JobRunApp app)
        {
            // The runner holds the original settings. Only advance state and the current schedule.
            const string progress = """
                UPDATE "Jobs" SET "State" = @State, "Revision" = "Revision" + 1
                WHERE "Id" = @Id AND "State" IN (@waiting,@running)
                RETURNING "IntervalMinutes", "NextDueUtc"
                """;
            const string parent = """
                UPDATE "JobRuns" SET "State" = @State, "StartedAt" = @StartedAt, "FinishedAt" = @FinishedAt, "ExpiresAt" = @ExpiresAt
                WHERE "Id" = @Id AND "JobId" = @JobId AND "ExpiresAt" IS NULL
                """;
            const string child = """
                UPDATE "JobRunApps" SET "State" = @State, "StartedAt" = @StartedAt, "FinishedAt" = @FinishedAt, "Evidence" = @Evidence
                WHERE "RunId" = @RunId AND "Ordinal" = @Ordinal AND "State" = @previous
                """;
            const string unfinished = """
                UPDATE "JobRunApps" SET "State" = @State, "Evidence" = @evidence
                WHERE "RunId" = @Id AND "State" IN (@waiting,@running)
                """;

            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction();
            var current = db.QuerySingleOrDefault<Job>(progress, new { job.Id, job.State, waiting = JobState.Waiting, running = JobState.Running }, tx);
            if (current == null || job.Id != run.JobId || db.Execute(parent, run, tx) != 1)
            {
                return false;
            }

            if (run.FinishedAt is DateTime finished && current.NextDueUtc <= finished)
            {
                var next = JobSchedule.Next(current, finished);
                db.Execute("""UPDATE "Jobs" SET "NextDueUtc" = @next WHERE "Id" = @Id""", new { job.Id, next }, tx);
            }

            if (app == null)
            {
                var state = run.State == JobState.Interrupted ? JobState.Interrupted : JobState.Failed;
                var evidence = state == JobState.Interrupted ? null : new AppEvidence
                {
                    Reason = "runnerFailure",
                    Search = run.JobType == Job.SearchType ? new SearchEvidence("failed") : null
                };
                db.Execute(unfinished, new { run.Id, State = state, evidence, waiting = JobState.Waiting, running = JobState.Running }, tx);
            }
            else
            {
                var values = new DynamicParameters(app);
                values.Add("previous", app.State == JobState.Running ? JobState.Waiting : JobState.Running);
                if (app.RunId != run.Id || db.Execute(child, values, tx) != 1)
                {
                    return false;
                }
            }

            tx.Commit();
            job.Revision++;
            return true;
        }

        public bool TryDelete(Job job)
        {
            using var db = _database.OpenConnection();
            return db.Execute("""DELETE FROM "Jobs" WHERE "Id" = @Id AND "Revision" = @Revision""", job) == 1;
        }
    }
}
