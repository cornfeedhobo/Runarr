using System;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Jobs;
using Runarr.Http;

namespace Runarr.Api.V1.Jobs
{
    [V1ApiController("jobs/history")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class JobHistoryController : Controller
    {
        private readonly JobHistoryRepository _history;

        private readonly IJobRunner _runner;

        public JobHistoryController(JobHistoryRepository history, IJobRunner runner)
        {
            _history = history;
            _runner = runner;
        }

        [HttpGet]
        [ProducesResponseType(typeof(JobHistoryResource), 200)]
        [ProducesResponseType(401)]
        [ProducesResponseType(400)]
        public ActionResult<JobHistoryResource> Get(int? jobId = null, int page = 1, int pageSize = JobHistoryRepository.PageSize, string sortKey = "date", string sortDirection = "descending")
        {
            if (jobId <= 0 || page <= 0 || pageSize != JobHistoryRepository.PageSize || sortKey != "date" ||
                sortDirection is not ("ascending" or "descending"))
            {
                return BadRequest();
            }

            var now = DateTime.UtcNow;
            var ascending = sortDirection == "ascending";
            var result = _history.Page(jobId, page, ascending, now);
            return new JobHistoryResource
            {
                Page = result.Number,
                PageSize = pageSize,
                TotalRecords = result.Total,
                SortKey = sortKey,
                SortDirection = ascending ? SortDirection.Ascending : SortDirection.Descending,
                ServerTime = now,
                NextExpiry = result.NextExpiry,
                Records = result.Records
            };
        }

        [HttpGet("{id:int}")]
        [ProducesResponseType(typeof(JobHistoryDetail), 200)]
        [ProducesResponseType(401)]
        [ProducesResponseType(404)]
        public ActionResult<JobHistoryDetail> Detail(int id)
        {
            var result = _history.Detail(id, DateTime.UtcNow);
            if (result?.State == JobState.Running && _runner.Progress(result.JobId) is { } progress &&
                progress.RunId == result.RunId && progress.ApplicationId == result.ApplicationId)
            {
                result.Progress = progress;
            }

            return result == null ? NotFound() : result;
        }
    }
}
