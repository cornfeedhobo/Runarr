using System;
using NzbDrone.Core.Jobs;
using Runarr.Http;

namespace Runarr.Api.V1.Jobs
{
    public class JobHistoryResource : PagingResource<JobHistoryRow>
    {
        public DateTime ServerTime { get; set; }
        public DateTime? NextExpiry { get; set; }
    }
}
