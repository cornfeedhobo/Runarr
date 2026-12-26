using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.Whisparr
{
    public class Whisparr : ApplicationBase<WhisparrSettings>
    {
        public Whisparr(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "Whisparr";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<WhisparrStatus>(request.Resource("/api/v3/system/status")
                .SetHeader("X-Api-Key", Settings.ApiKey));

            return CheckVersion(status?.Version);
        }
    }
}
