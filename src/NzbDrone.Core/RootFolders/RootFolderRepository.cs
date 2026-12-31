using System.Data;
using System.Linq;
using System.Net;
using Dapper;
using FluentValidation;
using FluentValidation.Results;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RootFolders
{
    public interface IRootFolderRepository : IBasicRepository<RootFolder>
    {
        int? TryAdd(string path, string pathKey);
        (bool Removed, bool JobsChanged) Remove(int id);
        RemotePathMapping[] Mappings(int? applicationId = null);
        RemotePathMapping SaveMapping(int? id, int applicationId, string remotePath, int rootFolderId);
        bool RemoveMapping(int id);
    }

    public class RootFolderRepository : BasicRepository<RootFolder>, IRootFolderRepository
    {
        private const string SelectMappings = """
            SELECT m.*, r."Path" AS "LocalPath" FROM "RemotePathMappings" m
            JOIN "RootFolders" r ON m."RootFolderId" = r."Id"
            """;

        private readonly IEventAggregator _events;

        public RootFolderRepository(IMainDatabase database, IEventAggregator events)
            : base(database, events)
        {
            _events = events;
        }

        private void LockRoots(IDbConnection db, IDbTransaction tx)
        {
            if (_database.DatabaseType == DatabaseType.PostgreSQL)
            {
                db.Execute("""LOCK TABLE "RootFolders" IN SHARE ROW EXCLUSIVE MODE""", transaction: tx);
            }
        }

        public (bool Removed, bool JobsChanged) Remove(int id)
        {
            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction();
            LockRoots(db, tx);
            if (db.ExecuteScalar<bool>("""SELECT EXISTS (SELECT 1 FROM "RemotePathMappings" WHERE "RootFolderId" = @id)""", new { id }, tx))
            {
                throw Invalid("RootFolderId", "Remove or edit the remote path mappings that use this root folder first.");
            }

            if (db.Execute("""DELETE FROM "RootFolders" WHERE "Id" = @id""", new { id }, tx) == 0)
            {
                return (false, false);
            }

            var changed = !db.ExecuteScalar<bool>("""SELECT EXISTS (SELECT 1 FROM "RootFolders")""", transaction: tx) &&
                ResetConfirmation(db, tx);

            tx.Commit();
            return (true, changed);
        }

        private static bool ResetConfirmation(IDbConnection db, IDbTransaction tx, int? applicationId = null, int previousId = 0)
        {
            var changed = false;
            const string select = """SELECT "Id", "Revision", "ApplicationIds", "CleanupOptions" FROM "Jobs" WHERE "JobType" = @type""";
            const string reset = """
                UPDATE "Jobs" SET "CleanupOptions" = @options, "Revision" = "Revision" + 1
                WHERE "Id" = @Id AND "Revision" = @Revision
                """;
            foreach (var job in db.Query<Job>(select, new { type = RemoveLocalizedReleases.TypeId }, tx))
            {
                if (job.CleanupOptions is not { ConfirmEnabled: true, KeepAudioLanguages: not null } ||
                    (applicationId.HasValue && !job.ApplicationIds.Contains(applicationId.Value) && !job.ApplicationIds.Contains(previousId)))
                {
                    continue;
                }

                var options = job.CleanupOptions with { ConfirmEnabled = false };
                if (db.Execute(reset, new { job.Id, job.Revision, options }, tx) != 1)
                {
                    throw new NzbDroneClientException(HttpStatusCode.Conflict, "Job changed. Refresh and try again.");
                }

                changed = true;
            }

            return changed;
        }

        private static ValidationException Invalid(string field, string message) => new(new[] { new ValidationFailure(field, message) });

        public RemotePathMapping[] Mappings(int? applicationId = null)
        {
            using var db = _database.OpenConnection();
            var filter = applicationId.HasValue ? """ WHERE m."ApplicationId" = @applicationId""" : "";
            return db.Query<RemotePathMapping>(SelectMappings + filter + """ ORDER BY m."ApplicationId", m."RemotePath" """, new { applicationId }).ToArray();
        }

        public RemotePathMapping SaveMapping(int? id, int applicationId, string remotePath, int rootFolderId)
        {
            remotePath = RemotePathMapping.Canonical(remotePath)?.TrimEnd('/') ??
                throw Invalid("RemotePath", "Enter an absolute remote directory without . or .. segments.");

            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction();
            LockRoots(db, tx);
            var previous = id.HasValue ? db.QuerySingleOrDefault<RemotePathMapping>(SelectMappings + """ WHERE m."Id" = @id""", new { id }, tx)
                ?? throw new ModelNotFoundException(typeof(RemotePathMapping), id.Value) : null;
            var args = new { id, applicationId, remotePath, rootFolderId };
            if (!db.ExecuteScalar<bool>("""SELECT EXISTS (SELECT 1 FROM "Applications" WHERE "Id" = @applicationId)""", args, tx))
            {
                throw Invalid("ApplicationId", "Select a saved application.");
            }

            var localPath = db.QuerySingleOrDefault<string>("""SELECT "Path" FROM "RootFolders" WHERE "Id" = @rootFolderId""", args, tx)
                ?? throw Invalid("RootFolderId", "Select a configured root folder.");
            if (previous != null && previous.ApplicationId == applicationId && previous.RemotePath == remotePath && previous.RootFolderId == rootFolderId)
            {
                return previous;
            }

            if (db.ExecuteScalar<bool>("""SELECT EXISTS (SELECT 1 FROM "RemotePathMappings" WHERE "ApplicationId" = @applicationId AND "RemotePath" = @remotePath AND "Id" <> COALESCE(@id, 0))""", args, tx))
            {
                throw Invalid("RemotePath", "This application already has a mapping for that remote path.");
            }

            const string insert = """
                INSERT INTO "RemotePathMappings" ("ApplicationId", "RemotePath", "RootFolderId")
                VALUES (@applicationId, @remotePath, @rootFolderId) RETURNING "Id"
                """;
            const string update = """
                UPDATE "RemotePathMappings" SET "ApplicationId" = @applicationId, "RemotePath" = @remotePath, "RootFolderId" = @rootFolderId
                WHERE "Id" = @id RETURNING "Id"
                """;
            var key = db.QuerySingle<int>(id.HasValue ? update : insert, args, tx);
            var changed = ResetConfirmation(db, tx, applicationId, previous?.ApplicationId ?? 0);
            tx.Commit();
            if (changed)
            {
                _events.PublishEvent(new JobsUpdatedEvent());
            }

            return new RemotePathMapping { Id = key, ApplicationId = applicationId, RemotePath = remotePath, RootFolderId = rootFolderId, LocalPath = localPath };
        }

        public bool RemoveMapping(int id)
        {
            using var db = _database.OpenConnection();
            using var tx = db.BeginTransaction();
            LockRoots(db, tx);
            var appId = db.QuerySingleOrDefault<int?>("""DELETE FROM "RemotePathMappings" WHERE "Id" = @id RETURNING "ApplicationId" """, new { id }, tx);
            if (!appId.HasValue)
            {
                return false;
            }

            var changed = ResetConfirmation(db, tx, appId);
            tx.Commit();
            if (changed)
            {
                _events.PublishEvent(new JobsUpdatedEvent());
            }

            return true;
        }

        public int? TryAdd(string path, string pathKey)
        {
            using var db = _database.OpenConnection();
            const string sql = """
                INSERT INTO "RootFolders" ("Path", "PathKey") VALUES (@path, @pathKey)
                ON CONFLICT ("PathKey") DO NOTHING RETURNING "Id"
                """;
            return db.QuerySingleOrDefault<int?>(sql, new { path, pathKey });
        }
    }
}
