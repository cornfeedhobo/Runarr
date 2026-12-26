using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.Sonarr
{
    public class Sonarr : ApplicationBase<SonarrSettings>
    {
        public Sonarr(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "Sonarr";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<SonarrStatus>(request.Resource("/api/v3/system/status")
                .SetHeader("X-Api-Key", Settings.ApiKey));

            return CheckVersion(status?.Version, new System.Version(3, 0, 5, 0));
        }
    }
}
