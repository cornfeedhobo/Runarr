using System;
using System.Collections.Generic;
using FluentValidation.Results;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Applications
{
    internal static class ApplicationSettingsValidator
    {
        public static NzbDroneValidationResult Validate(IApplicationSettings settings)
        {
            // Never include attempted credentials or URLs in validation responses.
            var errors = new List<ValidationFailure>();
            if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var url) ||
                !url.IsWellFormedOriginalString() ||
                (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps) ||
                url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
            {
                errors.Add(new ValidationFailure(nameof(settings.BaseUrl), "Enter an HTTP or HTTPS server URL without credentials, query or fragment."));
            }

            if (string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                errors.Add(new ValidationFailure(nameof(settings.ApiKey), "API key is required."));
            }

            return new NzbDroneValidationResult(errors);
        }
    }
}
