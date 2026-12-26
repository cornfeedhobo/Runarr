using System;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Jobs
{
    public class JobRunApp : ModelBase
    {
        public int RunId { get; set; }
        public int Ordinal { get; set; }
        public int? ApplicationId { get; set; }
        public string ApplicationName { get; set; }
        public JobState State { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
        public AppEvidence Evidence { get; set; }
    }
}
