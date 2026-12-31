using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RootFolders
{
    public record FolderStatus(RootFolder Root, bool Accessible, long? FreeSpace);

    public interface IRootFolderService
    {
        Task<FolderStatus[]> All();
        Task<FolderStatus> Get(int id);
        Task<FolderStatus> Add(string path);
        bool Remove(int id);
    }

    public class RootFolderService(IRootFolderRepository repository, IDiskProvider disk, Logger logger, IEventAggregator events) : IRootFolderService
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
        private readonly SemaphoreSlim _slots = new(4);
        private readonly Dictionary<string, Task<bool>> _reads = new();
        private readonly Dictionary<string, Task<long?>> _space = new();

        public async Task<FolderStatus[]> All()
        {
            var roots = repository.All().OrderBy(r => r.Path, StringComparer.Ordinal).ToList();
            using var deadline = new CancellationTokenSource(Timeout);
            return await Task.WhenAll(roots.Select(root => Observe(root, deadline.Token)));
        }

        public async Task<FolderStatus> Get(int id)
        {
            var root = repository.Get(id);
            using var deadline = new CancellationTokenSource(Timeout);
            return await Observe(root, deadline.Token);
        }

        public async Task<FolderStatus> Add(string path)
        {
            path = Normalize(path);
            var root = new RootFolder { Path = path, PathKey = OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path };
            using var deadline = new CancellationTokenSource(Timeout);
            var status = await Observe(root, deadline.Token);
            if (!status.Accessible)
            {
                throw Invalid("Select an existing directory that Runarr can read.");
            }

            root.Id = repository.TryAdd(path, root.PathKey) ?? throw Invalid("This root folder is already configured.");
            return status;
        }

        public bool Remove(int id)
        {
            var (removed, changed) = repository.Remove(id);
            if (changed)
            {
                events.PublishEvent(new JobsUpdatedEvent());
            }

            return removed;
        }

        private static ValidationException Invalid(string message) => new(new[] { new ValidationFailure("Path", message) });

        private static string Normalize(string path)
        {
            try
            {
                if (Path.IsPathFullyQualified(path) && path.IsPathValid(PathValidationType.CurrentOs))
                {
                    return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                throw Invalid("Enter a valid absolute directory path.");
            }

            throw Invalid("Enter a valid absolute directory path.");
        }

        private async Task<FolderStatus> Observe(RootFolder root, CancellationToken token)
        {
            bool Read()
            {
                // Enumerating even an empty directory verifies read access without writing a test file.
                disk.FolderEmpty(root.Path);
                return true;
            }

            var accessible = await Probe(_reads, root.PathKey, Read, token);
            var bytes = accessible ? await Probe(_space, root.PathKey, () => disk.GetAvailableSpace(root.Path), token) : null;
            return new FolderStatus(root, accessible, bytes >= 0 ? bytes : null);
        }

        private async Task<T> Probe<T>(Dictionary<string, Task<T>> pending, string key, Func<T> read, CancellationToken token)
        {
            async Task<T> Run()
            {
                var acquired = false;
                try
                {
                    await _slots.WaitAsync(token);
                    acquired = true;
                    token.ThrowIfCancellationRequested();
                    return read();
                }
                catch (Exception ex)
                {
                    logger.Debug(ex, "Unable to check root folder");
                    return default;
                }
                finally
                {
                    if (acquired)
                    {
                        _slots.Release();
                    }

                    lock (pending)
                    {
                        pending.Remove(key);
                    }
                }
            }

            Task<T> task;
            lock (pending)
            {
                if (!pending.TryGetValue(key, out task))
                {
                    task = Task.Run(Run);
                    pending.Add(key, task);
                }
            }

            // A blocked filesystem call keeps its slot until it returns, even after the caller times out.
            try
            {
                return await task.WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                return default;
            }
        }
    }
}
