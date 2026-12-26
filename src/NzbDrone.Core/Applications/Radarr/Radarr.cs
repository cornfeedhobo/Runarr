using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.Radarr
{
    public class Radarr : ApplicationBase<RadarrSettings>
    {
        public Radarr(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "Radarr";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<RadarrStatus>(request.Resource("/api/v3/system/status")
                .SetHeader("X-Api-Key", Settings.ApiKey));

            return CheckVersion(status?.Version, System.Version.TryParse(status?.Version, out var version) && version.Major == 3
                ? new System.Version(3, 1, 1, 0)
                : new System.Version(4, 0, 4, 0));
        }
    }
}
