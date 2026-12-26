using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.Mylar
{
    public class Mylar : ApplicationBase<MylarSettings>
    {
        public Mylar(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "Mylar";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<MylarStatus>(request.Resource("/api")
                .AddQueryParam("cmd", "getVersion")
                .AddQueryParam("apikey", Settings.ApiKey));

            return status?.Success == true ? null : new ValidationFailure("ApiKey", "Application access denied.");
        }
    }
}
