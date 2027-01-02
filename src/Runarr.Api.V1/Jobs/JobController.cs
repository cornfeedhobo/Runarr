using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Datastore.Events;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.SignalR;
using Runarr.Http;
using Runarr.Http.REST;

namespace Runarr.Api.V1.Jobs
{
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [V1ApiController("jobs")]
    public class JobController : RestControllerWithSignalR<JobResource, Job>, IHandle<JobsUpdatedEvent>
    {
        private readonly JobService _jobs;
        private readonly IJobRunner _runner;
        private readonly JobHistoryRepository _history;

        public JobController(IBroadcastSignalRMessage broadcaster, JobService jobs, IJobRunner runner, JobHistoryRepository history)
            : base(broadcaster)
        {
            _jobs = jobs;
            _runner = runner;
            _history = history;
        }

        [HttpGet("types")]
        public IEnumerable<JobType> GetTypes() => _jobs.Types;

        [HttpGet]
        public IEnumerable<JobResource> GetAll([FromQuery] bool includeLatestAttempt = true)
        {
            var jobs = _jobs.All().ToList();
            var targets = jobs.Select(j => j.JobType).Distinct().ToDictionary(type => type, _jobs.Targets);
            var latest = includeLatestAttempt ? _history.Latest(jobs.Select(j => j.Id).ToArray(), DateTime.UtcNow) : null;
            return jobs.Select(job => JobResource.From(job, targets[job.JobType], latest?.GetValueOrDefault(job.Id), _runner.Progress(job.Id)));
        }

        public override JobResource GetResourceById(int id)
        {
            ValidateId(id);
            var job = _jobs.Get(id);
            return JobResource.From(job, _jobs.Targets(job.JobType), _history.Latest([id], DateTime.UtcNow).GetValueOrDefault(id), _runner.Progress(id));
        }

        [HttpPost]
        [ProducesResponseType(typeof(JobResource), 201)]
        public ActionResult<JobResource> Create([FromBody] JobSettingsResource settings)
        {
            if (settings.Id != 0)
            {
                return BadRequest();
            }

            return Created(Save(null, settings).Id);
        }

        [HttpPut("{id:int}")]
        [ProducesResponseType(typeof(JobResource), 202)]
        public ActionResult<JobResource> Update(int id, [FromBody] JobSettingsResource settings)
        {
            ValidateId(id);
            if (settings.Id != 0 && settings.Id != id)
            {
                return BadRequest();
            }

            Save(id, settings);
            return Accepted(id);
        }

        private Job Save(int? id, JobSettingsResource settings)
        {
            var ids = settings.ApplicationIds;
            var type = settings.JobType;
            if (settings.ApplicationId is int legacyId)
            {
                if (ids != null && (ids.Count != 1 || ids[0] != legacyId))
                {
                    throw new BadRequestException("Conflicting application IDs");
                }

                ids = [legacyId];
                type ??= QueueRemoveDownloadsWithHashFilenames.TypeId;
            }

            return _jobs.Save(id, settings.Name, type, ids, settings.IntervalMinutes, settings.SearchScope, settings.ConcurrentSearches, settings.CleanupOptions);
        }

        [HttpDelete("{id:int}")]
        public IActionResult Delete(int id)
        {
            ValidateId(id);
            _jobs.Delete(id);
            return Ok();
        }

        [HttpPost("{id:int}/run")]
        [ProducesResponseType(typeof(JobResource), 202)]
        public ActionResult<JobResource> Run(int id)
        {
            ValidateId(id);
            _runner.Run(id);
            return Accepted(id);
        }

        [NonAction]
        public void Handle(JobsUpdatedEvent message) => BroadcastResourceChange(ModelAction.Sync);
    }
}
