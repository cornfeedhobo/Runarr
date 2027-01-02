using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using FluentValidation;
using FluentValidation.Results;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Jobs
{
    public class JobService
    {
        private readonly IJobRepository _jobs;
        private readonly IRootFolderRepository _roots;
        private readonly IApplicationsRepository _applications;
        private readonly IEventAggregator _events;
        private readonly Dictionary<string, IJobHandler> _handlers;

        public JobService(IJobRepository jobs, IApplicationsRepository applications, IEventAggregator events, IEnumerable<IJobHandler> handlers, IRootFolderRepository roots)
        {
            _jobs = jobs;
            _roots = roots;
            _applications = applications;
            _events = events;
            _handlers = handlers.ToDictionary(h => h.Type.Id);
        }

        public IEnumerable<JobType> Types => _handlers.Values.Select(h =>
            h.Type.Id == RemoveLocalizedReleases.TypeId ? h.Type with { HasRootFolders = _roots.HasItems() } : h.Type);

        public string[] AudioRoots(Job job) => job.JobType == RemoveLocalizedReleases.TypeId && job.CleanupOptions?.KeepAudioLanguages != null
            ? _roots.All().OrderBy(r => r.Id).Select(r => r.Path).ToArray()
            : null;

        public RemotePathMapping[] Mappings(int applicationId) => _roots.Mappings(applicationId);

        public IJobHandler Handler(string type)
        {
            if (type == null || !_handlers.TryGetValue(type, out var handler))
            {
                throw new ValidationException(new[] { new ValidationFailure("JobType", "Select a supported job type") });
            }

            return handler;
        }

        private static bool Compatible(ApplicationDefinition app, JobType type)
        {
            return app?.Settings is IApplicationSettings settings && type.Implementations.Contains(app.Implementation) &&
                   settings.GetType().Name == app.Implementation + "Settings" && settings.Validate().IsValid;
        }

        public ApplicationDefinition Target(int id, JobType type)
        {
            var app = _applications.Find(id);
            return Compatible(app, type) ? app : null;
        }

        public IEnumerable<Job> All() => _jobs.All();

        public Dictionary<int, string> Targets(string type)
        {
            var definition = Handler(type).Type;
            return _applications.All().Where(a => Compatible(a, definition)).ToDictionary(a => a.Id, a => a.Name);
        }

        public Job Get(int id) => _jobs.Get(id);

        public Job Idle(int id)
        {
            var job = Get(id);
            if (job.IsBusy())
            {
                throw new NzbDroneClientException(HttpStatusCode.Conflict, "Job is already running");
            }

            return job;
        }

        public Job Save(int? id, string name, string type, List<int> applicationIds, int? intervalMinutes, string searchScope = null, bool? concurrentSearches = null, CleanupOptions cleanupOptions = null)
        {
            var job = id.HasValue ? Get(id.Value) : new Job();
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ValidationException(new[] { new ValidationFailure("Name", "Enter a job name") });
            }

            if (type == Job.SearchType && !Job.IsSearchScope(searchScope ?? Job.DefaultScope))
            {
                throw new ValidationException(new[] { new ValidationFailure("SearchScope", "Select a supported search scope") });
            }

            var requireRoot = false;
            if (type == RemoveLocalizedReleases.TypeId)
            {
                cleanupOptions = cleanupOptions?.Normalized();
                if (cleanupOptions?.ValidLanguages() != true || !cleanupOptions.IsValid())
                {
                    throw new ValidationException(new[] { new ValidationFailure("CleanupOptions", "Choose Title only or Audio only, select languages for that method alone and choose valid cleanup actions.") });
                }

                var unchangedPreview = job.JobType == type && job.CleanupOptions != null && !cleanupOptions.ConfirmEnabled &&
                    cleanupOptions.SameSettings(job.CleanupOptions with { ConfirmEnabled = false }) &&
                    name.Trim() == job.Name && intervalMinutes == job.IntervalMinutes &&
                    applicationIds != null && applicationIds.SequenceEqual(job.ApplicationIds);
                requireRoot = cleanupOptions.KeepAudioLanguages != null && !unchangedPreview;

                if (id.HasValue && !cleanupOptions.SameSelection(job.CleanupOptions))
                {
                    cleanupOptions = cleanupOptions with { ConfirmEnabled = false };
                }
            }

            if ((type is QueueRemoveDownloadsFromTheWrongSeries.TypeId or QueueRemoveDownloadsWithHashFilenames.TypeId) && (cleanupOptions?.IsValid() == false || cleanupOptions?.HasLanguageOptions() == true))
            {
                throw new ValidationException(new[] { new ValidationFailure("CleanupOptions", "Select a supported removal method and blocklist option.") });
            }

            var targets = Targets(type);
            if (applicationIds == null || applicationIds.Count == 0 || applicationIds.Distinct().Count() != applicationIds.Count ||
                !applicationIds.All(targets.ContainsKey))
            {
                throw new ValidationException(new[] { new ValidationFailure("ApplicationIds", "Select one or more compatible saved applications, each only once") });
            }

            var now = DateTime.UtcNow;
            JobSchedule.Set(job, intervalMinutes, now);
            if (id.HasValue && !job.ApplicationIds.Any(targets.ContainsKey))
            {
                job.NextDueUtc = JobSchedule.Next(job, now);
            }

            job.Name = name.Trim();
            job.JobType = type;
            job.SearchScope = type == Job.SearchType ? searchScope ?? Job.DefaultScope : null;
            job.ConcurrentSearches = type == Job.SearchType ? concurrentSearches ?? false : null;
            job.CleanupOptions = type is QueueRemoveDownloadsFromTheWrongSeries.TypeId or RemoveLocalizedReleases.TypeId or QueueRemoveDownloadsWithHashFilenames.TypeId ? cleanupOptions ?? new CleanupOptions() : null;
            job.ApplicationIds = applicationIds;
            if (id == null && !requireRoot)
            {
                _jobs.Insert(job);
            }
            else if (!_jobs.TrySave(job, requireRoot: requireRoot))
            {
                Conflict(job.Id);
            }

            _events.PublishEvent(new JobsUpdatedEvent());
            return job;
        }

        public void Delete(int id)
        {
            if (!_jobs.TryDelete(Idle(id)))
            {
                Conflict(id);
            }

            _events.PublishEvent(new JobsUpdatedEvent());
        }

        public void Conflict(int id)
        {
            Idle(id);
            throw new NzbDroneClientException(HttpStatusCode.Conflict, "Job changed. Refresh and try again.");
        }
    }
}
