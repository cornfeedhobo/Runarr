using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.Lidarr
{
    public class Lidarr : ApplicationBase<LidarrSettings>
    {
        public Lidarr(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "Lidarr";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<LidarrStatus>(request.Resource("/api/v1/system/status")
                .SetHeader("X-Api-Key", Settings.ApiKey));

            return CheckVersion(status?.Version, new System.Version(1, 0, 2, 0));
        }
    }
}
