using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation.Results;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Applications
{
    internal static class ApplicationSettingsValidator
    {
        public static NzbDroneValidationResult Validate(IApplicationSettings settings)
        {
            // Never include attempted credentials or URLs in validation responses.
            var errors = new List<ValidationFailure>();
            ValidateUrl(settings.BaseUrl, nameof(settings.BaseUrl), errors);
            if (settings is SonarrSettings { StrmBaseUrl: { Length: > 0 } streamUrl })
            {
                ValidateUrl(streamUrl, nameof(SonarrSettings.StrmBaseUrl), errors);
            }

            if (settings is SonarrSettings s && (!string.IsNullOrEmpty(s.NzbDavClientName) || !string.IsNullOrEmpty(s.NzbDavBaseUrl) || !string.IsNullOrEmpty(s.NzbDavApiKey)))
            {
                ValidateUrl(s.NzbDavBaseUrl, nameof(s.NzbDavBaseUrl), errors);
                if (string.IsNullOrWhiteSpace(s.NzbDavClientName) || s.NzbDavClientName != s.NzbDavClientName.Trim() || s.NzbDavClientName.Any(char.IsControl))
                {
                    errors.Add(new ValidationFailure(nameof(s.NzbDavClientName), "Enter the exact client name in Sonarr."));
                }

                if (string.IsNullOrWhiteSpace(s.NzbDavApiKey) || s.NzbDavApiKey.Any(char.IsControl) || s.NzbDavApiKey == "********")
                {
                    errors.Add(new ValidationFailure(nameof(s.NzbDavApiKey), "Enter the NZBdav API key."));
                }
            }

            if (string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                errors.Add(new ValidationFailure(nameof(settings.ApiKey), "API key is required."));
            }

            return new NzbDroneValidationResult(errors);
        }

        private static void ValidateUrl(string value, string field, List<ValidationFailure> errors)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var url) ||
                !url.IsWellFormedOriginalString() ||
                (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps) ||
                url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
            {
                errors.Add(new ValidationFailure(field, "Enter an HTTP or HTTPS server URL without credentials, query or fragment."));
            }
        }
    }
}
