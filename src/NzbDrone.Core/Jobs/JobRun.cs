using System;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    public class JobRun : ModelBase
    {
        public int JobId { get; set; }
        public string JobName { get; set; }
        public string JobType { get; set; }
        public string Trigger { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
        public JobState State { get; set; }
        public DateTime? ExpiresAt { get; set; }

        public void Finish(JobState outcome, DateTime now)
        {
            State = outcome;
            FinishedAt = now;
            ExpiresAt = now.AddDays(30);
        }
    }
}
