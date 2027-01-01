using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Jobs
{
    public interface IJobRunner
    {
        void Run(int id);
        JobProgress Progress(int id);
    }

    public class JobRunner : IJobRunner, IHandle<ApplicationStartedEvent>, IHandle<ApplicationShutdownRequested>
    {
        private readonly IJobRepository _jobs;
        private readonly JobService _service;
        private readonly IEventAggregator _events;
        private readonly Logger _logger;
        private readonly CancellationTokenSource _stop = new();
        private volatile bool _ready;
        private readonly ConcurrentDictionary<int, JobProgress> _progress = new();

        public JobProgress Progress(int id) => _progress.GetValueOrDefault(id);

        public JobRunner(IJobRepository jobs, JobService service, IEventAggregator events, Logger logger)
        {
            _jobs = jobs;
            _service = service;
            _events = events;
            _logger = logger;
        }

        public void Handle(ApplicationStartedEvent message)
        {
            var now = DateTime.UtcNow;
            foreach (var job in _jobs.All())
            {
                if (job.IsBusy())
                {
                    var run = _jobs.ActiveRun(job.Id);
                    if (run != null)
                    {
                        Finish(job, run, null, JobState.Interrupted, now);
                        continue;
                    }

                    job.State = JobState.Interrupted;
                }
                else if (!(job.NextDueUtc <= now))
                {
                    continue;
                }

                job.NextDueUtc = JobSchedule.Next(job, now);
                Save(job);
            }

            _ready = true;
            Poll().LogExceptions();
        }

        public void Handle(ApplicationShutdownRequested message)
        {
            _ready = false;
            _stop.Cancel();
        }

        private async Task Poll()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            try
            {
                while (await timer.WaitForNextTickAsync(_stop.Token))
                {
                    try
                    {
                        CheckDue(DateTime.UtcNow);
                    }
                    catch (Exception)
                    {
                        _logger.Warn("Failed to check scheduled jobs");
                    }
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                // Normal shutdown.
            }
        }

        public void CheckDue(DateTime now)
        {
            foreach (var job in _jobs.Due(now))
            {
                if (!_ready)
                {
                    return;
                }

                Start(job, now, job.NextDueUtc);
            }
        }

        public void Run(int id)
        {
            var job = _service.Idle(id);
            if (!Start(job, DateTime.UtcNow))
            {
                _service.Conflict(id);
            }
        }

        private bool Save(Job job, DateTime? expectedDue = null)
        {
            if (!_jobs.TrySave(job, expectedDue))
            {
                return false;
            }

            _events.PublishEvent(new JobsUpdatedEvent());
            return true;
        }

        private bool Start(Job job, DateTime now, DateTime? expectedDue = null)
        {
            var handler = _service.Handler(job.JobType);
            var results = job.ApplicationIds.Select((id, index) => new JobRunApp
            {
                Ordinal = index,
                State = JobState.Waiting,
                ApplicationId = id,
                ApplicationName = _service.Target(id, handler.Type)?.Name
            }).ToList();

            job.NextDueUtc = JobSchedule.Next(job, now);
            var roots = _service.AudioRoots(job);
            if (!_ready || results.All(r => r.ApplicationName == null) || roots is { Length: 0 })
            {
                if (expectedDue.HasValue)
                {
                    return _ready && Save(job, expectedDue);
                }

                throw new NzbDroneClientException(HttpStatusCode.Conflict, roots is { Length: 0 } ? "Add a download root in Settings → Media Management." : "Runner or applications unavailable");
            }

            job.State = JobState.Waiting;
            var run = new JobRun
            {
                JobId = job.Id,
                JobName = job.Name,
                JobType = job.JobType,
                State = JobState.Waiting,
                AcceptedAt = now,
                Trigger = expectedDue.HasValue ? "scheduled" : "manual"
            };
            if (!_ready || !_jobs.Claim(job, run, results, expectedDue))
            {
                return false;
            }

            _events.PublishEvent(new JobsUpdatedEvent());
            try
            {
                Task.Run(() => Execute(job, run, results, handler, roots)).LogExceptions();
            }
            catch (Exception)
            {
                Finish(job, run, null, JobState.Failed, DateTime.UtcNow);
            }

            return true;
        }

        private bool Checkpoint(Job job, JobRun run, JobRunApp app)
        {
            if (!_jobs.Checkpoint(job, run, app))
            {
                return false;
            }

            _events.PublishEvent(new JobsUpdatedEvent());
            return true;
        }

        private async Task Execute(Job job, JobRun run, List<JobRunApp> apps, IJobHandler handler, string[] roots)
        {
            job.State = run.State = JobState.Running;
            run.StartedAt = DateTime.UtcNow;
            if (handler is IRunJobHandler coordinator)
            {
                await ExecuteRun(job, run, apps, coordinator);
                return;
            }

            var attempted = new HashSet<(string Client, string Id)>();
            foreach (var result in apps)
            {
                result.State = JobState.Running;
                result.StartedAt = DateTime.UtcNow;
                if (_stop.IsCancellationRequested || !Checkpoint(job, run, result))
                {
                    return;
                }

                var evidence = new AppEvidence();
                try
                {
                    var app = _service.Target(result.ApplicationId.Value, handler.Type) ?? throw new ScanException("missingTarget");
                    var mappings = roots == null ? null : _service.Mappings(app.Id);
                    bool Current()
                    {
                        var definition = _service.Get(job.Id);
                        return definition.JobType == job.JobType && (roots == null ||
                            (roots.SequenceEqual(_service.AudioRoots(job)) && mappings.SequenceEqual(_service.Mappings(app.Id)))) &&
                            (job.CleanupOptions?.SameSettings(definition.CleanupOptions) ?? definition.CleanupOptions == null) && definition.ApplicationIds.Contains(app.Id) &&
                            app.Settings is IApplicationSettings saved && _service.Target(app.Id, handler.Type)?.Settings is IApplicationSettings current &&
                            saved.GetType() == current.GetType() &&
                            current.BaseUrl == saved.BaseUrl && current.ApiKey == saved.ApiKey &&
                            current.AuthUsername == saved.AuthUsername && current.AuthPassword == saved.AuthPassword &&
                            (saved is not SonarrSettings s || (current is SonarrSettings c &&
                            c.NzbDavClientName == s.NzbDavClientName && c.NzbDavBaseUrl == s.NzbDavBaseUrl &&
                            c.NzbDavApiKey == s.NzbDavApiKey && c.StrmBaseUrl == s.StrmBaseUrl));
                    }

                    var lastUpdate = 0L;
                    void Report(JobProgress progress)
                    {
                        var previous = Progress(job.Id);
                        _progress[job.Id] = progress;
                        var now = Environment.TickCount64;
                        if (previous?.Stage != progress.Stage || now - lastUpdate >= 2000)
                        {
                            lastUpdate = now;
                            _events.PublishEvent(new JobsUpdatedEvent());
                        }
                    }

                    var context = new AppJobContext(attempted, Current, job.CleanupOptions, app.Id, run.Id, roots, mappings, Report);
                    context.Progress("queue");
                    await ((IAppJobHandler)handler).Execute((IApplicationSettings)app.Settings, evidence, context, _stop.Token);
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                {
                    return;
                }
                catch (ScanException ex)
                {
                    evidence.Reason = ex.Message;
                }
                catch (Exception)
                {
                    evidence.Reason = "runnerFailure";
                }
                finally
                {
                    _progress.TryRemove(job.Id, out _);
                }

                if (_stop.IsCancellationRequested)
                {
                    return;
                }

                var now = DateTime.UtcNow;
                result.Evidence = evidence;
                result.State = evidence.Cleanup switch
                {
                    { Failure: not null, Attempted: 0 } => JobState.Failed,
                    { } cleanup when cleanup.Failed + cleanup.Unconfirmed > 0 || cleanup.PendingReferences?.Count > 0 => JobState.Partial,
                    null when evidence.Counts == null => JobState.Failed,
                    _ when evidence.Counts?.Unchecked > 0 || evidence.Reason != null => JobState.Partial,
                    _ => JobState.Succeeded
                };
                result.FinishedAt = now;
                if (result == apps[^1])
                {
                    Finish(job, run, result, Aggregate(apps), now);
                }
                else if (!Checkpoint(job, run, result))
                {
                    return;
                }
            }
        }

        private static JobState Aggregate(List<JobRunApp> apps) =>
            apps.All(a => a.State == JobState.Failed) ? JobState.Failed :
            apps.All(a => a.State == JobState.Succeeded) ? JobState.Succeeded : JobState.Partial;

        private async Task ExecuteRun(Job job, JobRun run, List<JobRunApp> apps, IRunJobHandler handler)
        {
            var targets = new List<RunTarget>();
            var remaining = apps.Count;

            bool Current(RunTarget target)
            {
                var settings = _service.Target(target.ApplicationId, handler.Type)?.Settings as IApplicationSettings;
                return settings?.GetType() == target.Settings.GetType() && settings.BaseUrl == target.Settings.BaseUrl;
            }

            bool Record(AppOutcome outcome)
            {
                if (_stop.IsCancellationRequested)
                {
                    return false;
                }

                var row = apps[outcome.Ordinal];
                if (row.State != JobState.Running)
                {
                    throw new InvalidOperationException("Repeated job result");
                }

                row.State = outcome.State;
                row.Evidence = outcome.Evidence;
                row.FinishedAt = DateTime.UtcNow;
                if (--remaining == 0)
                {
                    Finish(job, run, row, Aggregate(apps), row.FinishedAt.Value);
                    return false;
                }

                return Checkpoint(job, run, row);
            }

            try
            {
                if (!Job.IsSearchScope(job.SearchScope) || job.ConcurrentSearches == null ||
                    job.ApplicationIds.Distinct().Count() != apps.Count || string.IsNullOrWhiteSpace(job.Name) || job.IntervalMinutes is <= 0)
                {
                    Finish(job, run, null, JobState.Failed, DateTime.UtcNow);
                    return;
                }

                foreach (var row in apps)
                {
                    row.State = JobState.Running;
                    row.StartedAt = DateTime.UtcNow;
                    if (_stop.IsCancellationRequested || !Checkpoint(job, run, row))
                    {
                        return;
                    }

                    var app = _service.Target(row.ApplicationId.Value, handler.Type);
                    if (app?.Settings is IApplicationSettings settings)
                    {
                        targets.Add(new RunTarget(row.Ordinal, app.Id, settings));
                    }
                    else if (!Record(AppOutcome.Search(row.Ordinal, "failed", reason: "missingTarget")))
                    {
                        return;
                    }
                }

                await foreach (var outcome in handler.Execute(job, targets, Current, _stop.Token))
                {
                    if (!Record(outcome))
                    {
                        return;
                    }
                }
            }
            catch (Exception)
            {
                // Never expose handler errors. Reconcile dispatched work before failing outstanding rows.
            }
            finally
            {
                foreach (var target in targets.Where(t => t.Submission != null))
                {
                    await ((Task)target.Submission).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }

            if (_stop.IsCancellationRequested || remaining == 0)
            {
                return;
            }

            foreach (var target in targets.Where(t => t.Submission != null && apps[t.Ordinal].State == JobState.Running))
            {
                var result = target.Submission.IsCompletedSuccessfully ? target.Submission.Result : AppOutcome.Search(target.Ordinal, "unconfirmed");
                if (!Record(result))
                {
                    return;
                }
            }

            foreach (var row in apps.Where(a => a.State is JobState.Waiting or JobState.Running))
            {
                row.State = JobState.Failed;
            }

            Finish(job, run, null, Aggregate(apps), DateTime.UtcNow);
        }

        private void Finish(Job job, JobRun run, JobRunApp last, JobState state, DateTime now)
        {
            run.Finish(state, now);
            job.State = state;
            if (Checkpoint(job, run, last))
            {
                _logger.Debug("Job {0} finished: {1}", job.Id, job.State);
            }
        }
    }
}
