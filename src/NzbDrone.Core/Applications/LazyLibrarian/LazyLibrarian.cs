using FluentValidation.Results;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Applications.LazyLibrarian
{
    public class LazyLibrarian : ApplicationBase<LazyLibrarianSettings>
    {
        public LazyLibrarian(IHttpClient httpClient)
            : base(httpClient)
        {
        }

        public override string Name => "LazyLibrarian";

        protected override ValidationFailure GetStatus(HttpRequestBuilder request)
        {
            var status = Get<LazyLibrarianStatus>(request.Resource("/api")
                .AddQueryParam("cmd", "getVersion")
                .AddQueryParam("apikey", Settings.ApiKey));

            return status?.Success == true ? null : new ValidationFailure("ApiKey", "Application access denied.");
        }
    }
}
