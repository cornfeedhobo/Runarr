using System;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Housekeeping.Housekeepers
{
    public class TrimJobHistory : IHousekeepingTask
    {
        private readonly JobHistoryRepository _history;

        public TrimJobHistory(JobHistoryRepository history)
        {
            _history = history;
        }

        public void Clean() => _history.Trim(DateTime.UtcNow);
    }
}
