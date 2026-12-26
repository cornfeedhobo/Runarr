using System;
using System.Collections.Generic;
using System.Net;
using FluentValidation.Results;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.ThingiProvider;

namespace NzbDrone.Core.Applications
{
    public abstract class ApplicationBase<TSettings> : IApplication
        where TSettings : IApplicationSettings, new()
    {
        private readonly IHttpClient _httpClient;

        protected ApplicationBase(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public abstract string Name { get; }
        public Type ConfigContract => typeof(TSettings);
        public ProviderMessage Message => null;
        public ProviderDefinition Definition { get; set; }
        protected TSettings Settings => (TSettings)Definition.Settings;

        public IEnumerable<ProviderDefinition> DefaultDefinitions
        {
            get
            {
                yield return new ApplicationDefinition
                {
                    Implementation = GetType().Name,
                    Settings = new TSettings()
                };
            }
        }

        public object RequestAction(string action, IDictionary<string, string> query)
        {
            return null;
        }

        public ValidationResult Test()
        {
            try
            {
                var request = new HttpRequestBuilder(Settings.BaseUrl.TrimEnd('/')).Accept(HttpAccept.Json);
                if (Settings.AuthUsername.IsNotNullOrWhiteSpace() || Settings.AuthPassword.IsNotNullOrWhiteSpace())
                {
                    request.NetworkCredential = new BasicNetworkCredential(Settings.AuthUsername, Settings.AuthPassword);
                }

                var failure = GetStatus(request);
                if (failure == null)
                {
                    return new ValidationResult();
                }

                return new ValidationResult(new[] { failure });
            }
            catch (HttpException ex) when (ex.Response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new ValidationResult(new[] { new ValidationFailure("ApiKey", "Authentication failed. Check the API key and credentials.") });
            }
            catch (Exception)
            {
                // Remote exception text can contain the API key or the response body.
                return new ValidationResult(new[] { new ValidationFailure("BaseUrl", $"Unable to verify access to {Name}. Check the server address and credentials.") });
            }
        }

        protected abstract ValidationFailure GetStatus(HttpRequestBuilder request);

        protected static ValidationFailure CheckVersion(string reported, Version minimum = null)
        {
            if (!Version.TryParse(reported, out var version))
            {
                return new ValidationFailure("BaseUrl", "The server did not return a valid version.");
            }

            return minimum != null && version < minimum
                ? new ValidationFailure("BaseUrl", $"The server version must be at least {minimum.ToString(3)}.")
                : null;
        }

        protected T Get<T>(HttpRequestBuilder builder)
            where T : new()
        {
            var request = builder.Build();
            request.AllowAutoRedirect = false;
            request.LogHttpError = false;
            request.SuppressTrace = true;
            var response = _httpClient.Execute(request);
            if ((int)response.StatusCode >= 300)
            {
                throw new HttpException(response);
            }

            return Json.Deserialize<T>(response.Content);
        }
    }
}
