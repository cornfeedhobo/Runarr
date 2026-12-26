using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.Readarr
{
    public class Readarr : ApplicationBase<ReadarrSettings>
    {
        public Readarr(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "Readarr";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<ReadarrStatus>(request.Resource("/api/v1/system/status")
                .SetHeader("X-Api-Key", Settings.ApiKey));

            return CheckVersion(status?.Version);
        }
    }
}
