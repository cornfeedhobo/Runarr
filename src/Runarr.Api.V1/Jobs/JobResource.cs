using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using NzbDrone.Core.Jobs;
using Runarr.Http.REST;

namespace Runarr.Api.V1.Jobs
{
    public class JobSettingsResource : RestResource
    {
        public string Name { get; set; }
        public string JobType { get; set; }
        public List<int> ApplicationIds { get; set; }
        public int? ApplicationId { get; set; }
        public int? IntervalMinutes { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string SearchScope { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ConcurrentSearches { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public CleanupOptions CleanupOptions { get; set; }
    }

    public record JobApplication(int Id, string Name);

    public class JobResource : JobSettingsResource
    {
        public List<JobApplication> Applications { get; set; }
        public string ApplicationName { get; set; }
        public bool TargetAvailable { get; set; }
        public DateTime? NextDueUtc { get; set; }
        public JobState State { get; set; }
        public JobProgress Progress { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public LatestAttempt LatestAttempt { get; set; }

        public static JobResource From(Job job, Dictionary<int, string> targets, LatestAttempt latest, JobProgress progress) => new()
        {
            Id = job.Id,
            Name = job.Name,
            JobType = job.JobType,
            ApplicationIds = job.ApplicationIds,
            Applications = job.ApplicationIds.Select(id => new JobApplication(id, targets.GetValueOrDefault(id))).ToList(),
            ApplicationId = job.ApplicationIds.Count == 1 ? job.ApplicationIds[0] : null,
            ApplicationName = job.ApplicationIds.Count == 1 ? targets.GetValueOrDefault(job.ApplicationIds[0]) : null,
            TargetAvailable = job.ApplicationIds.Any(targets.ContainsKey),
            IntervalMinutes = job.IntervalMinutes,
            SearchScope = job.SearchScope,
            ConcurrentSearches = job.ConcurrentSearches,
            CleanupOptions = job.CleanupOptions,
            NextDueUtc = job.IsBusy() ? JobSchedule.Next(job, DateTime.UtcNow) : job.NextDueUtc,
            State = job.State,
            Progress = job.IsBusy() ? progress : null,
            LatestAttempt = latest
        };
    }
}
